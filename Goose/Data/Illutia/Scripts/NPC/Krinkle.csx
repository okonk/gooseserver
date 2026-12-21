#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class KrinkleParams : BossSettings
{
    public double StragglerRadius { get; set; } = 5;
    public double StragglerMultiplier { get; set; } = 2;
    public double BleedPercentPerStack { get; set; } = 0.01;
    public int BleedMaxStacks { get; set; } = 5;
    public double BleedSeconds { get; set; } = 10;
    public double LungeSeconds { get; set; } = 15;
    public int LungeRadius { get; set; } = 6;
    public double HideChance { get; set; } = 0.35;
    public double HideSeconds { get; set; } = 5;
}

public sealed class KrinkleState
{
    public Dictionary<int, (int Stacks, long ExpiresAt)> Bleeds { get; } = new();
    public long NextLungeAt { get; set; }
    public long HiddenUntil { get; set; }
}

public class Krinkle : BaseNPCScript
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static KrinkleParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<KrinkleParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static KrinkleState State(NPC npc)
    {
        if (npc.ScriptStore is KrinkleState state) return state;
        state = new KrinkleState();
        npc.ScriptStore = state;
        return state;
    }

    private static long Ticks(GameWorld world, double seconds) => (long)(seconds * world.TimerFrequency);

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.Rescale(npc, p, world, reset: true);
        npc.ScriptStore = new KrinkleState { NextLungeAt = world.TimeNow + Ticks(world, p.LungeSeconds) };
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        var state = State(npc);
        long now = world.TimeNow;
        if (npc.Hidden && now >= state.HiddenUntil) Emerge(npc, world);
        if (ChristmasBoss.Tick(npc, p, world))
        {
            state.Bleeds.Clear();
            state.NextLungeAt = now + Ticks(world, p.LungeSeconds);
        }
        TickBleeds(npc, p, state, now, world);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Params(npc), damage);

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        if (npc.Hidden)
        {
            npc.AddMoveEvent(world);
            return;
        }
        npc.HandleMoveEvent(world);
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        var state = State(npc);
        long now = world.TimeNow;
        if (npc.Hidden)
        {
            npc.AddAttackEvent(world);
            return;
        }
        if (npc.AggroTarget is not null && now >= state.NextLungeAt && !npc.Buffs.Any(b => b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun))
        {
            if (world.Random.NextDouble() < p.HideChance && Hide(npc, p, state, now, world))
            {
                npc.AddAttackEvent(world);
                return;
            }
            if (Lunge(npc, p, state, now, world))
            {
                npc.AddAttackEvent(world);
                return;
            }
        }

        var target = npc.AggroTarget as Player;
        double percent = p.HitPercent * (target is not null && IsStraggler(target, p.StragglerRadius) ? p.StragglerMultiplier : 1);
        if (ChristmasBoss.Attack(npc, percent, world) && target is not null && !target.IsDead)
            AddBleed(p, state, target, now, world);
    }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world) =>
        BossDrops.Boost(npc, world);

    private static bool Lunge(NPC npc, KrinkleParams p, KrinkleState state, long now, GameWorld world)
    {
        var candidates = PlayersNear(npc, p.LungeRadius).Where(pl => pl != npc.AggroTarget).ToList();
        if (candidates.Count == 0) return false;
        var target = candidates[world.Random.Next(candidates.Count)];
        if (TileBehind(npc, target) is not { } tile) return false;
        npc.MoveTo(world, tile.X, tile.Y);
        Taunt(npc, target, world);
        Say(npc, world, "Krinkle lunges at " + target.Name + "!");
        state.NextLungeAt = now + Ticks(world, p.LungeSeconds);
        return true;
    }

    private static bool Hide(NPC npc, KrinkleParams p, KrinkleState state, long now, GameWorld world)
    {
        if (p.HideSeconds <= 0 || PlayersNear(npc, p.Range).Count == 0) return false;
        npc.Hide(world);
        Say(npc, world, "Krinkle vanishes into the snow...");
        state.HiddenUntil = now + Ticks(world, p.HideSeconds);
        state.NextLungeAt = state.HiddenUntil + Ticks(world, p.LungeSeconds);
        // A /reloadscripts swap replaces the script object, so Emerge is looked up again when the timer fires.
        ScriptTimerEvent.Create(() =>
        {
            var current = npc.Script?.Object;
            current?.GetType().GetMethod("Emerge")?.Invoke(current, new object?[] { npc, world });
        }, TimeSpan.FromSeconds(p.HideSeconds), world);
        return true;
    }

    public void Emerge(NPC npc, GameWorld world)
    {
        if (!npc.Hidden || npc.State != NPC.States.Alive) return;
        var p = Params(npc);
        var near = PlayersNear(npc, p.Range);
        var others = near.Where(pl => pl != npc.AggroTarget).ToList();
        var pool = others.Count > 0 ? others : near;
        var target = pool.Count > 0 ? pool[world.Random.Next(pool.Count)] : null;
        var (x, y) = target is not null && TileBehind(npc, target) is { } tile ? tile : (npc.MapX, npc.MapY);
        if (target is not null) npc.Facing = DirectionTo((x, y), (target.MapX, target.MapY));
        npc.Reveal(world, x, y);
        if (target is null) return;
        Taunt(npc, target, world);
        Say(npc, world, "Krinkle leaps out of the snow behind " + target.Name + "!");
    }

    private static void Taunt(NPC npc, Player target, GameWorld world) =>
        npc.AddAggro(target, npc.AggroValue.Damage + npc.AggroValue.Taunt + 1, wastaunt: true, world);

    private static void AddBleed(KrinkleParams p, KrinkleState state, Player target, long now, GameWorld world)
    {
        int stacks = state.Bleeds.TryGetValue(target.PlayerID, out var bleed) ? Math.Min(bleed.Stacks + 1, p.BleedMaxStacks) : 1;
        state.Bleeds[target.PlayerID] = (stacks, now + Ticks(world, p.BleedSeconds));
    }

    private static void TickBleeds(NPC npc, KrinkleParams p, KrinkleState state, long now, GameWorld world)
    {
        foreach (var (playerId, bleed) in state.Bleeds.ToList())
        {
            var target = npc.Map.Players.FirstOrDefault(pl => pl.PlayerID == playerId);
            if (bleed.ExpiresAt <= now || target is null || target.IsDead || target.State != Player.States.Ready)
            {
                state.Bleeds.Remove(playerId);
                continue;
            }
            target.Attacked(npc, (long)Math.Ceiling(target.MaxHP * bleed.Stacks * p.BleedPercentPerStack), world);
        }
    }

    private static bool IsStraggler(Player target, double radius) =>
        !target.Map.Players.Any(pl => pl != target && !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM &&
            Math.Max(Math.Abs(pl.MapX - target.MapX), Math.Abs(pl.MapY - target.MapY)) <= radius);

    private static List<Player> PlayersNear(NPC npc, int radius) =>
        npc.Map.Players.Where(pl => !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM &&
            Math.Max(Math.Abs(pl.MapX - npc.MapX), Math.Abs(pl.MapY - npc.MapY)) <= radius).ToList();

    private static (int X, int Y)? TileBehind(NPC npc, Player target)
    {
        var behind = target.Facing switch
        {
            Direction.Up => (0, 1),
            Direction.Down => (0, -1),
            Direction.Right => (-1, 0),
            _ => (1, 0),
        };
        var sides = behind.Item1 == 0 ? new[] { (1, 0), (-1, 0) } : new[] { (0, 1), (0, -1) };
        foreach (var (dx, dy) in new[] { behind, sides[0], sides[1], (-behind.Item1, -behind.Item2) })
        {
            int x = target.MapX + dx, y = target.MapY + dy;
            if (!npc.Map.IsTileBlocked(null, x, y)) return (x, y);
        }
        return null;
    }

    private static Direction DirectionTo((int X, int Y) from, (int X, int Y) to) =>
        to.X > from.X ? Direction.Right : to.X < from.X ? Direction.Left : to.Y > from.Y ? Direction.Down : Direction.Up;

    private static void Say(NPC npc, GameWorld world, string text) =>
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, text));
}

return typeof(Krinkle);
