using Goose;

public static class TownShelter
{
    public const string ShelterXTag = "shelterX";
    public const string ShelterYTag = "shelterY";
    public const string EntryTag = "townEntry";

    public static bool Sheltering(NPC npc, out int x, out int y)
    {
        x = y = 0;
        return npc.Properties.TryGetProperty(ShelterXTag, out x) & npc.Properties.TryGetProperty(ShelterYTag, out y);
    }

    public static void SendToShelter(NPC npc, int x, int y)
    {
        npc.Properties[ShelterXTag] = x;
        npc.Properties[ShelterYTag] = y;
        npc.Properties.Remove(EntryTag);
    }

    public static void SendHome(NPC npc)
    {
        npc.Properties.Remove(ShelterXTag);
        npc.Properties.Remove(ShelterYTag);
        npc.Properties.Remove(EntryTag);
    }

    public static void Hop(NPC npc, int x, int y, int[] animation, GameWorld world)
    {
        if (npc.MapX == x && npc.MapY == y) return;
        if (animation is [var anim, var file]) world.SendToMap(npc.Map, P.SpellTile(npc.MapX, npc.MapY, anim, file));
        npc.MoveTo(world, x, y);
        if (animation is [var anim2, var file2]) world.SendToMap(npc.Map, P.SpellTile(x, y, anim2, file2));
    }
}
