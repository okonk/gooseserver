#load "../Global/Christmas/GoblinMagic.csx"
using System;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class ChristmasMobParams
{
    public int[] Spell { get; set; } = [];
    public int OnHitEffect { get; set; }
    public int SplashRadius { get; set; }
    public long CapPerHit { get; set; }
    public int Hits { get; set; }
    public double HealPercent { get; set; }
    public double HealSeconds { get; set; } = 8;
    public int HealRange { get; set; } = 5;
    public int[] HealTemplates { get; set; } = [];
    public int[] HealAnimation { get; set; } = [];
    public double ZonePercent { get; set; }
    public double ZoneSeconds { get; set; } = 8;
    public int ZoneSize { get; set; } = 2;
    public double ZoneCooldownSeconds { get; set; } = 20;
    public string ZoneStyle { get; set; } = "heal";
}

public class ChristmasMob : BaseNPCScript
{
    private static readonly ConditionalWeakTable<NPC, StrongBox<long>> nextHeal = new();
    private static readonly ConditionalWeakTable<NPC, StrongBox<long>> nextZone = new();
    private static bool splashing;
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static ChristmasMobParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<ChristmasMobParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        if (p.CapPerHit <= 0 || p.Hits <= 0) return;
        npc.TemporaryMaxHP = p.CapPerHit * p.Hits;
        npc.CurrentHP = npc.MaxHP;
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        var p = Params(npc);
        return p.CapPerHit > 0 ? Math.Min(damage, p.CapPerHit) : damage;
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        if (p.HealPercent > 0) TryHeal(npc, p, world);
        if (p.ZonePercent > 0) TryHealingZone(npc, p, world);
        npc.HandleAttackEvent(world);
    }

    // Runs once per swing inside NPC.Attack, before mitigation, so the spell shows on every
    // attack while damage still comes from the normal weapon formula.
    public override double MeleeBaseDamage(NPC npc, ICharacter target, double baseDamage, GameWorld world)
    {
        var p = Params(npc);
        GoblinMagic.ShowSpell(world, target, p.Spell);
        if (p.OnHitEffect > 0 && world.SpellHandler.GetSpellEffect(p.OnHitEffect) is { } effect)
            effect.Cast(npc, target, world);

        // Splash swings re-enter this hook; the flag keeps them from splashing again.
        if (!splashing && p.SplashRadius > 0 && target is Player main)
        {
            splashing = true;
            try
            {
                foreach (var other in GoblinMagic.PlayersAround(npc.Map, main, p.SplashRadius).Skip(1))
                    npc.Attack(other, world);
            }
            finally
            {
                splashing = false;
            }
        }
        return baseDamage;
    }

    private static bool Heals(ChristmasMobParams p, NPC n) => p.HealTemplates.Length == 0 || p.HealTemplates.Contains(n.NPCTemplateID);

    private static void TryHealingZone(NPC healer, ChristmasMobParams p, GameWorld world)
    {
        var due = nextZone.GetValue(healer, _ => new StrongBox<long>(0));
        if (world.TimeNow < due.Value) return;

        var target = healer.Map.NPCs
            .Where(n => n.State == NPC.States.Alive && n.CurrentHP < n.MaxHP && Heals(p, n) &&
                Math.Max(Math.Abs(n.MapX - healer.MapX), Math.Abs(n.MapY - healer.MapY)) <= p.HealRange)
            .OrderBy(n => (double)n.CurrentHP / n.MaxHP)
            .FirstOrDefault();
        if (target is null) return;

        due.Value = world.TimeNow + (long)(p.ZoneCooldownSeconds * world.TimerFrequency);
        GoblinMagic.HealingZone(world, healer, target.MapX, target.MapY, p.ZoneSize, p.ZoneSeconds, p.ZoneStyle,
            n => Heals(p, n), n => (long)Math.Ceiling(n.MaxHP * p.ZonePercent));
    }

    private static void TryHeal(NPC healer, ChristmasMobParams p, GameWorld world)
    {
        var due = nextHeal.GetValue(healer, _ => new StrongBox<long>(0));
        if (world.TimeNow < due.Value) return;

        var target = healer.Map.NPCs
            .Where(n => n.State == NPC.States.Alive && n.CurrentHP < n.MaxHP &&
                (p.HealTemplates.Length == 0 || p.HealTemplates.Contains(n.NPCTemplateID)) &&
                Math.Max(Math.Abs(n.MapX - healer.MapX), Math.Abs(n.MapY - healer.MapY)) <= p.HealRange)
            .OrderBy(n => (double)n.CurrentHP / n.MaxHP)
            .FirstOrDefault();
        if (target is null) return;

        due.Value = world.TimeNow + (long)(p.HealSeconds * world.TimerFrequency);
        GoblinMagic.Heal(world, target, (long)Math.Ceiling(target.MaxHP * p.HealPercent), p.HealAnimation);
    }
}

return typeof(ChristmasMob);
