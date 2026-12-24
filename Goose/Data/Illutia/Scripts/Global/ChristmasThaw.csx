#load "Christmas/KrampusFrost.csx"
using Goose;
using Goose.Scripting;

public class ChristmasThaw : BaseGlobalScript
{
    public override void OnPlayerMeleePlayer(Player attacker, Player target, GameWorld world)
    {
        if (attacker == target || attacker.IsDead || !KrampusFrost.IsFrozen(target)) return;
        KrampusFrost.Thaw(target, world);
        world.SendToMap(target.Map, P.Notice(NoticeType.Info, attacker.Name + " smashes the ice around " + target.Name + "!"), attacker, target);
    }
}

return typeof(ChristmasThaw);
