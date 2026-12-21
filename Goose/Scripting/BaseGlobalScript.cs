using System.Text;

namespace Goose.Scripting
{
    public class BaseGlobalScript : IGlobalScript
    {
        public BaseGlobalScript() { }

        public virtual void OnLoaded(GameWorld world)
        {

        }

        public virtual void OnNPCKilled(NPC npc, ICharacter killer, IReadOnlyList<Player> credited, GameWorld world)
        {

        }

        public virtual void OnPlayerDied(Player player, ICharacter killer, GameWorld world)
        {

        }

        public virtual void OnHourChanged(Map map, int hour, GameWorld world)
        {

        }

        public virtual void OnPlayerMeleePlayer(Player attacker, Player target, GameWorld world)
        {

        }
    }
}
