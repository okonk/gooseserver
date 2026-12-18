using System.IO;
using Goose;
using Goose.Scripting;

public class ChristmasRaidMob : BaseNPCScript
{
    private const string Controller = "ChristmasRaid.csx";

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        if (Invoke(world, "MobMove", npc, world) is not true)
            npc.Despawn(world);
    }

    public override void OnAttackEvent(NPC npc, GameWorld world) => Invoke(world, "MobAttack", npc, world);

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        Invoke(world, "MobDamage", npc, attacker, damage, world) is long result ? result : 0;

    // A /reloadscripts swap replaces the controller with a freshly compiled type, so it is
    // looked up by file name and called reflectively instead of by a typed reference.
    private static object? Invoke(GameWorld world, string method, params object?[] args)
    {
        foreach (var script in world.ScriptHandler.GetGlobalScripts())
            if (Path.GetFileName(script.FilePath) == Controller)
                return script.Object.GetType().GetMethod(method)!.Invoke(script.Object, args);
        return null;
    }
}

return typeof(ChristmasRaidMob);
