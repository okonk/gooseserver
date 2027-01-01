using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Events;
using Goose.Scripting;

public class DungeonTraps : BaseMapScript
{
    private const int TrapSheet = 30058, DetailSheet = 30056, PropSheet = 20409;
    private const int SpikesDown = 1, SpikesRising = 2, SpikesUp = 3, SpikesUpBloody = 4, SpikesJammed = 5;
    private const int RuneDark = 11, RuneFlash = 12, RuneWrong = 13, RuneLit = 14;
    private const int Vent = 15, BrickFirst = 22, BrickLast = 27, BrickSafe = 28, BrickHole = 30, SolidFloor = 0;
    private const int StartMat = 25, SpikeLever = 821262, RuneAltar = 821257, FloorLever = 821263;
    private const int DimensionOffset = 100000;

    private const double TickSeconds = 0.2;
    private const double SolvedSeconds = 600;
    private const double SpikeDownSeconds = 2, SpikeWarnSeconds = 0.8, SpikeUpSeconds = 2.5;
    private const double RearmWarnSeconds = 2;
    private const double FireClearSeconds = 3, FireSmokeSeconds = 1.5, FireBurnSeconds = 4;
    private const double StandingGraceSeconds = 0.3;
    private const double RuneStepSeconds = 0.9, RuneGapSeconds = 0.25, RuneAnswerSeconds = 20, RuneWrongSeconds = 2;
    private const double FloorShiftSeconds = 2, FloorIdleSeconds = 30;
    private const double RuneDamage = 0.05;

    private const string Flames = "firewall", Smoke = "firewarning";

    private readonly Dictionary<int, Session> sessions = [];

    public Func<GameWorld, long> Clock = world => world.TimeNow;

    private enum RunePhase { Idle, Showing, Answering, Wrong }

    private enum FireMode { Blocking, Clear, Smoke, Burning }

    private sealed class FireWall
    {
        public required (int X, int Y)[] Cells;
        public required string BossKey;
        public FireMode? Mode;
        public long CycleStart, ModeSince;
        public bool BossWasAlive;
    }

    private sealed class Session
    {
        public required MapScriptData Tiles;
        public (int X, int Y) Start;
        public (int X, int Y)? SpikeLever, FloorLever, Altar;
        public HashSet<(int X, int Y)> FirstSpikes = [], LeftSpikes = [], Floor = [];
        public (int X, int Y)[] Runes = [];
        public FireWall[] Fires = [];
        public (int X, int Y) FloorEntry;

        public Dictionary<(int X, int Y), (int Graphic, bool Blocked)> Shown = [];
        public HashSet<int> Caught = [];
        public bool Ticking;

        public long SpikeCycleStart, SpikesOffUntil, LeftOffUntil, FloorOffUntil;
        public bool FirstUp, LeftUp;
        public long FirstUpSince, LeftUpSince;

        public RunePhase RunePhase;
        public long RunePhaseStart;
        public int[] RuneOrder = [];
        public int RunesRight;
        public int WrongRune;

        public HashSet<(int X, int Y)> Path = [], Revealed = [], Holes = [];
        public long FloorShiftAt, FloorLastUsed;
        public bool FloorWasOff;
    }

    public override void OnLoad(Map map, GameWorld world)
    {
        map.ScriptStore = new MapScriptData();
        sessions.Remove(map.ID);
    }

    public override void OnLoadTile(Map map, int x, int y, int layerNumber, int graphic, short sheet, int flags, GameWorld world)
    {
        if (map.ScriptStore is not MapScriptData data) return;
        var tile = data.GetDynamicTile(x, y, map.Width);
        if (tile is null)
        {
            tile = new DynamicTile(x, y, flags);
            data.SetDynamicTile(x, y, map.Width, tile);
        }
        tile.LayerInfo.Add(graphic);
        tile.LayerInfo.Add(sheet);

        if (layerNumber == 4 && !IsTrapTile(tile) && !IsProp(tile, SpikeLever) && !IsProp(tile, FloorLever) && !IsProp(tile, RuneAltar) && !IsStart(tile))
            data.DynamicTiles.Remove(y * map.Width + x);
    }

    public override void OnPlayerEntered(Map map, Player player, GameWorld world)
    {
        if (player is Pet || Get(map, world) is not { } s) return;
        Update(map, s, world);
        foreach (var (cell, shown) in s.Shown)
            if (shown != (Original(map, s, cell), false))
                world.Send(player, Packet(map, s, cell, shown.Graphic, shown.Blocked));
        StartTicking(map, s, world);
    }

