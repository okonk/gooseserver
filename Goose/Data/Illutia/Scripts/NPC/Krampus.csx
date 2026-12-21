#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/GoblinMagic.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
#load "../Global/Christmas/KrampusFrost.csx"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class KrampusParams : BossSettings
{
    public int SpawnerTemplate { get; set; }
    public int[][] SpawnerTiles { get; set; } = [];
    public double SpawnerAt { get; set; } = 0.5;
    public int[] BlessingAnimation { get; set; } = [];
    public double EnrageAt { get; set; } = 0.33;
    public double EnrageAttackSpeed { get; set; } = 1.0;
    public double EnragedHitPercent { get; set; } = 0.12;
    public double LashSeconds { get; set; } = 8;
    public double EnragedLashSeconds { get; set; } = 5;
    public int LashTargets { get; set; } = 3;
    public int LashRange { get; set; } = 6;
    public double LashPercent { get; set; } = 0.08;
    public int LashEffect { get; set; }
    public int[] LashAnimation { get; set; } = [];
    public int[][] Pillars { get; set; } = [];
    public double CoverReduction { get; set; } = 0.5;
    public double SwitchTargetSeconds { get; set; } = 6;
    public int[] ThroneTile { get; set; } = [];
    public double ShieldSeconds { get; set; } = 8;
    public double ReflectPercent { get; set; } = 0.1;
    public int[] ShieldAnimation { get; set; } = [];
    public int[] ReflectAnimation { get; set; } = [];
    public double BlizzardChance { get; set; } = 0.05;
    public double BlizzardAbove { get; set; } = 0.5;
    public double BlizzardSeconds { get; set; } = 20;
    public double BlizzardPercent { get; set; } = 0.07;
    public double FreezePhaseSeconds { get; set; } = 120;
    public double FreezeCastSeconds { get; set; } = 15;
    public double FreezeWindupSeconds { get; set; } = 5;
    public int FreezeSquareMin { get; set; } = 3;
    public int FreezeSquareMax { get; set; } = 5;
    public double FreezePercent { get; set; } = 0.1;
    public int FrozenEffect { get; set; }
    public int[] FrozenAnimation { get; set; } = [288460, 0];
    public string SquareStyle { get; set; } = "heal";
}

public sealed class FreezeState
{
    public long PhaseUntil { get; set; }
    public long NextCastAt { get; set; }
    public long ResolveAt { get; set; }
    public List<(int X, int Y)> Squares { get; } = new();
    public HashSet<int> Frozen { get; } = new();
    public int Loop { get; set; }
}

public class Krampus : BaseNPCScript
{
    public const string SpawnerTag = "krampusSpawner";
    public const string MinionTag = "krampusMinion";
    private const string PhaseTag = "krampusPhase";
    private const string LashTag = "krampusNextLash";
    private const string ShieldTag = "krampusShieldUntil";
    private const string PulseTag = "krampusPulse";
    private const string BlizzardTag = "krampusBlizzard";
    private const string BlizzardUntilTag = "krampusBlizzardUntil";
    private const string WeatherBeforeTag = "krampusWeatherBefore";
    private const int SpawnerPhase = 1, ShieldPhase = 2, RagePhase = 3, FreezePhase = 4;
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static KrampusParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<KrampusParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static int Phase(NPC npc) => npc.Properties.TryGetProperty<int>(PhaseTag, out var phase) ? phase : 0;

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.Rescale(npc, p, world, reset: true);
        Reset(npc, world);
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        if (ChristmasBoss.Tick(npc, p, world))
        {
            Reset(npc, world);
            return;
        }
        EndShieldIfDue(npc, p, world);
        if (Phase(npc) == ShieldPhase || ChristmasBoss.PlayersNear(npc, p.Range) == 0) return;
        MaybeBlizzard(npc, p, world);

