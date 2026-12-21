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

public sealed class WarchiefParams : BossSettings
{
    public int[] Guards { get; set; } = [];
    public int[] Reinforcements { get; set; } = [];
    public double ReinforceAt { get; set; } = 0.5;
    public double EnrageAt { get; set; } = 0.25;
    public double EnrageAttackSpeed { get; set; } = 1.0;
    public double EnragedHitPercent { get; set; } = 0.12;
    public double QuakeSeconds { get; set; } = 20;
    public int QuakeSize { get; set; } = 3;
    public double QuakeDuration { get; set; } = 8;
    public double QuakePercent { get; set; } = 0.1;
    public int QuakeRootEffect { get; set; }
    public string QuakeStyle { get; set; } = "earthquake";
    public int[] JumpAnimation { get; set; } = [];
    public double BloodlustAt { get; set; } = 0.15;
    public double BloodlustHitPercent { get; set; } = 0.3;
    public double BloodlustHealPercent { get; set; } = 0.05;
    public int[] BloodlustHealAnimation { get; set; } = [];
    public int[] BloodlustAnimation { get; set; } = [];
}

public class GoblinWarchief : BaseNPCScript
{
    private const string GuardTag = "warchiefGuard";
    private const string PhaseTag = "warchiefPhase";
    private const string QuakeAtTag = "warchiefNextQuake";
    private const string QuakeLoopTag = "warchiefQuakeLoop";
    private const int BloodlustPhase = 3;
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static WarchiefParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<WarchiefParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.Rescale(npc, p, world, reset: true);
        Reset(npc, p, world);
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        if (ChristmasBoss.Tick(npc, p, world))
        {
            Reset(npc, p, world);
            return;
        }
        if (npc.Properties.GetProperty(PhaseTag, 0) >= BloodlustPhase)
        {
            GoblinMagic.ShowSpell(world, npc, p.BloodlustAnimation);
            return;
        }
        if (ChristmasBoss.PlayersNear(npc, p.Range) == 0 || p.QuakeSeconds <= 0) return;
        long now = world.TimeNow;
        long next = npc.Properties.GetProperty(QuakeAtTag, 0L);
        if (next == 0)
        {
            npc.Properties[QuakeAtTag] = now + (long)(p.QuakeSeconds * world.TimerFrequency);
            return;
        }
        if (now < next) return;
        npc.Properties[QuakeAtTag] = now + (long)(p.QuakeSeconds * world.TimerFrequency);
        JumpAndQuake(npc, p, world);
    }

    public static bool JumpAndQuake(NPC npc, WarchiefParams p, GameWorld world)
    {
        var map = npc.Map;
        var players = map.Players.Where(pl => !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM &&
            RaidTiles.Chebyshev(pl, npc) <= p.Range).ToList();
        if (players.Count == 0) return false;
        var target = players[world.Random.Next(players.Count)];
        if (RaidTiles.FreeTileNear(map, target.MapX, target.MapY, 2, npc.MapX, npc.MapY) is not { } landing) return false;

        GoblinMagic.ShowSpell(world, npc, p.JumpAnimation);
        npc.MoveTo(world, landing.X, landing.Y);
        GoblinMagic.ShowSpell(world, npc, p.JumpAnimation);
        npc.AggroTarget = target;
        Say(npc, world, "The Warchief leaps onto " + target.Name + " and the ground splits apart!");

        var quake = new SpellEffect
        {
            Name = "Warchief Quake",
            ZoneStyle = p.QuakeStyle,
            TargetType = SpellEffect.TargetTypes.Area,
            TargetSize = p.QuakeSize,
            Effected = SpellEffect.SpellEffected.Player,
            MaximumLevelEffected = int.MaxValue,
            Duration = (int)Math.Ceiling(p.QuakeDuration),
            ZoneBuffEffect = p.QuakeRootEffect > 0 ? world.SpellHandler.GetSpellEffect(p.QuakeRootEffect) : null,
        };
        var zone = map.GroundZones.Create(quake, npc, landing.X, landing.Y, world);
        int loop = npc.Properties.GetProperty(QuakeLoopTag, 0) + 1;
        npc.Properties[QuakeLoopTag] = loop;
        ScriptTimerEvent.Create(() => QuakeTick(npc, zone, p.QuakePercent, world, loop), TimeSpan.FromSeconds(1), world);
        return true;
    }

    private static void QuakeTick(NPC npc, GroundZone zone, double percent, GameWorld world, int loop)
    {
        if (npc.State != NPC.States.Alive || npc.Properties.GetProperty(QuakeLoopTag, 0) != loop) return;
        if (world.TimeNow > zone.ExpiresAt || !zone.Map.GroundZones.All.Contains(zone)) return;
        foreach (var (x, y) in zone.Tiles)
            if (zone.Map.GetCharacterAt(x, y) is Player player && !player.IsDead && player.State == Player.States.Ready && !player.IsGM)
                player.Attacked(npc, Math.Max(1, (long)Math.Round(player.MaxHP * percent)), world);
        ScriptTimerEvent.Create(() => QuakeTick(npc, zone, percent, world, loop), TimeSpan.FromSeconds(1), world);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Params(npc), damage);

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        int phase = npc.Properties.TryGetProperty<int>(PhaseTag, out var current) ? current : 0;
        double percent = phase >= BloodlustPhase ? p.BloodlustHitPercent : phase >= 2 ? p.EnragedHitPercent : p.HitPercent;
        if (ChristmasBoss.Attack(npc, percent, world) is not null && phase >= BloodlustPhase && p.BloodlustHealPercent > 0)
            GoblinMagic.Heal(world, npc, (long)Math.Ceiling(npc.MaxHP * p.BloodlustHealPercent), p.BloodlustHealAnimation);
    }

    private static void Reset(NPC npc, WarchiefParams p, GameWorld world)
    {
        DespawnGuards(npc, world);
        npc.Properties[PhaseTag] = 0;
        npc.Properties[QuakeAtTag] = 0L;
        npc.Properties[QuakeLoopTag] = npc.Properties.GetProperty(QuakeLoopTag, 0) + 1;
        npc.AttackSpeed = npc.NPCTemplate.AttackSpeed;
        Summon(npc, p.Guards, world, aggro: false);
    }

    public override void OnAttackedEvent(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        if (npc.State != NPC.States.Alive || npc.MaxHP <= 0) return;
        var p = Params(npc);
        double fraction = (double)npc.CurrentHP / npc.MaxHP;
        int phase = npc.Properties.TryGetProperty<int>(PhaseTag, out var current) ? current : 0;

        if (phase < 1 && fraction <= p.ReinforceAt)
        {
            npc.Properties[PhaseTag] = phase = 1;
            Say(npc, world, "The Warchief bellows for help! More goblins pour out of the tents!");
            Summon(npc, p.Reinforcements, world, aggro: true);
        }
        if (phase < 2 && fraction <= p.EnrageAt)
        {
            npc.Properties[PhaseTag] = 2;
            npc.AttackSpeed = p.EnrageAttackSpeed;
            Say(npc, world, "The Warchief flies into a rage!");
        }
        if (phase < BloodlustPhase && fraction <= p.BloodlustAt)
        {
            npc.Properties[PhaseTag] = BloodlustPhase;
            npc.AttackSpeed = p.EnrageAttackSpeed;
            Say(npc, world, "The Warchief is consumed by bloodlust! Every blow he lands heals him!");
            GoblinMagic.ShowSpell(world, npc, p.BloodlustAnimation);
        }
    }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world)
    {
        Say(npc, world, "The Goblin Warchief has fallen! The camp is in chaos.");
        BossDrops.Boost(npc, world);
    }

    private static void Summon(NPC boss, int[] templates, GameWorld world, bool aggro)
    {
        var map = boss.Map;
        var players = map.Players.Where(pl => !pl.IsDead && RaidTiles.Chebyshev(pl, boss) <= 12).ToList();
        foreach (var id in templates)
        {
            if (world.NPCHandler.GetNPCTemplate(id) is not { } template) continue;
            if (RaidTiles.FreeTileNear(map, boss.MapX, boss.MapY, 6, boss.MapX, boss.MapY + 1) is not { } tile) return;
            var guard = world.NPCHandler.SpawnNPC(world, map.ID, tile.X, tile.Y, template,
                shouldRespawn: false, new PropertiesDictionary { [GuardTag] = boss.LoginID });
            if (guard is not null && aggro && players.Count > 0)
                guard.AddAggro(players[world.Random.Next(players.Count)], 1, wastaunt: true, world);
        }
    }

    private static void DespawnGuards(NPC boss, GameWorld world)
    {
        foreach (var guard in boss.Map.NPCs.ToList())
            if (guard != boss && guard.State == NPC.States.Alive && guard.Properties.TryGetProperty<int>(GuardTag, out _))
                guard.Despawn(world);
    }

    private static void Say(NPC npc, GameWorld world, string text) =>
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, text));
}

return typeof(GoblinWarchief);