    public override void OnPlayerMove(Map map, Player player, GameWorld world)
    {
        if (player is Pet || Get(map, world) is not { } s) return;
        StartTicking(map, s, world);
        if (player.IsDead) return;

        long now = Clock(world);
        var cell = (player.MapX, player.MapY);

        if ((s.FirstUp && s.FirstSpikes.Contains(cell)) || (s.LeftUp && s.LeftSpikes.Contains(cell)))
            Catch(map, s, player, "The spikes run you through!", world);
        else if (s.Fires.Any(f => f.Mode is FireMode.Blocking or FireMode.Burning && f.Cells.Contains(cell)))
            Catch(map, s, player, "The flames engulf you!", world);
        else if (s.Floor.Contains(cell))
            StepOnFloor(map, s, player, cell, now, world);
        else if (Array.IndexOf(s.Runes, cell) is var rune and >= 0)
            StepOnRune(map, s, player, rune, now, world);
    }

    public void Update(Map map, GameWorld world)
    {
        if (Get(map, world) is { } s) Update(map, s, world);
    }

    private void StartTicking(Map map, Session s, GameWorld world)
    {
        if (s.Ticking) return;
        s.Ticking = true;
        ScheduleTick(map, s, world);
    }

    private void ScheduleTick(Map map, Session s, GameWorld world) => ScriptTimerEvent.Create(() =>
    {
        // /reloadscripts swaps in a new script object; the old one must stop driving the map.
        bool current = map.Script is { } script && ReferenceEquals(script.Object, this)
            && sessions.TryGetValue(map.ID, out var live) && ReferenceEquals(live, s);
        if (!current || !People(map).Any())
        {
            s.Ticking = false;
            return;
        }
        try
        {
            Update(map, s, world);
        }
        finally
        {
            ScheduleTick(map, s, world);
        }
    }, TimeSpan.FromSeconds(TickSeconds), world);

    private void Update(Map map, Session s, GameWorld world)
    {
        long now = Clock(world);
        UseLevers(map, s, now, world);
        UpdateFirstSpikes(map, s, now, world);
        UpdateLeftSpikes(map, s, now, world);
        UpdateRunes(map, s, now, world);
        UpdateFloor(map, s, now, world);
        foreach (var fire in s.Fires) UpdateFire(map, s, fire, now, world);
    }

    private void UseLevers(Map map, Session s, long now, GameWorld world)
    {
        foreach (var player in People(map).Where(p => !p.IsDead).ToList())
        {
            var facing = Facing(player);
            if (facing == s.SpikeLever && now >= s.SpikesOffUntil)
            {
                s.SpikesOffUntil = now + Ticks(SolvedSeconds, world);
                Say(map, $"{player.Name} pulls the lever. The entrance spikes jam shut.", world);
            }
            else if (facing == s.FloorLever && now >= s.FloorOffUntil)
            {
                s.FloorOffUntil = now + Ticks(SolvedSeconds, world);
                Say(map, $"{player.Name} pulls the lever. The crumbling floor locks solid.", world);
            }
            else if (facing == s.Altar && s.RunePhase == RunePhase.Idle && now >= s.LeftOffUntil && s.Runes.Length > 0)
            {
                s.RuneOrder = Enumerable.Range(0, s.Runes.Length).OrderBy(_ => world.Random.Next()).ToArray();
                s.RunesRight = 0;
                SetRunePhase(s, RunePhase.Showing, now);
                Say(map, "The altar hums. Watch the runes, then walk them in the same order.", world);
            }
        }
    }

    private void UpdateFirstSpikes(Map map, Session s, long now, GameWorld world)
    {
        if (now < s.SpikesOffUntil)
        {
            s.FirstUp = false;
            s.SpikeCycleStart = s.SpikesOffUntil;
            foreach (var cell in s.FirstSpikes) Show(map, s, cell, SpikesJammed, false, world);
            return;
        }

        double at = Seconds(now - s.SpikeCycleStart, world) % (SpikeDownSeconds + SpikeWarnSeconds + SpikeUpSeconds);
        bool up = at >= SpikeDownSeconds + SpikeWarnSeconds;
        if (up && !s.FirstUp) s.FirstUpSince = now;
        s.FirstUp = up;
        ShowSpikes(map, s, s.FirstSpikes, up, at >= SpikeDownSeconds, world);
        if (up) CatchStanding(map, s, s.FirstSpikes, s.FirstUpSince, now, "The spikes run you through!", world);
    }

