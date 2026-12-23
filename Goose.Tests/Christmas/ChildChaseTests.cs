using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChildChaseTests : IDisposable
{
    private const int PipId = 95101;
    private const int HollyId = 95102;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;

    public ChildChaseTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts", "NPC");
        Directory.CreateDirectory(scripts);
        File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", "NPC", "ChildChase.csx"),
            Path.Combine(scripts, "ChildChase.csx"), overwrite: true);
        map = fixture.AddBaseMap(65, "Hollybrook", 40, 40);
    }

    public void Dispose() => fixture.Dispose();

    private NPC Spawn(int id, int x, int y, string scriptParams)
    {
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/ChildChase.csx");
        var template = fixture.AddNpcTemplate(id, "Child " + id, t =>
        {
            t.Script = script;
            t.ScriptParams = scriptParams;
            t.CanMove = false;
        });
        return fixture.SpawnNpc(map, x, y, template);
    }

    private static string Params(string role, int partner, double chase = 1000, double idle = 0) =>
        $"{{\"role\":\"{role}\",\"partner\":{partner},\"area\":[5,5,25,25],\"chaseSeconds\":{chase},\"idleSeconds\":{idle}}}";

    private static int Distance(NPC a, NPC b) => Math.Abs(a.MapX - b.MapX) + Math.Abs(a.MapY - b.MapY);

    [Fact]
    public void Chaser_closes_in_on_the_runner()
    {
        var pip = Spawn(PipId, 6, 15, Params("chaser", HollyId));
        var holly = Spawn(HollyId, 20, 15, Params("runner", PipId, chase: 0));

        for (int i = 0; i < 5; i++) pip.OnMoveEvent(fixture.World);

        Assert.Equal(9, Distance(pip, holly));
    }

    [Fact]
    public void Runner_flees_and_stays_inside_the_area()
    {
        var pip = Spawn(PipId, 15, 15, Params("chaser", HollyId, chase: 0));
        var holly = Spawn(HollyId, 16, 15, Params("runner", PipId));

        int farthest = 0;
        for (int i = 0; i < 60; i++)
        {
            holly.OnMoveEvent(fixture.World);
            Assert.InRange(holly.MapX, 5, 25);
            Assert.InRange(holly.MapY, 5, 25);
            farthest = Math.Max(farthest, Distance(pip, holly));
        }

        Assert.True(farthest >= 6);
    }

    [Fact]
    public void Both_stand_still_and_face_each_other_while_idle()
    {
        var pip = Spawn(PipId, 10, 15, Params("chaser", HollyId, chase: 0));
        var holly = Spawn(HollyId, 14, 15, Params("runner", PipId, chase: 0));

        pip.OnMoveEvent(fixture.World);
        holly.OnMoveEvent(fixture.World);

        Assert.Equal((10, 15), (pip.MapX, pip.MapY));
        Assert.Equal((14, 15), (holly.MapX, holly.MapY));
        Assert.Equal(Direction.Right, pip.Facing);
        Assert.Equal(Direction.Left, holly.Facing);
    }

    [Fact]
    public void Runner_caught_against_the_area_edge_slips_around_the_chaser()
    {
        var pip = Spawn(PipId, 6, 15, Params("chaser", HollyId, chase: 0));
        var holly = Spawn(HollyId, 5, 15, Params("runner", PipId));

        for (int i = 0; i < 10; i++) holly.OnMoveEvent(fixture.World);

        Assert.True(Distance(pip, holly) >= 4, $"holly stuck at {holly.MapX},{holly.MapY}");
    }

    [Fact]
    public void Moves_once_per_speed_interval_after_spawning()
    {
        var holly = Spawn(HollyId, 24, 15, Params("runner", PipId, chase: 0));
        var pip = Spawn(PipId, 6, 15, $"{{\"role\":\"chaser\",\"partner\":{HollyId},\"area\":[5,5,25,25],\"speed\":0.5,\"chaseSeconds\":1000,\"idleSeconds\":0}}");

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 2.2)
        {
            fixture.World.EventHandler.Update(fixture.World);
            Thread.Sleep(5);
        }

        Assert.InRange(pip.MapX - 6, 3, 5);
    }

    [Fact]
    public void Tagging_swaps_who_is_it_so_neither_stays_pinned_to_the_bottom_edge()
    {
        var pip = Spawn(PipId, 15, 24, Fast("chaser", HollyId));
        var holly = Spawn(HollyId, 15, 25, Fast("runner", PipId));

        int pipHighest = pip.MapY, hollyHighest = holly.MapY;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 6 && (pipHighest > 15 || hollyHighest > 15))
        {
            fixture.World.EventHandler.Update(fixture.World);
            pipHighest = Math.Min(pipHighest, pip.MapY);
            hollyHighest = Math.Min(hollyHighest, holly.MapY);
            Thread.Sleep(2);
        }

        Assert.True(pipHighest <= 15 && hollyHighest <= 15, $"pip got to y={pipHighest}, holly to y={hollyHighest}");
    }

    [Fact]
    public void The_tagged_child_becomes_it_and_waits_while_the_other_runs()
    {
        var pip = Spawn(PipId, 15, 15, Params("chaser", HollyId));
        var holly = Spawn(HollyId, 16, 15, Params("runner", PipId));

        pip.OnMoveEvent(fixture.World);
        holly.OnMoveEvent(fixture.World);
        for (int i = 0; i < 3; i++) pip.OnMoveEvent(fixture.World);

        Assert.Equal((16, 15), (holly.MapX, holly.MapY));
        Assert.True(Distance(pip, holly) >= 3, $"pip stayed at {pip.MapX},{pip.MapY}");
    }

    [Fact]
    public void Whoever_is_it_runs_a_little_faster()
    {
        var pip = Spawn(PipId, 15, 15, Params("chaser", HollyId));
        var holly = Spawn(HollyId, 16, 15, Params("runner", PipId));

        pip.OnMoveEvent(fixture.World);
        holly.OnMoveEvent(fixture.World);
        pip.OnMoveEvent(fixture.World);

        Assert.Equal(0.4 * 0.8, holly.MoveSpeed, 3);
        Assert.Equal(0.4, pip.MoveSpeed, 3);
    }

    [Fact]
    public void A_diagonal_touch_counts_as_a_tag()
    {
        var pip = Spawn(PipId, 15, 15, Params("chaser", HollyId));
        var holly = Spawn(HollyId, 16, 16, Params("runner", PipId));

        pip.OnMoveEvent(fixture.World);

        Assert.True(holly.Properties.TryGetProperty<bool>("chaseIsIt", out var it) && it);
        Assert.Equal((15, 15), (pip.MapX, pip.MapY));
    }

    private static string Fast(string role, int partner) =>
        $"{{\"role\":\"{role}\",\"partner\":{partner},\"area\":[5,5,25,25],\"speed\":0.05,\"tagPauseSeconds\":0.2,\"chaseSeconds\":1000,\"idleSeconds\":0}}";
}
