using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Scripting;

public class TameWithBait : BaseSpellEffectScript
{
    public override bool Cast(SpellEffect thisEffect, ICharacter caster, ICharacter target, GameWorld world, SpellCast? cast)
    {
        if (caster is not Player player || caster is Pet || target is not NPC npc) return false;

        if (!npc.CanBeKilled || npc.MoveSpeed == 0 || npc.Properties.GetProperty<bool>("untameable", false))
        {
            world.Send(player, P.Notice(NoticeType.Info, npc.Name + " can't be tamed."));
            return false;
        }

        if (player.Pets.Count >= player.MaxPets(world.Settings))
        {
            world.Send(player, P.Notice(NoticeType.Info, "You have reached the maximum amount of pets. Use /pets to release one."));
            return false;
        }

        int bait = BaitIds(thisEffect).FirstOrDefault(id => player.Inventory.HasItem(id, 1));
        if (bait == 0)
        {
            world.Send(player, P.Notice(NoticeType.Info, "You need a Pet Bait to tame."));
            return false;
        }

        player.Inventory.RemoveItem(bait, 1, world);
        return thisEffect.CastTameSpell(caster, target, world);
    }

    public override IEnumerable<string>? GetItemDescription(SpellEffect thisEffect, GameWorld world)
    {
        yield return "Tames the target, using one Pet Bait";
    }

    private static IEnumerable<int> BaitIds(SpellEffect thisEffect) =>
        (thisEffect.ScriptParams ?? "")
            .Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(s => int.TryParse(s, out int id) ? id : 0)
            .Where(id => id > 0);
}

return typeof(TameWithBait);