    private void UpdateLeftSpikes(Map map, Session s, long now, GameWorld world)
    {
        if (now < s.LeftOffUntil)
        {
            s.LeftUp = false;
            foreach (var cell in s.LeftSpikes) Show(map, s, cell, SpikesJammed, false, world);
            return;
        }

        bool up = s.LeftOffUntil == 0 || Seconds(now - s.LeftOffUntil, world) >= RearmWarnSeconds;
        if (up && !s.LeftUp) s.LeftUpSince = now;
        s.LeftUp = up;
        ShowSpikes(map, s, s.LeftSpikes, up, true, world);
        if (up) CatchStanding(map, s, s.LeftSpikes, s.LeftUpSince, now, "The spikes run you through!", world);
    }

    private void ShowSpikes(Map map, Session s, IEnumerable<(int X, int Y)> cells, bool up, bool rising, GameWorld world)
    {
        foreach (var cell in cells)
            Show(map, s, cell, up ? Original(map, s, cell) : rising ? SpikesRising : SpikesDown, false, world);
    }

    private void UpdateRunes(Map map, Session s, long now, GameWorld world)
    {
        if (now < s.LeftOffUntil)
        {
            foreach (var cell in s.Runes) Show(map, s, cell, RuneLit, false, world);
            return;
        }

        double at = Seconds(now - s.RunePhaseStart, world);
        if (s.RunePhase == RunePhase.Showing && at >= s.Runes.Length * RuneStepSeconds)
        {
            SetRunePhase(s, RunePhase.Answering, now);
            at = 0;
        }
        else if (s.RunePhase == RunePhase.Answering && at >= RuneAnswerSeconds)
        {
            SetRunePhase(s, RunePhase.Idle, now);
            Say(map, "The runes fade. Face the altar to see them again.", world);
        }
        else if (s.RunePhase == RunePhase.Wrong && at >= RuneWrongSeconds)
            SetRunePhase(s, RunePhase.Idle, now);

        int flashing = s.RunePhase == RunePhase.Showing && at % RuneStepSeconds >= RuneGapSeconds
            ? s.RuneOrder[(int)(at / RuneStepSeconds)]
            : -1;
        for (int i = 0; i < s.Runes.Length; i++)
        {
            int graphic = i == flashing ? RuneFlash
                : s.RunePhase == RunePhase.Answering && s.RuneOrder.Take(s.RunesRight).Contains(i) ? RuneLit
                : s.RunePhase == RunePhase.Wrong && i == s.WrongRune ? RuneWrong
                : RuneDark;
            Show(map, s, s.Runes[i], graphic, false, world);
        }
    }

    private void StepOnRune(Map map, Session s, Player player, int rune, long now, GameWorld world)
    {
        if (s.RunePhase != RunePhase.Answering || s.RuneOrder.Take(s.RunesRight).Contains(rune)) return;

        if (s.RuneOrder[s.RunesRight] == rune)
        {
            s.RunesRight++;
            if (s.RunesRight == s.Runes.Length)
            {
                SetRunePhase(s, RunePhase.Idle, now);
                s.LeftOffUntil = now + Ticks(SolvedSeconds, world);
                Say(map, $"{player.Name} lights the last rune. The spikes to the north jam shut.", world);
                UpdateLeftSpikes(map, s, now, world);
            }
        }
        else
        {
            s.WrongRune = rune;
            SetRunePhase(s, RunePhase.Wrong, now);
            world.Send(player, P.ServerMessage("The wrong rune burns your feet."));
            if (player.IsScriptTargetable)
                SetHealth(player, Math.Max(1, player.CurrentHP - (long)(player.MaxHP * RuneDamage)), world);
        }
        UpdateRunes(map, s, now, world);
    }

    private static void SetRunePhase(Session s, RunePhase phase, long now)
    {
        s.RunePhase = phase;
        s.RunePhaseStart = now;
    }

