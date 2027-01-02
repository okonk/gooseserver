using System.Diagnostics;
using Goose.Events;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests;

public sealed class DungeonTrapsScriptTests
{
    private static readonly (int X, int Y) Start = (15, 29), SpikeLever = (12, 20), Altar = (5, 25), FloorLever = (20, 2);

    private sealed class Kit : IDisposable
    {
        private long clock = Stopwatch.GetTimestamp();
        private readonly NPCTemplate boss;
        private readonly int[] leftRows;

        public TestWorldFixture Fixture { get; } = new();
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }

        public Kit(string scriptParams = "left=700 right=701", params int[] leftRows)
        {
            this.leftRows = leftRows.Length > 0 ? leftRows : [14, 16];
            Map = Fixture.AddBaseMap(4, "Dungeon", 30, 30);
            Map.ScriptParams = scriptParams;
            Map.Script = Fixture.CompileMapScript(Shipped(), "DungeonTraps.csx");
            UseTestClock();
            Load();
            boss = Fixture.AddNpcTemplate(700, "Left Boss");
            Player = Join(15, 28, "Tester", 1);
        }

        public void UseTestClock() =>
            Map.Script!.Object.GetType().GetField("Clock")!.SetValue(Map.Script.Object, (Func<GameWorld, long>)(_ => clock));

        public void Reload()
        {
            Load();
            Wait(0);
        }

        private void Load()
        {
            var script = Map.Script!.Object;
            script.OnLoad(Map, Fixture.World);
            for (int y = 1; y <= 30; y++)
                for (int x = 1; x <= 30; x++)
                    for (int layer = 0; layer < 5; layer++)
                    {
                        var (graphic, sheet) = TileAt(x, y, layer);
                        script.OnLoadTile(Map, x, y, layer, graphic, (short)sheet, 0, Fixture.World);
                    }
        }

        private (int, int) TileAt(int x, int y, int layer)
        {
            if (layer == 0) return (11, 30055);
            if (layer == 2)
                return (x, y) == SpikeLever ? (821262, 20409)
                    : (x, y) == Altar ? (821257, 20409)
                    : (x, y) == FloorLever ? (821263, 20409)
                    : (0, 0);
            if (layer != 1) return (0, 0);
            if ((x, y) == Start) return (25, 30056);
            if (y == 22 && x is >= 12 and <= 18) return (3, 30058);
            if (leftRows.Contains(y) && x is >= 2 and <= 6) return (4, 30058);
            if ((x is 3 or 7) && (y is 24 or 26)) return (11, 30058);
            if (y == 8 && (x is >= 2 and <= 6 or >= 22 and <= 26)) return (15, 30058);
            if (x is >= 20 and <= 26 && y is >= 12 and <= 18) return ((x, y) == (23, 18) ? 28 : 22, 30058);
            return (0, 0);
        }

        public TestWorldFixture.CapturingPlayer Join(int x, int y, string name, int loginId)
        {
            var player = Fixture.CommandPlayerOn(Map, x, y, name);
            player.LoginID = loginId;
            player.BaseStats = new AttributeSet { HP = 1000, MP = 1000 };
            player.MaxStats = player.BaseStats + new AttributeSet();
            player.CurrentHP = 1000;
            Map.SetCharacter(player, x, y);
            Map.AddPlayer(player, Fixture.World);
            return player;
        }

        public NPC SpawnBoss() => Fixture.SpawnNpc(Map, 4, 11, boss);

        public void Step(Player player, int x, int y)
        {
            player.MoveTo(Fixture.World, x, y);
            RunTimers();
        }

        public void Face(Player player, int x, int y, Direction direction)
        {
            player.MoveTo(Fixture.World, x, y);
            player.Facing = direction;
            Wait(0);
        }

        public void Wait(double seconds)
        {
            clock += (long)(seconds * Stopwatch.Frequency);
            Update();
            RunTimers();
        }

        private void Update()
        {
            var script = Map.Script!.Object;
            script.GetType().GetMethod("Update", [typeof(Map), typeof(GameWorld)])!.Invoke(script, [Map, Fixture.World]);
        }

        private void RunTimers()
        {
            Thread.SpinWait(50);
            Fixture.World.EventHandler.Update(Fixture.World);
        }

        public int Graphic(int x, int y, TestWorldFixture.CapturingPlayer? viewer = null)
        {
            string prefix = $"TUP{x},{y},";
            string? last = (viewer ?? Player).Sent.LastOrDefault(p => p.StartsWith(prefix));
            return last is null ? -1 : int.Parse(last[prefix.Length..].Split(',')[2]);
        }

