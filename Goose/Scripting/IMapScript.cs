using System.Text;

namespace Goose.Scripting
{
    public interface IMapScript
    {
        void OnLoad(Map map, GameWorld world);
        void OnLoadTile(Map map, int x, int y, int layerNumber, int graphic, short sheet, int flags, GameWorld world);
        void OnFinishedLoad(Map map, GameWorld world);
        void OnPlayerEntered(Map map, Player player, GameWorld world);

        /// <summary>Return a refusal message to block entry, or null to allow.
        /// Consulted by Map.PlayerCanJoin, which gates warps and teleport spells alike.</summary>
        string? CanPlayerJoin(Map map, Player player, GameWorld world);
        /// <summary>Return a refusal message to block the drop, or null to allow.</summary>
        string? CanPlayerDropItem(Map map, Player player, Item item, long stack, GameWorld world);
        void OnPlayerDroppedItem(Map map, Player player, ItemTile tile, GameWorld world);
        /// <summary>Return a refusal message to block the pickup, or null to allow.</summary>
        string? CanPlayerPickupItem(Map map, Player player, ItemTile tile, GameWorld world);
        /// <summary>Return a refusal message to block the cast, or null to allow. Runs before any cost or cooldown.</summary>
        string? CanPlayerCastSpell(Map map, Player player, Spell spell, GameWorld world);
        void OnPlayerLeft(Map map, Player player, GameWorld world);
        void OnPlayerMove(Map map, Player player, GameWorld world);
        void OnPlayerTurn(Map map, Player player, GameWorld world);
        void OnPlayerChatEvent(Map map, Player player, string message, GameWorld world);
        void OnNPCKilledEvent(Map map, NPC npc, ICharacter killer, GameWorld world);

        /// <summary>Called on the map the player died on, before the respawn warp. Return a location
        /// to respawn there instead of the bind point, or null for the bind point.</summary>
        RespawnLocation? OnPlayerDied(Map map, Player player, ICharacter killer, GameWorld world);
        bool AllowsRevive(Map map, Player player, ICharacter killer, GameWorld world);
        void OnNPCSpawnEvent(Map map, NPC npc, GameWorld world);
        void OnPetMove(Map map, Pet pet, GameWorld world);
        void OnHourChanged(Map map, int hour, GameWorld world);
    }
}