        long now = world.TimeNow;
        long next = npc.Properties.TryGetProperty<long>(LashTag, out var at) ? at : 0;
        if (next == 0)
        {
            ScheduleLash(npc, p, world);
            return;
        }
        if (now < next) return;
        Lash(npc, p, world);
        ScheduleLash(npc, p, world);
    }

    public static bool SpawnerAlive(NPC boss) =>
        boss.Map.NPCs.Any(n => n.State == NPC.States.Alive && n.Properties.TryGetProperty<int>(SpawnerTag, out var owner) && owner == boss.LoginID);

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        var p = Params(npc);
        if (Phase(npc) == ShieldPhase)
        {
            if (attacker is Player player && !player.IsDead)
            {
                GoblinMagic.ShowSpell(world, player, p.ReflectAnimation);
                player.Attacked(npc, (long)Math.Ceiling(player.MaxHP * p.ReflectPercent), world);
            }
            return 0;
        }
        return SpawnerAlive(npc) ? 0 : ChristmasBoss.Cap(p, damage);
    }

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        EndShieldIfDue(npc, p, world);
        if (Phase(npc) == ShieldPhase)
        {
            npc.AddMoveEvent(world);
            return;
        }
        ChristmasBoss.HoldRandomTarget(npc, p.Range, p.SwitchTargetSeconds, world);
        npc.HandleMoveEvent(world);
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        EndShieldIfDue(npc, p, world);
        if (Phase(npc) == ShieldPhase)
        {
            npc.AddAttackEvent(world);
            return;
        }
        ChristmasBoss.HoldRandomTarget(npc, p.Range, p.SwitchTargetSeconds, world);
        ChristmasBoss.Attack(npc, Phase(npc) == RagePhase ? p.EnragedHitPercent : p.HitPercent, world);
    }

    public override void OnAttackedEvent(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        if (npc.State != NPC.States.Alive || npc.MaxHP <= 0) return;
        var p = Params(npc);
        double fraction = (double)npc.CurrentHP / npc.MaxHP;
        int phase = Phase(npc);

        if (phase < SpawnerPhase && fraction <= p.SpawnerAt)
        {
            npc.Properties[PhaseTag] = SpawnerPhase;
            Say(npc, world, "Krampus casts Ancients Blessing! His wounds close, and a Goblin Spawner bursts from the ice!");
            GoblinMagic.Heal(world, npc, npc.MaxHP - npc.CurrentHP, p.BlessingAnimation);
            SpawnSpawner(npc, p, world);
            ShieldPulse(npc, world);
            return;
        }

        if (phase == SpawnerPhase && !SpawnerAlive(npc) && fraction <= p.EnrageAt)
            StartShield(npc, p, world);
    }

    private static void StartShield(NPC npc, KrampusParams p, GameWorld world)
    {
        npc.Properties[PhaseTag] = ShieldPhase;
        npc.Properties[ShieldTag] = world.TimeNow + (long)(p.ShieldSeconds * world.TimerFrequency);
        if (p.ThroneTile is [var x, var y] && (npc.MapX != x || npc.MapY != y) && RaidTiles.IsFree(npc.Map, x, y))
            npc.MoveTo(world, x, y);
        npc.FaceTo(Direction.Down, world);
        Say(npc, world, "Krampus retreats to his throne behind a wall of stolen gifts! Every blow is turned back on its striker!");
        ShieldPulse(npc, world);
    }

    private static bool Shielded(NPC npc) => Phase(npc) == ShieldPhase || SpawnerAlive(npc);

    private static void ShieldPulse(NPC npc, GameWorld world)
    {
        int loop = npc.Properties.GetProperty(PulseTag, 0) + 1;
        npc.Properties[PulseTag] = loop;
        Pulse(npc, world, loop);
    }

    private static void Pulse(NPC npc, GameWorld world, int loop)
    {
        if (npc.State != NPC.States.Alive || npc.Properties.GetProperty(PulseTag, 0) != loop) return;
        var p = Params(npc);
        EndShieldIfDue(npc, p, world);
        if (!Shielded(npc)) return;
        GoblinMagic.ShowSpell(world, npc, p.ShieldAnimation);
        ScriptTimerEvent.Create(() => Pulse(npc, world, loop), TimeSpan.FromSeconds(1), world);
    }

    private static void EndShieldIfDue(NPC npc, KrampusParams p, GameWorld world)
    {
        if (Phase(npc) != ShieldPhase) return;
        long until = npc.Properties.TryGetProperty<long>(ShieldTag, out var at) ? at : 0;
        if (world.TimeNow < until) return;
        if (p.FreezePhaseSeconds > 0 && p.FrozenEffect > 0)
            StartFreezePhase(npc, p, world);
        else
            StartRage(npc, p, world);
    }

    private static void StartRage(NPC npc, KrampusParams p, GameWorld world)
    {
        npc.Properties[PhaseTag] = RagePhase;
        npc.AttackSpeed = p.EnrageAttackSpeed;
        ScheduleLash(npc, p, world);
        Say(npc, world, "Krampus leaps from his throne in a frozen rage!");
    }

    private static FreezeState Freeze(NPC npc)
    {
        if (npc.ScriptStore is FreezeState state) return state;
        state = new FreezeState();
        npc.ScriptStore = state;
        return state;
    }

    private static void StartFreezePhase(NPC npc, KrampusParams p, GameWorld world)
    {
        npc.Properties[PhaseTag] = FreezePhase;
        var state = Freeze(npc);
        long now = world.TimeNow;
        state.PhaseUntil = now + (long)(p.FreezePhaseSeconds * world.TimerFrequency);
        state.NextCastAt = now;
        state.ResolveAt = 0;
        state.Squares.Clear();
        ScheduleLash(npc, p, world);
        Say(npc, world, "Krampus leaps from his throne and the air turns to ice! Get to the marked ground or freeze!");
        int loop = ++state.Loop;
        FreezeTick(npc, world, loop);
    }

    private static void FreezeTick(NPC npc, GameWorld world, int loop)
    {
        if (npc.ScriptStore is not FreezeState state || state.Loop != loop) return;
        if (npc.State != NPC.States.Alive || Phase(npc) != FreezePhase)
        {
            EndFreeze(npc, world);
            return;
        }
        StepFreeze(npc, world);
        if (Phase(npc) == FreezePhase)
            ScriptTimerEvent.Create(() => FreezeTick(npc, world, loop), TimeSpan.FromSeconds(1), world);
    }

    public static void StepFreeze(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        var state = Freeze(npc);
        long now = world.TimeNow;
        var map = npc.Map;

        foreach (var id in state.Frozen.ToList())
        {
            var player = map.Players.FirstOrDefault(pl => pl.LoginID == id);
            if (player is null || player.IsDead || !KrampusFrost.IsFrozen(player))
            {
                state.Frozen.Remove(id);
                if (player is not null) KrampusFrost.Thaw(player, world);
                continue;
            }
            GoblinMagic.ShowSpell(world, player, p.FrozenAnimation);
            player.Attacked(npc, Math.Max(1, (long)Math.Round(player.MaxHP * p.FreezePercent)), world);
            if (player.IsDead) state.Frozen.Remove(id);
        }

        if (state.ResolveAt > 0)
        {
            if (now < state.ResolveAt) return;
            ResolveSquares(npc, p, state, world);
            state.NextCastAt = now + (long)(Math.Max(0, p.FreezeCastSeconds - p.FreezeWindupSeconds) * world.TimerFrequency);
        }

        if (now >= state.PhaseUntil)
        {
            EndFreeze(npc, world);
            StartRage(npc, p, world);
            return;
        }

        if (now >= state.NextCastAt) CastSquares(npc, p, state, world);
    }

    private static List<Player> FreezeTargets(NPC npc) =>
        npc.Map.Players.Where(pl => !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM).ToList();

    private static IEnumerable<(int X, int Y)> SquareTiles(int x, int y) => [(x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1)];

    private static int SquareDistance(int px, int py, int x, int y) =>
        Math.Max(Math.Max(x - px, px - (x + 1)), Math.Max(Math.Max(y - py, py - (y + 1)), 0));

    private static void CastSquares(NPC npc, KrampusParams p, FreezeState state, GameWorld world)
    {
        var players = FreezeTargets(npc);
        state.Squares.Clear();
        state.ResolveAt = 0;
        if (players.Count == 0) return;

        foreach (var player in players.OrderBy(_ => world.Random.Next()))
            if (!state.Squares.Any(sq => SquareDistance(player.MapX, player.MapY, sq.X, sq.Y) <= p.FreezeSquareMax))
                PlaceSquare(npc, p, state, player, world);
        for (int i = 0; i < players.Count && state.Squares.Count * 4 < players.Count; i++)
            PlaceSquare(npc, p, state, players[world.Random.Next(players.Count)], world);
        if (state.Squares.Count == 0) return;

        state.ResolveAt = world.TimeNow + (long)(p.FreezeWindupSeconds * world.TimerFrequency);
        world.SendToMap(npc.Map, P.Cast(npc));
        Say(npc, world, "Krampus summons a killing frost! Get onto the marked ground!");
        var zone = new SpellEffect { Name = "Safe Ground", ZoneStyle = p.SquareStyle, Duration = (int)Math.Ceiling(p.FreezeWindupSeconds) };
        foreach (var (x, y) in state.Squares)
            npc.Map.GroundZones.Create(zone, npc, SquareTiles(x, y), world);
    }

    private static void PlaceSquare(NPC npc, KrampusParams p, FreezeState state, Player player, GameWorld world)
    {
        var map = npc.Map;
        var taken = state.Squares.SelectMany(sq => SquareTiles(sq.X, sq.Y)).ToHashSet();
        var options = new List<(int X, int Y)>();
        for (int y = player.MapY - p.FreezeSquareMax - 1; y <= player.MapY + p.FreezeSquareMax; y++)
            for (int x = player.MapX - p.FreezeSquareMax - 1; x <= player.MapX + p.FreezeSquareMax; x++)
            {
                int d = SquareDistance(player.MapX, player.MapY, x, y);
                if (d < p.FreezeSquareMin || d > p.FreezeSquareMax) continue;
                if (SquareTiles(x, y).All(t => t.X >= 1 && t.Y >= 1 && t.X <= map.Width && t.Y <= map.Height &&
                        !map.IsTileStaticBlocked(t.X, t.Y) && !taken.Contains(t) && map.GetCharacterAt(t.X, t.Y) is not NPC))
                    options.Add((x, y));
            }
        if (options.Count > 0) state.Squares.Add(options[world.Random.Next(options.Count)]);
    }

    private static void ResolveSquares(NPC npc, KrampusParams p, FreezeState state, GameWorld world)
    {
        var safe = state.Squares.SelectMany(sq => SquareTiles(sq.X, sq.Y)).ToHashSet();
        state.Squares.Clear();
        state.ResolveAt = 0;
        foreach (var player in FreezeTargets(npc))
        {
            if (state.Frozen.Contains(player.LoginID) && KrampusFrost.IsFrozen(player))
            {
                state.Frozen.Remove(player.LoginID);
                KrampusFrost.Thaw(player, world);
                Say(npc, world, player.Name + " shatters into ice!");
                player.Kill(npc, world);
                continue;
            }
            if (safe.Contains((player.MapX, player.MapY))) continue;
            if (!KrampusFrost.Freeze(npc, player, p.FrozenEffect, world)) continue;
            state.Frozen.Add(player.LoginID);
            GoblinMagic.ShowSpell(world, player, p.FrozenAnimation);
            world.Send(player, P.Notice(NoticeType.Info, "You are frozen solid! Get an ally to strike you free before Krampus casts again!"));
        }
    }

    private static void EndFreeze(NPC npc, GameWorld world)
    {
        if (npc.ScriptStore is not FreezeState state) return;
        state.Loop++;
        state.Squares.Clear();
        state.ResolveAt = 0;
        foreach (var id in state.Frozen)
            if (npc.Map.Players.FirstOrDefault(pl => pl.LoginID == id) is { } player)
                KrampusFrost.Thaw(player, world);
        state.Frozen.Clear();
    }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world)
    {
        Cleanup(npc, world);
        Say(npc, world, "Krampus has been defeated! The ice begins to melt.");
        BossDrops.Boost(npc, world);
    }

    private static void Reset(NPC npc, GameWorld world)
    {
        Cleanup(npc, world);
        npc.Properties[PhaseTag] = 0;
        npc.Properties[LashTag] = 0L;
        ChristmasBoss.Lock(npc, null);
        npc.AttackSpeed = npc.NPCTemplate.AttackSpeed;
    }

    private static void Cleanup(NPC boss, GameWorld world)
    {
        EndBlizzard(boss, world);
        EndFreeze(boss, world);
        foreach (var n in boss.Map.NPCs.ToList())
        {
            if (n == boss || n.State != NPC.States.Alive) continue;
            bool mine = (n.Properties.TryGetProperty<int>(SpawnerTag, out var a) && a == boss.LoginID) ||
                        (n.Properties.TryGetProperty<int>(MinionTag, out var b) && b == boss.LoginID);
            if (mine) n.Despawn(world);
        }
    }

    private static void SpawnSpawner(NPC boss, KrampusParams p, GameWorld world)
    {
        if (world.NPCHandler.GetNPCTemplate(p.SpawnerTemplate) is not { } template) return;
        var choices = p.SpawnerTiles.Where(t => t is [_, _]).ToArray();
        var pick = choices.Length > 0 ? choices[world.Random.Next(choices.Length)] : new[] { boss.MapX, boss.MapY };
        int x = pick[0], y = pick[1];
        if (RaidTiles.FreeTileNear(boss.Map, x, y, 4, x, y) is not { } tile) return;
        world.NPCHandler.SpawnNPC(world, boss.Map.ID, tile.X, tile.Y, template, shouldRespawn: false,
            new PropertiesDictionary { [SpawnerTag] = boss.LoginID });
    }

    public static bool BlizzardActive(NPC npc) => npc.Properties.GetProperty(BlizzardUntilTag, 0L) > 0;

    private static void MaybeBlizzard(NPC npc, KrampusParams p, GameWorld world)
    {
        if (BlizzardActive(npc) || p.BlizzardSeconds <= 0 || npc.MaxHP <= 0) return;
        if ((double)npc.CurrentHP / npc.MaxHP <= p.BlizzardAbove) return;
        if (world.Random.NextDouble() >= p.BlizzardChance) return;
        StartBlizzard(npc, p, world);
    }

    public static void StartBlizzard(NPC npc, KrampusParams p, GameWorld world)
    {
        var map = npc.Map;
        npc.Properties[WeatherBeforeTag] = (int)map.Ambience.CurrentWeather;
        npc.Properties[BlizzardUntilTag] = world.TimeNow + (long)(p.BlizzardSeconds * world.TimerFrequency);
        map.Ambience.SetWeather(WeatherType.Blizzard);
        map.Ambience.ScheduleWeatherRoll(map, world);
        map.Ambience.Broadcast(map, world);
        Say(npc, world, "Krampus calls down a howling blizzard! The cold bites at everyone in the hall!");
        int loop = npc.Properties.GetProperty(BlizzardTag, 0) + 1;
        npc.Properties[BlizzardTag] = loop;
        ScriptTimerEvent.Create(() => BlizzardTick(npc, world, loop), TimeSpan.FromSeconds(1), world);
    }

    private static void BlizzardTick(NPC npc, GameWorld world, int loop)
    {
        if (npc.Properties.GetProperty(BlizzardTag, 0) != loop || !BlizzardActive(npc)) return;
        if (npc.State != NPC.States.Alive)
        {
            EndBlizzard(npc, world);
            return;
        }
        var p = Params(npc);
        foreach (var player in npc.Map.Players.Where(pl => !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM).ToList())
            player.Attacked(npc, Math.Max(1, (long)Math.Round(player.MaxHP * p.BlizzardPercent)), world);
        if (world.TimeNow >= npc.Properties.GetProperty(BlizzardUntilTag, 0L))
        {
            EndBlizzard(npc, world);
            return;
        }
        ScriptTimerEvent.Create(() => BlizzardTick(npc, world, loop), TimeSpan.FromSeconds(1), world);
    }

    private static void EndBlizzard(NPC npc, GameWorld world)
    {
        if (!BlizzardActive(npc)) return;
        var map = npc.Map;
        npc.Properties[BlizzardUntilTag] = 0L;
        npc.Properties[BlizzardTag] = npc.Properties.GetProperty(BlizzardTag, 0) + 1;
        map.Ambience.SetWeather((WeatherType)npc.Properties.GetProperty(WeatherBeforeTag, (int)WeatherType.Clear));
        map.Ambience.ScheduleWeatherRoll(map, world);
        map.Ambience.Broadcast(map, world);
        Say(npc, world, "The blizzard dies down.");
    }

    private static void ScheduleLash(NPC npc, KrampusParams p, GameWorld world)
    {
        double seconds = Phase(npc) == RagePhase ? p.EnragedLashSeconds : p.LashSeconds;
        npc.Properties[LashTag] = world.TimeNow + (long)(seconds * world.TimerFrequency);
    }

    public static void Lash(NPC npc, KrampusParams p, GameWorld world)
    {
        var targets = npc.Map.Players
            .Where(pl => !pl.IsDead && pl.State == Player.States.Ready && RaidTiles.Chebyshev(pl, npc) <= p.LashRange)
            .OrderBy(_ => world.Random.Next())
            .Take(p.LashTargets)
            .ToList();
        if (targets.Count == 0) return;

        var effect = p.LashEffect > 0 ? world.SpellHandler.GetSpellEffect(p.LashEffect) : null;
        foreach (var target in targets)
        {
            double percent = p.LashPercent * (InCover(target, p) ? 1 - p.CoverReduction : 1);
            GoblinMagic.ShowSpell(world, target, p.LashAnimation);
            target.Attacked(npc, (long)Math.Ceiling(target.MaxHP * percent), world);
            if (!target.IsDead) effect?.Cast(npc, target, world);
        }
    }

    public static bool InCover(Player player, KrampusParams p) =>
        p.Pillars.Any(t => t is [var x, var y] && RaidTiles.Chebyshev(player.MapX, player.MapY, x, y) <= 1);

    private static void Say(NPC npc, GameWorld world, string text) =>
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, text));
}

return typeof(Krampus);