        public bool Burning(int x, int y) => Live(x, y, "firewall");
        public bool Smoking(int x, int y) => Live(x, y, "firewarning");

        private bool Live(int x, int y, string name)
        {
            string tail = $"{x},{y},{name}";
            string? last = Player.Sent.LastOrDefault(p => p.StartsWith("APM" + tail) || p.StartsWith("RPM" + tail));
            return last is not null && last.StartsWith("APM");
        }

        public void AssertCaught(Player player)
        {
            Assert.Equal(1, player.CurrentHP);
            Assert.InRange(player.MapX, Start.X - 1, Start.X + 1);
            Assert.InRange(player.MapY, Start.Y - 1, Start.Y + 1);
        }

        public static void AssertSafe(Player player, int x, int y)
        {
            Assert.Equal((x, y), (player.MapX, player.MapY));
            Assert.Equal(1000, player.CurrentHP);
        }

        public void Dispose() => Fixture.Dispose();
    }

    [Fact]
    public void First_spikes_cycle_and_can_be_timed()
    {
        using var kit = new Kit();
        Assert.Equal(1, kit.Graphic(14, 22));
        kit.Step(kit.Player, 14, 22);
        Kit.AssertSafe(kit.Player, 14, 22);

        kit.Step(kit.Player, 14, 21);
        kit.Wait(2.1);
        Assert.Equal(2, kit.Graphic(14, 22));
        kit.Wait(0.8);
        Assert.Equal(3, kit.Graphic(14, 22));
        kit.Step(kit.Player, 14, 22);

        kit.AssertCaught(kit.Player);
    }

    [Fact]
    public void Spikes_catch_someone_standing_on_them_after_a_short_grace()
    {
        using var kit = new Kit();
        kit.Step(kit.Player, 14, 22);

        kit.Wait(2.85);
        Kit.AssertSafe(kit.Player, 14, 22);
        kit.Wait(0.4);

        kit.AssertCaught(kit.Player);
    }

    [Fact]
    public void Spike_lever_jams_the_first_spikes_for_ten_minutes()
    {
        using var kit = new Kit();
        kit.Face(kit.Player, 13, 20, Direction.Left);
        Assert.Equal(5, kit.Graphic(14, 22));
        kit.Player.Facing = Direction.Up;

        kit.Wait(3);
        kit.Step(kit.Player, 14, 22);
        Kit.AssertSafe(kit.Player, 14, 22);

        kit.Step(kit.Player, 14, 21);
        kit.Wait(600);
        Assert.NotEqual(5, kit.Graphic(14, 22));
    }

    [Fact]
    public void Left_spikes_rise_row_by_row_and_can_be_timed_without_the_puzzle()
    {
        using var kit = new Kit();
        kit.Step(kit.Player, 4, 15);
        (int, int) Rows() => (kit.Graphic(4, 16), kit.Graphic(4, 14));
        Assert.Equal((1, 1), Rows());

        kit.Wait(2.1);
        Assert.Equal((2, 1), Rows());
        kit.Wait(0.6);
        Assert.Equal((2, 2), Rows());
        kit.Wait(0.2);
        Assert.Equal((4, 2), Rows());
        kit.Wait(0.6);
        Assert.Equal((4, 4), Rows());
        kit.Wait(1);
        Kit.AssertSafe(kit.Player, 4, 15);
        kit.Wait(0.9);
        Assert.Equal((1, 4), Rows());
        kit.Wait(0.6);
        Assert.Equal((1, 1), Rows());
        kit.Step(kit.Player, 4, 14);
        Kit.AssertSafe(kit.Player, 4, 14);

        kit.Step(kit.Player, 4, 13);
        kit.Wait(2.9);
        kit.Step(kit.Player, 4, 14);
        kit.AssertCaught(kit.Player);
    }

    [Fact]
    public void The_last_left_rows_are_up_for_someone_running_with_the_first_ones()
    {
        int[] rows = [20, 18, 16, 14, 12];
        using var kit = new Kit(leftRows: rows);
        kit.Wait(5.3 * 2);

        var up = new List<bool>();
        foreach (int y in rows)
        {
            up.Add(kit.Graphic(4, y) == 4);
            kit.Wait(0.64);
        }

        Assert.Equal([false, false, false, true], up.Take(4));

        int guard = 0;
        foreach (int y in rows)
        {
            while (kit.Graphic(4, y) != 1 && guard++ < 200) kit.Wait(0.1);
            kit.Step(kit.Player, 4, y);
            kit.Wait(0.3);
            kit.Step(kit.Player, 4, y - 1);
            kit.Wait(0.3);
        }
        Kit.AssertSafe(kit.Player, 4, 11);
    }

    private static List<(int X, int Y)> WatchRunes(Kit kit)
    {
        (int X, int Y)[] runes = [(3, 24), (7, 24), (3, 26), (7, 26)];
        kit.Face(kit.Player, 5, 26, Direction.Up);
        kit.Player.Facing = Direction.Down;
        var order = new List<(int X, int Y)>();
        for (double t = 0; t < 3.6; t += 0.2)
        {
            foreach (var rune in runes)
                if (kit.Graphic(rune.X, rune.Y) == 12 && !order.Contains(rune)) order.Add(rune);
            kit.Wait(0.2);
        }
        Assert.Equal(4, order.Count);
        return order;
    }

    [Fact]
    public void Walking_the_runes_in_the_shown_order_jams_the_left_spikes()
    {
        using var kit = new Kit();
        foreach (var (x, y) in WatchRunes(kit)) kit.Step(kit.Player, x, y);

        Assert.Equal(5, kit.Graphic(4, 14));
        kit.Wait(3);
        Assert.Equal(5, kit.Graphic(4, 14));
        kit.Step(kit.Player, 4, 14);
        Kit.AssertSafe(kit.Player, 4, 14);
        kit.Step(kit.Player, 4, 13);

        kit.Wait(597);
        Assert.Equal(1, kit.Graphic(4, 14));
        kit.Wait(2.1);
        Assert.Equal((2, 1), (kit.Graphic(4, 16), kit.Graphic(4, 14)));
        kit.Wait(1.4);
        Assert.Equal(4, kit.Graphic(4, 14));
        kit.Step(kit.Player, 4, 14);
        kit.AssertCaught(kit.Player);
    }

    [Fact]
    public void A_wrong_rune_only_hurts_a_little_and_resets_the_puzzle()
    {
        using var kit = new Kit();
        var wrong = WatchRunes(kit)[2];
        kit.Step(kit.Player, wrong.X, wrong.Y);

        Assert.Equal(950, kit.Player.CurrentHP);
        Assert.Equal(wrong, (kit.Player.MapX, kit.Player.MapY));
        Assert.Equal(13, kit.Graphic(wrong.X, wrong.Y));
        Assert.NotEqual(5, kit.Graphic(4, 14));
        kit.Wait(2.1);
        Assert.Equal(11, kit.Graphic(wrong.X, wrong.Y));
    }

    private static readonly List<(int X, int Y)> Floor =
        [.. Enumerable.Range(20, 7).SelectMany(x => Enumerable.Range(12, 7).Select(y => (x, y)))];

    private static HashSet<(int X, int Y)> SafePath(Kit kit)
    {
        var script = kit.Map.Script!.Object;
        var sessions = (System.Collections.IDictionary)script.GetType()
            .GetField("sessions", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(script)!;
        var session = sessions[kit.Map.ID]!;
        return [.. (HashSet<(int X, int Y)>)session.GetType().GetField("Path")!.GetValue(session)!];
    }

    private static List<(int X, int Y)> Walk(HashSet<(int X, int Y)> path, (int X, int Y) from, int toY)
    {
        var came = new Dictionary<(int X, int Y), (int X, int Y)> { [from] = from };
        var queue = new Queue<(int X, int Y)>([from]);
        while (queue.TryDequeue(out var at))
        {
            if (at.Y == toY)
            {
                var route = new List<(int X, int Y)>();
                for (; at != from; at = came[at]) route.Insert(0, at);
                route.Insert(0, from);
                return route;
            }
            foreach (var next in new[] { (at.X + 1, at.Y), (at.X - 1, at.Y), (at.X, at.Y + 1), (at.X, at.Y - 1) })
                if (path.Contains(next) && came.TryAdd(next, at)) queue.Enqueue(next);
        }
        throw new InvalidOperationException("no route");
    }

    [Fact]
    public void The_floor_always_has_a_walkable_path_that_lights_up_underfoot()
    {
        using var kit = new Kit();
        Assert.Equal(28, kit.Graphic(23, 18));

        foreach (var (x, y) in Walk(SafePath(kit), (23, 18), 12))
        {
            kit.Step(kit.Player, x, y);
            Kit.AssertSafe(kit.Player, x, y);
            Assert.Equal(28, kit.Graphic(x, y));
        }
    }

    [Fact]
    public void The_path_never_ends_under_something_that_blocks_the_way_out()
    {
        using var kit = new Kit();
        int[] open = [22, 25];
        foreach (int x in Enumerable.Range(20, 7).Except(open)) kit.Map.SetTile(x, 11, new BlockedTile());
        var ends = new HashSet<int>();

        for (int i = 0; i < 200; i++)
        {
            kit.Reload();
            var path = SafePath(kit);
            Walk(path, (23, 18), 12);
            ends.Add(Assert.Single(path, c => c.Y == 12).X);
        }

        Assert.Equal(open, ends.Order());
    }

    [Fact]
    public void Falling_puts_you_back_in_front_of_the_floor_and_the_path_stays()
    {
        using var kit = new Kit();
        var path = SafePath(kit);
        var hole = Floor.First(c => !path.Contains(c));
        var lit = Walk(path, (23, 18), 12)[1];
        kit.Step(kit.Player, lit.X, lit.Y);

        kit.Step(kit.Player, hole.X, hole.Y);

        Assert.Equal(800, kit.Player.CurrentHP);
        Assert.InRange(kit.Player.MapX, 22, 24);
        Assert.InRange(kit.Player.MapY, 20, 22);
        var stun = Assert.Single(kit.Player.Buffs, b => b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun);
        Assert.Equal(5, stun.SpellEffect.Duration);
        var landed = (kit.Player.MapX, kit.Player.MapY);
        new MoveEvent { Player = kit.Player, Data = "M1" }.Ready(kit.Fixture.World);
        Assert.Equal(landed, (kit.Player.MapX, kit.Player.MapY));
        kit.Wait(10);
        Assert.Equal(30, kit.Graphic(hole.X, hole.Y));
        Assert.Equal(28, kit.Graphic(lit.X, lit.Y));
        Assert.True(path.SetEquals(SafePath(kit)));
        foreach (var (x, y) in Walk(path, (23, 18), 12)) kit.Step(kit.Player, x, y);
        Assert.Equal(12, kit.Player.MapY);
    }

    [Fact]
    public void The_path_resets_once_everyone_has_left_the_floor_alone()
    {
        using var kit = new Kit();
        var path = SafePath(kit);
        var hole = Floor.First(c => !path.Contains(c));
        var lit = Walk(path, (23, 18), 12)[1];
        kit.Step(kit.Player, lit.X, lit.Y);
        kit.Step(kit.Player, hole.X, hole.Y);

        kit.Wait(61);

        Assert.NotEqual(30, kit.Graphic(hole.X, hole.Y));
    }

    [Fact]
    public void Falling_over_and_over_never_kills()
    {
        using var kit = new Kit();
        var path = SafePath(kit);
        var hole = Floor.First(c => !path.Contains(c));
        for (int i = 0; i < 7; i++) kit.Step(kit.Player, hole.X, hole.Y);
        Assert.Single(kit.Player.Buffs);
        Assert.Equal(1, kit.Player.CurrentHP);
    }

    [Fact]
    public void Floor_lever_drops_the_false_floor_and_lights_the_path_for_ten_minutes()
    {
        using var kit = new Kit();
        var path = SafePath(kit);
        var hole = Floor.First(c => !path.Contains(c));
        kit.Face(kit.Player, 21, 2, Direction.Left);
        kit.Player.Facing = Direction.Up;

        Assert.All(Floor, c => Assert.Equal(path.Contains(c) ? 28 : 30, kit.Graphic(c.X, c.Y)));
        foreach (var (x, y) in Walk(path, (23, 18), 12))
        {
            kit.Step(kit.Player, x, y);
            Kit.AssertSafe(kit.Player, x, y);
        }
        kit.Step(kit.Player, hole.X, hole.Y);
        Assert.Equal(800, kit.Player.CurrentHP);
        Assert.InRange(kit.Player.MapY, 20, 22);

        kit.Wait(599);
        Assert.True(path.SetEquals(SafePath(kit)));
        kit.Wait(1.1);
        Assert.DoesNotContain(Floor, c => kit.Graphic(c.X, c.Y) == 30);
        Assert.Equal((23, 18), Assert.Single(Floor, c => kit.Graphic(c.X, c.Y) == 28));
    }

    [Fact]
    public void Fire_blocks_while_the_boss_lives_then_cycles_with_smoke_first()
    {
        using var kit = new Kit();
        var boss = kit.SpawnBoss();
        kit.Wait(0);
        foreach (var t in new[] { 0.0, 4, 4, 4 })
        {
            kit.Wait(t);
            Assert.True(kit.Burning(4, 8));
            Assert.IsType<BlockedTile>(kit.Map.GetTile(4, 8));
        }

        boss.State = NPC.States.Dead;
        kit.Wait(0.1);
        Assert.False(kit.Burning(4, 8));
        Assert.Null(kit.Map.GetTile(4, 8));
        kit.Step(kit.Player, 4, 8);
        Kit.AssertSafe(kit.Player, 4, 8);
        kit.Step(kit.Player, 4, 9);

        kit.Wait(3);
        Assert.True(kit.Smoking(4, 8));
        Assert.False(kit.Burning(4, 8));
        kit.Wait(1.5);
        Assert.False(kit.Smoking(4, 8));
        Assert.True(kit.Burning(4, 8));
        kit.Step(kit.Player, 4, 8);
        kit.AssertCaught(kit.Player);

        boss.State = NPC.States.Alive;
        kit.Wait(0.2);
        Assert.IsType<BlockedTile>(kit.Map.GetTile(4, 8));
    }

    [Fact]
    public void The_other_sides_fire_ignores_this_boss()
    {
        using var kit = new Kit();
        kit.SpawnBoss();
        kit.Wait(0);

        Assert.IsType<BlockedTile>(kit.Map.GetTile(4, 8));
        Assert.Null(kit.Map.GetTile(24, 8));
    }

    [Fact]
    public void People_above_the_blocking_fire_can_leave_through_it_unhurt()
    {
        using var kit = new Kit();
        kit.SpawnBoss();
        kit.Wait(0);

        kit.Face(kit.Player, 4, 7, Direction.Down);

        Kit.AssertSafe(kit.Player, 4, 9);
    }

    [Fact]
    public void Someone_in_the_fire_when_the_boss_returns_is_moved_out_unhurt()
    {
        using var kit = new Kit();
        kit.Step(kit.Player, 4, 8);
        kit.SpawnBoss();
        kit.Wait(0);

        Kit.AssertSafe(kit.Player, 4, 9);
    }

    [Fact]
    public void An_item_dropped_on_a_vent_is_not_wiped_by_the_fire()
    {
        using var kit = new Kit();
        var item = new ItemTile();
        kit.Map.SetTile(4, 8, item);
        kit.SpawnBoss();
        kit.Wait(0);

        Assert.Same(item, kit.Map.GetTile(4, 8));
        kit.Step(kit.Player, 4, 8);
        Assert.NotEqual((4, 8), (kit.Player.MapX, kit.Player.MapY));
    }

    [Fact]
    public void Latecomers_see_the_current_traps()
    {
        using var kit = new Kit();
        kit.Face(kit.Player, 13, 20, Direction.Left);

        var late = kit.Join(16, 28, "Late", 2);

        Assert.Equal(5, kit.Graphic(14, 22, late));
        Assert.Equal(1, late.Sent.Count(p => p.StartsWith("TUP14,22,")));
    }

    [Fact]
    public void A_dimension_copy_has_its_own_working_traps()
    {
        using var kit = new Kit();
        kit.Face(kit.Player, 13, 20, Direction.Left);
        var copy = kit.Map.CloneAs(100004, "Dungeon II");
        kit.Fixture.World.MapHandler.Maps[copy.ID] = copy;
        var visitor = kit.Fixture.CommandPlayerOn(copy, 15, 28, "Visitor");
        visitor.LoginID = 9;
        copy.AddPlayer(visitor, kit.Fixture.World);

        Assert.Equal(5, kit.Graphic(14, 22));
        Assert.Equal(1, kit.Graphic(14, 22, visitor));
    }

    [Fact]
    public void Traps_keep_working_after_scripts_are_reloaded()
    {
        using var kit = new Kit();
        kit.SpawnBoss();
        kit.Wait(0);

        kit.Map.Script!.LoadScript();
        kit.UseTestClock();
        kit.Wait(0.1);

        Assert.True(kit.Burning(4, 8));
        kit.Wait(3.5);
        Assert.Equal(4, kit.Graphic(4, 14));
        kit.Step(kit.Player, 4, 14);
        kit.AssertCaught(kit.Player);
    }

    private static string Shipped()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "Goose", "Data", "Illutia", "Scripts", "Map", "DungeonTraps.csx");
            if (File.Exists(path)) return File.ReadAllText(path);
        }
        throw new FileNotFoundException("DungeonTraps.csx");
    }
}
