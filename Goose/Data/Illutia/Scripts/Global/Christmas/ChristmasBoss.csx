using System;
using System.Linq;
using Goose;

public class BossSettings
{
    public long CapPerHit { get; set; } = 200000;
    public int HitsPerPlayer { get; set; } = 60;
    public int Range { get; set; } = 12;
    public double HitPercent { get; set; } = 0.08;
    public double ResetSeconds { get; set; } = 30;
}

public static class ChristmasBoss
{
    private const string PeakTag = "bossPeakPlayers";
    private const string SeenTag = "bossLastSeen";
    public static readonly TimeSpan TickPeriod = TimeSpan.FromSeconds(2);

    public static int PlayersNear(NPC npc, int range) =>
        npc.Map.Players.Count(p => !p.IsDead && p.State == Player.States.Ready &&
            Math.Max(Math.Abs(p.MapX - npc.MapX), Math.Abs(p.MapY - npc.MapY)) <= range);

    public static int Peak(NPC npc) => npc.Properties.TryGetProperty<int>(PeakTag, out var peak) ? peak : 1;

    public static void Rescale(NPC npc, BossSettings s, GameWorld world, bool reset)
    {
        int near = Math.Max(1, PlayersNear(npc, s.Range));
        int peak = reset ? near : Math.Max(Peak(npc), near);
        double fraction = reset || npc.MaxHP <= 0 ? 1.0 : (double)npc.CurrentHP / npc.MaxHP;
        npc.Properties[PeakTag] = peak;
        npc.TemporaryMaxHP = s.CapPerHit * s.HitsPerPlayer * peak;
        npc.CurrentHP = Math.Max(1, (long)Math.Round(fraction * npc.MaxHP));
        npc.Properties[SeenTag] = world.TimeNow;
        string packet = P.VitalsPercentage(npc);
        foreach (var p in npc.Map.GetPlayersInRange(npc))
            world.Send(p, packet);
    }

    public static long Cap(BossSettings s, long damage) => s.CapPerHit > 0 ? Math.Min(damage, s.CapPerHit) : damage;

    // Returns true when the boss reset after being left alone.
    public static bool Tick(NPC npc, BossSettings s, GameWorld world)
    {
        int near = PlayersNear(npc, s.Range);
        long now = world.TimeNow;
        if (near > 0)
        {
            npc.Properties[SeenTag] = now;
            if (near > Peak(npc)) Rescale(npc, s, world, reset: false);
            return false;
        }

        long seen = npc.Properties.TryGetProperty<long>(SeenTag, out var at) ? at : now;
        bool hurtOrGrown = npc.CurrentHP < npc.MaxHP || Peak(npc) > 1;
        if (!hurtOrGrown || now - seen < (long)(s.ResetSeconds * world.TimerFrequency)) return false;
        Rescale(npc, s, world, reset: true);
        return true;
    }

    private const string LockTag = "bossLockedTarget";
    private const string SwitchTag = "bossSwitchAt";

    public static bool Valid(NPC npc, Player? p, int range) =>
        p is not null && p.Map == npc.Map && !p.IsDead && p.State == Player.States.Ready &&
        Math.Max(Math.Abs(p.MapX - npc.MapX), Math.Abs(p.MapY - npc.MapY)) <= range;

    public static Player? Locked(NPC npc) =>
        npc.Properties.TryGetProperty<int>(LockTag, out var id) ? npc.Map.Players.FirstOrDefault(p => p.LoginID == id) : null;

    // Taunts and damage re-pick NPC.AggroTarget inside the engine; writing it back before every
    // move and swing keeps the scripted choice.
    public static void Lock(NPC npc, Player? target)
    {
        if (target is null)
        {
            npc.Properties.Remove(LockTag);
            return;
        }
        npc.Properties[LockTag] = target.LoginID;
        npc.AggroTarget = target;
    }

    public static Player? ByClass(NPC npc, int[] classes, int range) =>
        npc.Map.Players
            .Where(p => Valid(npc, p, range))
            .OrderBy(p => Array.IndexOf(classes, p.ClassID) is var rank and >= 0 ? rank : classes.Length)
            .ThenBy(p => Math.Max(Math.Abs(p.MapX - npc.MapX), Math.Abs(p.MapY - npc.MapY)))
            .FirstOrDefault();

    public static void HoldClassTarget(NPC npc, int[] classes, int range)
    {
        var current = Locked(npc);
        Lock(npc, Valid(npc, current, range) ? current : ByClass(npc, classes, range));
    }

    // Only once something has pulled the NPC, so players can clear the room around it first.
    public static void HoldRandomTarget(NPC npc, int range, double switchSeconds, GameWorld world)
    {
        var current = Locked(npc);
        if (current is null && npc.AggroTarget is null && npc.AggroTargetToValue.Count == 0) return;

        long now = world.TimeNow;
        long switchAt = npc.Properties.TryGetProperty<long>(SwitchTag, out var at) ? at : 0;
        if (Valid(npc, current, range) && now < switchAt)
        {
            Lock(npc, current);
            return;
        }

        var choices = npc.Map.Players.Where(p => Valid(npc, p, range)).ToList();
        if (choices.Count == 0)
        {
            Lock(npc, null);
            return;
        }
        Lock(npc, choices[world.Random.Next(choices.Count)]);
        npc.Properties[SwitchTag] = now + (long)(switchSeconds * world.TimerFrequency);
    }

    // Bypasses AC and damage reduction on purpose: boss hits are a fixed share of max HP.
    public static bool Attack(NPC npc, double percent, GameWorld world)
    {
        if (npc.AggroTarget is Player target && target.Map == npc.Map && !target.IsDead &&
            target.State == Player.States.Ready &&
            Math.Max(Math.Abs(target.MapX - npc.MapX), Math.Abs(target.MapY - npc.MapY)) <= Math.Max(1, npc.AttackRange))
        {
            string packet = P.Attack(npc);
            foreach (var p in npc.Map.GetPlayersInRange(npc))
                world.Send(p, packet);
            target.Attacked(npc, (long)Math.Ceiling(target.MaxHP * percent), world);
            npc.AddAttackEvent(world);
            return true;
        }
        npc.HandleAttackEvent(world);
        return false;
    }

    // A /reloadscripts swap replaces the script object, so the timer looks it up again each
    // tick and calls BossTick reflectively instead of holding a typed reference.
    public static void StartTimer(NPC npc, GameWorld world) => StartTimer(npc, world, TickPeriod, "BossTick");

    public static void StartTimer(NPC npc, GameWorld world, TimeSpan period, string method)
    {
        ScriptTimerEvent timer = null!;
        timer = ScriptTimerEvent.Create(() =>
        {
            if (npc.State != NPC.States.Alive) return;
            try
            {
                var current = npc.Script?.Object;
                current?.GetType().GetMethod(method)?.Invoke(current, new object?[] { npc, world });
            }
            finally
            {
                timer.Reschedule(period, world);
            }
        }, period, world);
    }
}
