using Goose.Testing;

namespace Goose.Tests.Spells;

[Collection("NLog")]
public class PlayerSnareTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPC caster;
    private readonly TestWorldFixture.CapturingPlayer player;

    public PlayerSnareTests()
    {
        map = fixture.AddBaseMap(70, "Snowfield", 30, 30);
        caster = fixture.SpawnNpc(map, 5, 5, fixture.AddNpcTemplate(96001, "Snowbrute", t => t.AggroRange = 0));
        player = fixture.CommandPlayerOn(map, 6, 5, "Walker");
        fixture.AddOnlinePlayer(player);
        player.MaxStats = new AttributeSet { HP = 1000 };
        player.CurrentHP = 1000;
        map.AddPlayer(player, fixture.World);
        player.AddStats(new AttributeSet { MoveSpeed = 320 }, fixture.World, updateCharacter: false);
    }

    public void Dispose() => fixture.Dispose();

    private SpellEffect Snare(int id, double percent, SpellEffect.SpellEffected effected = SpellEffect.SpellEffected.Player) =>
        fixture.AddBaseSpellEffect(id, "Snare " + id, e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Snare;
            e.Effected = effected;
            e.WorksNotInPVP = true;
            e.Duration = 4;
            e.SnarePercent = percent;
        });

    [Fact]
    public void A_snare_slows_a_player_and_tells_their_client()
    {
        Snare(97001, 50).Cast(caster, player, fixture.World);

        Assert.Equal(480, player.CalculateMoveSpeed());
        Assert.Contains(player.Sent, s => s.StartsWith("CHP" + player.LoginID + ",") && s.Contains(",480,"));
    }

    [Fact]
    public void Speed_returns_when_the_snare_ends()
    {
        Snare(97002, 50).Cast(caster, player, fixture.World);
        player.Sent.Clear();

        player.RemoveBuff(Assert.Single(player.Buffs), fixture.World);

        Assert.Equal(320, player.CalculateMoveSpeed());
        Assert.Contains(player.Sent, s => s.StartsWith("CHP" + player.LoginID + ",") && s.Contains(",320,"));
    }

    [Fact]
    public void Only_the_strongest_snare_counts()
    {
        Snare(97003, 40).Cast(caster, player, fixture.World);
        Snare(97004, 60).Cast(caster, player, fixture.World);

        Assert.Equal(512, player.CalculateMoveSpeed());
    }

    [Fact]
    public void A_snare_slows_a_mounted_player_from_their_mount_speed()
    {
        player.AddStats(new AttributeSet { MoveSpeed = 200 }, fixture.World, updateCharacter: false);

        Snare(97005, 50).Cast(caster, player, fixture.World);

        Assert.Equal(300, player.CalculateMoveSpeed());
    }

    [Fact]
    public void Npcs_also_use_only_their_strongest_snare()
    {
        var slowable = fixture.SpawnNpc(map, 20, 20, fixture.AddNpcTemplate(96002, "Wolf", t =>
        {
            t.AggroRange = 0;
            t.CanBeSlowed = true;
            t.MoveSpeed = 1;
        }));
        slowable.Buffs.Add(new Buff { Caster = player, Target = slowable, SpellEffect = Snare(97006, 80, SpellEffect.SpellEffected.NPC) });
        slowable.Buffs.Add(new Buff { Caster = player, Target = slowable, SpellEffect = Snare(97007, 40, SpellEffect.SpellEffected.NPC) });

        Assert.Equal(80, slowable.SnarePercent);
    }
}

