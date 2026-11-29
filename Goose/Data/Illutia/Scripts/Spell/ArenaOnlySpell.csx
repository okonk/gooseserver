using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Scripting;

public class ArenaOnlySpell : BaseSpellEffectScript
{
    public override string? CanCast(SpellEffect thisEffect, Player caster, ICharacter target, GameWorld world)
    {
        return InArena(thisEffect, caster) ? null : "This spell only works in the arena.";
    }

    public override bool Cast(SpellEffect thisEffect, ICharacter caster, ICharacter target, GameWorld world, SpellCast? cast)
    {
        if (!InArena(thisEffect, caster)) return false;
        return thisEffect.CastFormulaSpell(caster, target, world);
    }

    public override IEnumerable<string>? GetItemDescription(SpellEffect thisEffect, GameWorld world)
    {
        if (!string.IsNullOrWhiteSpace(thisEffect.HPFormula) && thisEffect.HPFormula != "0")
            yield return thisEffect.GetFormulaDescription(thisEffect.HPFormula, "HP", "");
        yield return "Only works in the arena";
    }

    private static bool InArena(SpellEffect thisEffect, ICharacter caster)
    {
        int rules = 0;
        foreach (var part in (thisEffect.ScriptParams ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var kv = part.Split('=', 2);
            if (kv.Length == 2 && kv[0] == "rules") int.TryParse(kv[1], out rules);
        }
        return rules != 0 && caster.Buffs.Any(b => b.SpellEffect.ID == rules);
    }
}

return typeof(ArenaOnlySpell);
