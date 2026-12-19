#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/GoblinMagic.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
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
}

public class Krampus : BaseNPCScript
{
    public const string SpawnerTag = "krampusSpawner";
    public const string MinionTag = "krampusMinion";
    private const string PhaseTag = "krampusPhase";
    private const string LashTag = "krampusNextLash";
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
        if (ChristmasBoss.PlayersNear(npc, p.Range) == 0) return;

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

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        SpawnerAlive(npc) ? 0 : ChristmasBoss.Cap(Params(npc), damage);

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.HoldRandomTarget(npc, p.Range, p.SwitchTargetSeconds, world);
        npc.HandleMoveEvent(world);
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.HoldRandomTarget(npc, p.Range, p.SwitchTargetSeconds, world);
        ChristmasBoss.Attack(npc, Phase(npc) >= 2 ? p.EnragedHitPercent : p.HitPercent, world);
    }

    public override void OnAttackedEvent(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        if (npc.State != NPC.States.Alive || npc.MaxHP <= 0) return;
        var p = Params(npc);
        double fraction = (double)npc.CurrentHP / npc.MaxHP;
        int phase = Phase(npc);

        if (phase < 1 && fraction <= p.SpawnerAt)
        {
            npc.Properties[PhaseTag] = 1;
            Say(npc, world, "Krampus casts Ancients Blessing! His wounds close, and a Goblin Spawner bursts from the ice!");
            GoblinMagic.Heal(world, npc, npc.MaxHP - npc.CurrentHP, p.BlessingAnimation);
            SpawnSpawner(npc, p, world);
            return;
        }

        if (phase == 1 && !SpawnerAlive(npc) && fraction <= p.EnrageAt)
        {
            npc.Properties[PhaseTag] = 2;
            npc.AttackSpeed = p.EnrageAttackSpeed;
            Say(npc, world, "Krampus roars with frozen rage!");
        }
    }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world)
    {
        Cleanup(npc, world);
        Say(npc, world, "Krampus has been defeated! The ice begins to melt.");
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
        double seconds = Phase(npc) >= 2 ? p.EnragedLashSeconds : p.LashSeconds;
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
