using System;
using Goose;
using Goose.Scripting;

public class PermanentBuffNPC : BaseNPCScript
{
    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        foreach (var token in (npc.ScriptParams ?? "").Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(token, out int effectId)) continue;
            var effect = world.SpellHandler.GetSpellEffect(effectId);
            if (effect is null) continue;
            npc.AddBuff(new Buff { Caster = npc, Target = npc, SpellEffect = effect }, world);
        }
    }
}

return typeof(PermanentBuffNPC);
