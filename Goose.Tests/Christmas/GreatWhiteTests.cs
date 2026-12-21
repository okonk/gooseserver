using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class GreatWhiteTests : IDisposable
{
    private const int GreatWhiteId = 98300;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPCTemplate template;

    public GreatWhiteTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/ChristmasBoss.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "NPC/GreatWhite.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(66, "Frozen Lake", 40, 40);
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/GreatWhite.csx");
        template = fixture.AddNpcTemplate(GreatWhiteId, "The Great White", t =>
        {
            t.Script = script;
            t.ScriptParams = "{\"capPerHit\": 200000, \"hitsPerPlayer\": 20, \"range\": 12, \"hitPercent\": 0.08, \"waveSeconds\": 15, \"waveWindupSeconds\": 0.5, \"waveLength\": 6, \"wavePercent\": 0.7}";
            t.AggroRange = 0;
            t.AttackRange = 1;
        });
    }

    public void Dispose() => fixture.Dispose();

    private TestWorldFixture.CapturingPlayer Fighter(int x, int y, string name)
    {
        var player = fixture.CommandPlayerOn(map, x, y, name);
        player.LoginID = 900000 + map.Players.Count();
        player.MaxStats.HP = 100000;
        player.CurrentHP = 100000;
        map.AddPlayer(player, fixture.World);
        map.SetCharacter(player, x, y);
        return player;
    }

    private NPC WaveAt(Player target)
    {
        var boss = fixture.SpawnNpc(map, 20, 20, template);
        boss.AggroTarget = target;
        boss.Properties["greatWhiteNextWave"] = fixture.World.TimeNow - 1;
        boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });
        return boss;
    }

    private void RunFor(double seconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            fixture.World.EventHandler.Update(fixture.World);
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void Hits_a_player_beside_him_for_his_percent_when_his_target_is_out_of_reach()
    {
        var far = Fighter(30, 30, "Far");
        var near = Fighter(21, 20, "Near");
        var boss = fixture.SpawnNpc(map, 20, 20, template);
        boss.AggroTarget = far;
        boss.AggroTargetToValue[far] = new NPC.Aggro(10, 0);
        boss.AggroTargetToValue[near] = new NPC.Aggro(5, 0);

        boss.Script!.Object.OnAttackEvent(boss, fixture.World);

        Assert.Equal(100000 - 8000, near.CurrentHP);
        Assert.Equal(100000, far.CurrentHP);
    }

    [Fact]
    public void Marks_a_cone_of_red_targets_toward_his_target()
    {
        var target = Fighter(20, 23, "Target");
        target.Sent.Clear();

        var boss = WaveAt(target);

        Assert.Equal(Direction.Down, boss.Facing);
        Assert.Empty(map.GroundZones.All);
        var sent = string.Join("\x1", target.Sent);
        var expected = new List<(int X, int Y)>();
        for (int forward = 1; forward <= 6; forward++)
            for (int side = -forward / 2; side <= forward / 2; side++)
                expected.Add((20 + side, 20 + forward));
        Assert.Equal(24, expected.Count);
        foreach (var (x, y) in expected)
            Assert.Contains(P.SpellTile(x, y, 900001, 30022), sent);
        Assert.DoesNotContain(P.SpellTile(19, 21, 900001, 30022), sent);
        Assert.DoesNotContain(P.SpellTile(16, 26, 900001, 30022), sent);
    }

    [Fact]
    public void Wave_hits_players_still_in_its_path_for_seventy_percent()
    {
        var caught = Fighter(20, 23, "Caught");
        var clear = Fighter(25, 23, "Clear");

        WaveAt(caught);
        RunFor(1.4);

        Assert.Equal(100000 - 70000, caught.CurrentHP);
        Assert.Equal(100000, clear.CurrentHP);
    }
}
