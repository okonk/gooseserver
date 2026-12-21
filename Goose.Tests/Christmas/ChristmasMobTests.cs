using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChristmasMobTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;

    public ChristmasMobTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/GoblinMagic.csx", "NPC/ChristmasMob.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(66, "Frostfang Pass", 40, 40);
        fixture.World.Settings.MaxAC = 10000;
    }

    public void Dispose() => fixture.Dispose();

    private NPC Spawn(int id, int x, int y, string scriptParams, long hp = 100000)
    {
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/ChristmasMob.csx");
        var template = fixture.AddNpcTemplate(id, "Goblin " + id, t =>
        {
            t.Script = script;
            t.ScriptParams = scriptParams;
            t.WeaponDamage = 5000;
            t.AttackRange = 4;
            t.BaseStats = new AttributeSet { HP = hp };
        });
        return fixture.SpawnNpc(map, x, y, template);
    }

    private TestWorldFixture.CapturingPlayer PlayerAt(int x, int y, string name)
    {
        var player = fixture.CommandPlayerOn(map, x, y, name);
        player.MaxStats.HP = 100000;
        player.CurrentHP = player.MaxHP;
        map.AddPlayer(player, fixture.World);
        map.SetCharacter(player, x, y);
        return player;
    }

    [Fact]
    public void Caster_shows_its_spell_and_deals_weapon_damage()
    {
        var caster = Spawn(95001, 10, 10, "{\"spell\": [65025, 0]}");
        var target = PlayerAt(13, 10, "Target");

        caster.Attack(target, fixture.World);

        Assert.True(target.CurrentHP < 100000);
        Assert.Contains(target.Sent, s => s.Contains("SPP" + target.LoginID + ",65025,0"));
    }

    [Fact]
    public void Splash_hits_players_next_to_the_target_once_each()
    {
        var caster = Spawn(95002, 10, 10, "{\"spell\": [65025, 0], \"splashRadius\": 1}");
        var target = PlayerAt(13, 10, "Target");
        var beside = PlayerAt(14, 11, "Beside");
        var apart = PlayerAt(13, 13, "Apart");

        caster.Attack(target, fixture.World);

        Assert.True(target.CurrentHP < 100000);
        Assert.True(beside.CurrentHP < 100000);
        Assert.True(beside.CurrentHP > 100000 - 2 * (100000 - target.CurrentHP) + 1);
        Assert.Equal(100000, apart.CurrentHP);
    }

    [Fact]
    public void Hexer_heals_the_most_hurt_goblin_in_range()
    {
        var hurt = Spawn(95003, 12, 10, "", hp: 100000);
        var scratched = Spawn(95004, 11, 10, "", hp: 100000);
        var far = Spawn(95005, 30, 30, "", hp: 100000);
        hurt.CurrentHP = 40000;
        scratched.CurrentHP = 90000;
        far.CurrentHP = 10000;
        var hexer = Spawn(95006, 10, 10, "{\"healPercent\": 0.1, \"healRange\": 5, \"healTemplates\": [95003, 95004, 95005]}");

        hexer.OnAttackEvent(fixture.World);

        Assert.Equal(50000, hurt.CurrentHP);
        Assert.Equal(90000, scratched.CurrentHP);
        Assert.Equal(10000, far.CurrentHP);
    }

    [Fact]
    public void Hexer_drops_a_healing_zone_that_heals_goblins_standing_in_it()
    {
        var hurt = Spawn(95013, 12, 10, "", hp: 100000);
        var outsider = Spawn(95014, 30, 30, "", hp: 100000);
        var stranger = Spawn(95015, 13, 10, "", hp: 100000);
        hurt.CurrentHP = 40000;
        outsider.CurrentHP = 40000;
        stranger.CurrentHP = 40000;
        var hexer = Spawn(95016, 10, 10, "{\"healRange\": 5, \"healTemplates\": [95013, 95014], \"zonePercent\": 0.05, \"zoneSeconds\": 8, \"zoneSize\": 2}");

        hexer.OnAttackEvent(fixture.World);
        var zone = Assert.Single(map.GroundZones.All);
        Assert.Equal(("heal", 25), (zone.Effect.ZoneStyle, zone.Tiles.Count));
        Assert.Contains((12, 10), zone.Tiles);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 1.5)
        {
            fixture.World.EventHandler.Update(fixture.World);
            Thread.Sleep(5);
        }

        Assert.Equal(45000, hurt.CurrentHP);
        Assert.Equal(40000, outsider.CurrentHP);
        Assert.Equal(40000, stranger.CurrentHP);
    }

    [Fact]
    public void Capped_mob_takes_a_set_number_of_hits()
    {
        var brute = Spawn(95007, 20, 20, "{\"capPerHit\": 200000, \"hits\": 5}");

        Assert.Equal(1_000_000, brute.MaxHP);
        Assert.Equal(200000, brute.Script!.Object.InterceptDamageTaken(brute, brute, 15_000_000, fixture.World));
    }
}