    private void UpdateFloor(Map map, Session s, long now, GameWorld world)
    {
        if (s.Floor.Count == 0) return;

        if (now < s.FloorOffUntil)
        {
            s.FloorWasOff = true;
            s.FloorShiftAt = 0;
            foreach (var cell in s.Floor) Show(map, s, cell, SolidFloor, false, world);
            return;
        }

        if (People(map).Any(p => s.Floor.Contains((p.MapX, p.MapY)))) s.FloorLastUsed = now;
        bool explored = s.Revealed.Count > 1;
        bool idle = explored && Seconds(now - s.FloorLastUsed, world) >= FloorIdleSeconds;

        if (s.Path.Count == 0 || s.FloorWasOff || idle || (s.FloorShiftAt != 0 && now >= s.FloorShiftAt))
            NewPath(map, s, world);

        foreach (var cell in s.Floor)
            Show(map, s, cell, s.Holes.Contains(cell) ? BrickHole : s.Revealed.Contains(cell) ? BrickSafe : Original(map, s, cell), false, world);
    }

    private void StepOnFloor(Map map, Session s, Player player, (int X, int Y) cell, long now, GameWorld world)
    {
        if (now < s.FloorOffUntil) return;
        if (s.Path.Count == 0 || s.FloorWasOff) UpdateFloor(map, s, now, world);

        s.FloorLastUsed = now;
        if (s.Path.Contains(cell))
            s.Revealed.Add(cell);
        else if (player.IsScriptTargetable)
        {
            s.Holes.Add(cell);
            Catch(map, s, player, "The floor gives way beneath you!", world);
            if (s.FloorShiftAt == 0)
            {
                s.FloorShiftAt = now + Ticks(FloorShiftSeconds, world);
                foreach (var other in People(map).Where(p => p != player && s.Floor.Contains((p.MapX, p.MapY))))
                    world.Send(other, P.ServerMessage("The floor groans. The safe path is about to change!"));
            }
        }
        UpdateFloor(map, s, now, world);
    }

    private static void NewPath(Map map, Session s, GameWorld world)
    {
        s.Path.Clear();
        s.Revealed.Clear();
        s.Holes.Clear();
        s.FloorShiftAt = 0;
        s.FloorWasOff = false;

        int x = s.FloorEntry.X;
        int top = s.Floor.Min(c => c.Y);
        s.Path.Add(s.FloorEntry);
        s.Revealed.Add(s.FloorEntry);
        for (int y = s.FloorEntry.Y; y > top; y--)
        {
            int target = world.Random.Next(s.Floor.Min(c => c.X), s.Floor.Max(c => c.X) + 1);
            while (x != target && s.Floor.Contains((x + Math.Sign(target - x), y)))
            {
                x += Math.Sign(target - x);
                s.Path.Add((x, y));
            }
            s.Path.Add((x, y - 1));
        }

        foreach (var (px, py) in People(map).Select(p => (p.MapX, p.MapY)).Where(s.Floor.Contains).ToList())
        {
            int nearest = s.Path.Where(c => c.Y == py).MinBy(c => Math.Abs(c.X - px)).X;
            for (int cx = Math.Min(px, nearest); cx <= Math.Max(px, nearest); cx++)
            {
                s.Path.Add((cx, py));
                s.Revealed.Add((cx, py));
            }
        }
    }

    private void UpdateFire(Map map, Session s, FireWall fire, long now, GameWorld world)
    {
        bool alive = BossAlive(map, fire.BossKey);
        if (fire.BossWasAlive && !alive)
        {
            fire.CycleStart = now;
            Say(map, "A wall of fire begins to falter.", world);
        }
        fire.BossWasAlive = alive;

        double at = Seconds(now - fire.CycleStart, world) % (FireClearSeconds + FireSmokeSeconds + FireBurnSeconds);
        var mode = alive ? FireMode.Blocking
            : at < FireClearSeconds ? FireMode.Clear
            : at < FireClearSeconds + FireSmokeSeconds ? FireMode.Smoke
            : FireMode.Burning;

        if (mode != fire.Mode)
        {
            foreach (var (x, y) in fire.Cells)
            {
                if (mode != FireMode.Smoke) map.TileParticles.Remove(x, y, Smoke, world);
                if (mode is FireMode.Clear or FireMode.Smoke) map.TileParticles.Remove(x, y, Flames, world);
                if (mode == FireMode.Smoke) map.TileParticles.Set(x, y, Smoke, world);
                if (mode is FireMode.Blocking or FireMode.Burning && fire.Mode is not (FireMode.Blocking or FireMode.Burning))
                    map.TileParticles.Set(x, y, Flames, world);
            }
            fire.Mode = mode;
            fire.ModeSince = now;
        }

        foreach (var cell in fire.Cells)
        {
            var tile = map.GetTile(cell.X, cell.Y);
            // A dropped item also lives in the tile slot, so only an empty slot may be walled off.
            if (mode == FireMode.Blocking && tile is null) map.SetTile(cell.X, cell.Y, new BlockedTile());
            else if (mode != FireMode.Blocking && tile is BlockedTile) map.SetTile(cell.X, cell.Y, null!);
            Show(map, s, cell, Vent, map.GetTile(cell.X, cell.Y) is BlockedTile, world);
        }

        if (mode == FireMode.Burning)
            CatchStanding(map, s, fire.Cells, fire.ModeSince, now, "The flames engulf you!", world);
        else if (mode == FireMode.Blocking)
            LetPeopleOut(map, s, fire, world);
    }

