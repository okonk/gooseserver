#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/GoblinMagic.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
using System;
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
}

public class Krampus : BaseNPCScript
{
    public const string SpawnerTag = "krampusSpawner";
    public const string MinionTag = "krampusMinion";
    private const string PhaseTag = "krampusPhase";
    private const string LashTag = "krampusNextLash";
    private const string ShieldTag = "krampusShieldUntil";
    private const string PulseTag = "krampusPulse";
    private const int SpawnerPhase = 1, ShieldPhase = 2, RagePhase = 3;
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
        npc.Properties[PhaseTag] = RagePhase;
        npc.AttackSpeed = p.EnrageAttackSpeed;
        ScheduleLash(npc, p, world);
        Say(npc, world, "Krampus leaps from his throne in a frozen rage!");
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
