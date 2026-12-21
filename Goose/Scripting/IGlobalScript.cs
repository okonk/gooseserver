using System.Text;

namespace Goose.Scripting
{
    public interface IGlobalScript
    {
        void OnLoaded(GameWorld world);
        void OnNPCKilled(NPC npc, ICharacter killer, IReadOnlyList<Player> credited, GameWorld world);
        void OnPlayerDied(Player player, ICharacter killer, GameWorld world);

        /// <summary>Runs on every map with a day cycle at each in-game hour, and after /settime on that map.
        /// Hour 20 starts the night and hour 6 ends it.</summary>
        void OnHourChanged(Map map, int hour, GameWorld world);

        /// <summary>Runs when a player swings at another player, before the PvP check, so it fires on non-PvP maps too.</summary>
        void OnPlayerMeleePlayer(Player attacker, Player target, GameWorld world);
    }
}
