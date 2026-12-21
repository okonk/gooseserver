using System.Linq;
using Goose;

// Freezes live on the player (ScriptState + a stun buff) so the global thaw hook can clear them without reaching into Krampus.
public static class KrampusFrost
{
    public const string FrozenKey = "krampusFrozen";

    public static bool IsFrozen(Player player) =>
        player.ScriptState.TryGetValue(FrozenKey, out var effectId) && player.Buffs.Any(b => b.SpellEffect.ID == effectId);

    public static bool Freeze(NPC boss, Player player, int effectId, GameWorld world)
    {
        if (world.SpellHandler.GetSpellEffect(effectId) is not { } effect || !effect.Cast(boss, player, world)) return false;
        player.ScriptState[FrozenKey] = effectId;
        return true;
    }

    public static void Thaw(Player player, GameWorld world)
    {
        if (!player.ScriptState.Remove(FrozenKey, out var effectId)) return;
        foreach (var buff in player.Buffs.Where(b => b.SpellEffect.ID == effectId).ToList())
            player.RemoveBuff(buff, world);
    }
}
