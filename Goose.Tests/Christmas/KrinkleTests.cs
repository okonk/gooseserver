using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class KrinkleTests : IDisposable
{
    private const int KrinkleId = 98200;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;

    public KrinkleTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/ChristmasBoss.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "NPC/Krinkle.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(67, "Workshop", 40, 40);
    }

    public void Dispose() => fixture.Dispose();

    private NPC Spawn(double hideChance = 0, double lungeSeconds = 60)
    {
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/Krinkle.csx");
        var template = fixture.AddNpcTemplate(KrinkleId, "Krinkle", t =>
        {
            t.Script = script;
            t.ScriptParams = $"{{\"capPerHit\": 200000, \"hitsPerPlayer\": 20, \"range\": 12, \"hitPercent\": 0.06, \"hideChance\": {hideChance}, \"lungeSeconds\": {lungeSeconds}, \"hideSeconds\": 5}}";
            t.AggroRange = 0;
            t.AttackSpeed = 1.2;
            t.AttackRange = 1;
        });
        return fixture.SpawnNpc(map, 20, 20, template);
    }

    private Player Fighter(int x, int y, string name, Direction facing = Direction.Down)
    {
        var player = fixture.CommandPlayerOn(map, x, y, name);
        player.LoginID = 900000 + map.Players.Count();
        player.MaxStats.HP = 100000;
        player.CurrentHP = 100000;
        player.Facing = facing;
        map.AddPlayer(player, fixture.World);
        map.SetCharacter(player, x, y);
        return player;
    }

    private void Tick(NPC boss) =>
        boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

    private void Swing(NPC boss)
    {
        boss.AttackEvent = null;
        boss.OnAttackEvent(fixture.World);
    }

    [Fact]
    public void Hits_a_lone_player_twice_as_hard()
    {
        var boss = Spawn();
        var tank = Fighter(20, 19, "Tank");
        boss.AggroTarget = tank;

        Swing(boss);
        Assert.Equal(100000 - 12000, tank.CurrentHP);

        Fighter(22, 19, "Healer");
        tank.CurrentHP = 100000;
        Swing(boss);
        Assert.Equal(100000 - 6000, tank.CurrentHP);
    }

    [Fact]
    public void Swings_stack_a_bleed_that_ticks_with_the_boss()
    {
        var boss = Spawn();
        var tank = Fighter(20, 19, "Tank");
        Fighter(22, 19, "Healer");
        boss.AggroTarget = tank;

        Swing(boss);
        Swing(boss);
        tank.CurrentHP = 100000;
        Tick(boss);

        Assert.Equal(100000 - 2000, tank.CurrentHP);
    }

    [Fact]
    public void Lunges_behind_another_player_and_turns_on_them()
    {
        var boss = Spawn(lungeSeconds: 0);
        var tank = Fighter(20, 19, "Tank");
        var mage = Fighter(24, 22, "Mage", Direction.Left);
        boss.AggroTarget = tank;

        Swing(boss);

        Assert.Equal((25, 22), (boss.MapX, boss.MapY));
        Assert.Same(mage, boss.AggroTarget);
        Assert.Equal(100000, tank.CurrentHP);
    }

    [Fact]
    public void Hides_then_steps_out_behind_another_player()
    {
        var boss = Spawn(hideChance: 1, lungeSeconds: 0);
        var tank = Fighter(20, 19, "Tank");
        var mage = Fighter(24, 22, "Mage", Direction.Up);
        boss.AggroTarget = tank;

        Swing(boss);
        Assert.True(boss.Hidden);

        boss.Script!.Object.GetType().GetMethod("Emerge")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

        Assert.False(boss.Hidden);
        Assert.Equal((24, 23), (boss.MapX, boss.MapY));
        Assert.Same(mage, boss.AggroTarget);
    }
}
