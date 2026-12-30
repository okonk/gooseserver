using System;
using System.Globalization;
using Goose;
using Goose.Scripting;

public class PercentMaxHPDamage : BaseSpellEffectScript
{
    public override bool Cast(SpellEffect thisEffect, ICharacter caster, ICharacter target, GameWorld world, SpellCast? cast)
    {
        if (target is not NPC npc || npc.State == NPC.States.Dead || !thisEffect.CanCastSpell(caster, npc))
            return false;

        long damage = (long)Math.Min(npc.MaxHP * Param(thisEffect, "pct", 0), Param(thisEffect, "max", long.MaxValue));
        if (damage > 0)
            npc.Attacked(caster, damage, world);

        return true;
    }

    public override IEnumerable<string>? GetItemDescription(SpellEffect thisEffect, GameWorld world)
    {
        double max = Param(thisEffect, "max", long.MaxValue);
        yield return max < long.MaxValue
            ? $"Deals {Param(thisEffect, "pct", 0):P0} of each enemy's max HP (up to {max:N0})"
            : $"Deals {Param(thisEffect, "pct", 0):P0} of each enemy's max HP";
    }

    private static double Param(SpellEffect thisEffect, string key, double fallback)
    {
        foreach (var param in (thisEffect.ScriptParams ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = param.Split('=', 2);
            if (kv.Length == 2 && kv[0] == key &&
                double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                return value;
        }
        return fallback;
    }
}

return typeof(PercentMaxHPDamage);