    private void LetPeopleOut(Map map, Session s, FireWall fire, GameWorld world)
    {
        foreach (var player in People(map).Where(p => p.IsScriptTargetable && !s.Caught.Contains(p.LoginID)).ToList())
        {
            bool inside = fire.Cells.Contains((player.MapX, player.MapY));
            bool leaving = player.Facing == Direction.Down && fire.Cells.Contains((player.MapX, player.MapY + 1));
            if (!inside && !leaving) continue;
            player.WarpTo(world, map, player.MapX, player.MapY + (inside ? 1 : 2), false);
            world.Send(player, P.ServerMessage("You leap clear of the flames."));
        }
    }

    private static bool BossAlive(Map map, string key)
    {
        var ids = BossIds(map, key);
        return ids.Count > 0 && map.NPCs.Any(n => n.State == NPC.States.Alive && ids.Contains(n.NPCTemplateID % DimensionOffset));
    }

    private static HashSet<int> BossIds(Map map, string key)
    {
        foreach (var part in (map.ScriptParams ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0].Equals(key, StringComparison.OrdinalIgnoreCase))
                return kv[1].Split(',').Select(v => int.TryParse(v, out int id) ? id : 0).Where(id => id > 0).ToHashSet();
        }
        return [];
    }

    private void CatchStanding(Map map, Session s, ICollection<(int X, int Y)> cells, long since, long now, string message, GameWorld world)
    {
        if (Seconds(now - since, world) < StandingGraceSeconds) return;
        foreach (var player in People(map).Where(p => cells.Contains((p.MapX, p.MapY))).ToList())
            Catch(map, s, player, message, world);
    }

    private void Catch(Map map, Session s, Player player, string message, GameWorld world)
    {
        if (!player.IsScriptTargetable || !s.Caught.Add(player.LoginID)) return;

        // Player.MoveTo keeps using its own before/after ranges once OnPlayerMove returns, so warp afterwards.
        ScriptTimerEvent.Create(() =>
        {
            s.Caught.Remove(player.LoginID);
            if (player.Map != map || !player.IsScriptTargetable) return;
            world.Send(player, P.ServerMessage(message + " You wake at the entrance, barely alive."));
            player.WarpTo(world, map, s.Start.X, s.Start.Y);
            SetHealth(player, 1, world);
        }, TimeSpan.Zero, world);
    }

    private static void SetHealth(Player player, long hp, GameWorld world)
    {
        player.CurrentHP = Math.Min(player.CurrentHP, hp);
        player.AddRegenEvent(world);
        string vitals = P.VitalsPercentage(player);
        world.Send(player, vitals);
        world.Send(player, P.StatusInfo(player));
        foreach (var other in player.Map.GetPlayersInRange(player))
            world.SendCharacterPacket(other, player, vitals);
    }

    private Session? Get(Map map, GameWorld world)
    {
        if (sessions.TryGetValue(map.ID, out var existing)) return existing;

        // Dimension clones never run OnLoadTile, so they borrow the base map's captured tiles.
        var data = map.ScriptStore as MapScriptData
            ?? world.MapHandler.Maps.Values.Where(m => m.FileName == map.FileName).Select(m => m.ScriptStore).OfType<MapScriptData>().FirstOrDefault();
        if (data is null) return null;

        var tiles = data.DynamicTiles.Values.ToList();
        (int X, int Y)? Prop(int graphic) => tiles.Where(t => IsProp(t, graphic)).Select(t => ((int, int)?)(t.X, t.Y)).FirstOrDefault();
        HashSet<(int X, int Y)> Cells(Func<int, bool> graphic) =>
            tiles.Where(t => IsTrapTile(t) && graphic(t.LayerInfo[2])).Select(t => (t.X, t.Y)).ToHashSet();

        long now = Clock(world);
        var start = tiles.FirstOrDefault(IsStart);
        if (start is null) return null;
        var spikes = Cells(g => g is SpikesUp or SpikesUpBloody);
        int firstRow = spikes.Count == 0 ? 0 : spikes.Max(c => c.Y);
        var vents = Cells(g => g == Vent);
        int middle = map.Width / 2;

        var s = new Session
        {
            Tiles = data,
            Start = (start.X, start.Y),
            SpikeLever = Prop(SpikeLever),
            FloorLever = Prop(FloorLever),
            Altar = Prop(RuneAltar),
            FirstSpikes = spikes.Where(c => c.Y == firstRow).ToHashSet(),
            LeftSpikes = spikes.Where(c => c.Y != firstRow).ToHashSet(),
            Floor = Cells(g => g is >= BrickFirst and <= BrickSafe),
            FloorEntry = Cells(g => g == BrickSafe).FirstOrDefault(),
            Runes = Cells(g => g == RuneDark).OrderBy(c => c.Y).ThenBy(c => c.X).ToArray(),
            Fires =
            [
                new FireWall { BossKey = "left", CycleStart = now, Cells = vents.Where(c => c.X <= middle).ToArray() },
                new FireWall { BossKey = "right", CycleStart = now, Cells = vents.Where(c => c.X > middle).ToArray() },
            ],
            SpikeCycleStart = now,
            FloorLastUsed = now,
        };
        foreach (var (x, y) in vents)
        {
            map.TileParticles.Remove(x, y, Flames, world);
            map.TileParticles.Remove(x, y, Smoke, world);
        }
        sessions[map.ID] = s;
        return s;
    }

    private static bool IsTrapTile(DynamicTile t) => t.LayerInfo[3] == TrapSheet;

    private static bool IsProp(DynamicTile t, int graphic) => t.LayerInfo[4] == graphic && t.LayerInfo[5] == PropSheet;

    private static bool IsStart(DynamicTile t) => t.LayerInfo[2] == StartMat && t.LayerInfo[3] == DetailSheet;

    private static int Original(Map map, Session s, (int X, int Y) cell) =>
        s.Tiles.GetDynamicTile(cell.X, cell.Y, map.Width)!.LayerInfo[2];

    private static void Show(Map map, Session s, (int X, int Y) cell, int graphic, bool blocked, GameWorld world)
    {
        if (s.Shown.TryGetValue(cell, out var last) && last == (graphic, blocked)) return;
        s.Shown[cell] = (graphic, blocked);
        world.SendToMap(map, Packet(map, s, cell, graphic, blocked));
    }

    private static string Packet(Map map, Session s, (int X, int Y) cell, int graphic, bool blocked)
    {
        var layers = s.Tiles.GetDynamicTile(cell.X, cell.Y, map.Width)!.LayerInfo.ToList();
        layers[2] = graphic;
        layers[3] = graphic == 0 ? 0 : TrapSheet;
        return new DynamicTile(cell.X, cell.Y, blocked ? 2 : 0) { LayerInfo = layers }.GetTUPPacket();
    }

    private static IEnumerable<Player> People(Map map) => map.Players.Where(p => p is not Pet && p.State == Player.States.Ready);

    private static (int X, int Y)? Facing(Player player) => player.Facing switch
    {
        Direction.Up => (player.MapX, player.MapY - 1),
        Direction.Right => (player.MapX + 1, player.MapY),
        Direction.Down => (player.MapX, player.MapY + 1),
        _ => (player.MapX - 1, player.MapY),
    };

    private static void Say(Map map, string message, GameWorld world) => world.SendToMap(map, P.ServerMessage(message));

    private static long Ticks(double seconds, GameWorld world) => (long)(seconds * world.TimerFrequency);

    private static double Seconds(long ticks, GameWorld world) => ticks / (double)world.TimerFrequency;
}

return typeof(DungeonTraps);
