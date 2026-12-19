using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class GoblinWarchiefTests : IDisposable
{
    private const int WarriorId = 98001, FirethrowerId = 98002, HexerId = 98003, WarchiefId = 98010;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPCTemplate warchiefTemplate;

    public GoblinWarchiefTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/RaidTiles.csx", "NPC/GoblinWarchief.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(66, "Frostfang Pass", 40, 40);
        foreach (var (id, name) in new[] { (WarriorId, "Goblin Warrior"), (FirethrowerId, "Goblin Firethrower"), (HexerId, "Goblin Hexer") })
            fixture.AddNpcTemplate(id, name, t => t.AggroRange = 0);
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/GoblinWarchief.csx");
        warchiefTemplate = fixture.AddNpcTemplate(WarchiefId, "Goblin Warchief", t =>
        {
            t.Script = script;
            t.ScriptParams = $"{{\"guards\": [{WarriorId}, {WarriorId}, {FirethrowerId}, {HexerId}], \"reinforcements\": [{WarriorId}, {WarriorId}, {FirethrowerId}], \"enrageAttackSpeed\": 1.0}}";
            t.AggroRange = 0;
            t.AttackSpeed = 1.5;
            t.BaseStats = new AttributeSet { HP = 1000 };
        });
    }

    public void Dispose() => fixture.Dispose();

    private int Goblins() => map.NPCs.Count(n => n.State == NPC.States.Alive && n.NPCTemplateID != WarchiefId);

    private NPC SpawnWarchief() => fixture.SpawnNpc(map, 20, 20, warchiefTemplate);

    private void HitTo(NPC boss, double fraction, Player attacker)
    {
        boss.CurrentHP = (long)(boss.MaxHP * fraction);
        boss.Script!.Object.OnAttackedEvent(boss, attacker, 1, fixture.World);
    }

    [Fact]
    public void Spawns_with_four_guards()
    {
        SpawnWarchief();

        Assert.Equal(4, Goblins());
    }

    [Fact]
    public void Calls_reinforcements_at_half_health_once()
    {
        var boss = SpawnWarchief();
        var player = fixture.CommandPlayerOn(map, 22, 22, "Fighter");
        map.AddPlayer(player, fixture.World);

        HitTo(boss, 0.6, player);
        Assert.Equal(4, Goblins());

        HitTo(boss, 0.5, player);
        Assert.Equal(7, Goblins());

        HitTo(boss, 0.4, player);
        Assert.Equal(7, Goblins());
    }

    [Fact]
    public void Enrages_at_a_quarter_health()
    {
        var boss = SpawnWarchief();
        var player = fixture.CommandPlayerOn(map, 22, 22, "Fighter");
        map.AddPlayer(player, fixture.World);

        HitTo(boss, 0.2, player);

        Assert.Equal(1.0, boss.AttackSpeed);
        Assert.Equal(7, Goblins());
    }

    [Fact]
    public void Respawning_clears_leftover_guards()
    {
        var boss = SpawnWarchief();
        boss.Script!.Object.OnSpawnEvent(boss, fixture.World);

        Assert.Equal(4, Goblins());
        Assert.Equal(1.5, boss.AttackSpeed);
    }
}
