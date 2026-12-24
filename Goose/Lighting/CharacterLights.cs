using Goose.Lighting;

namespace Goose
{
    public static class CharacterLights
    {
        private static readonly NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public static void SetLight(this ICharacter character, LightState? light, GameWorld world)
            => Apply(character, new LightSourceKey(LightSourceType.Script, 0), light, world);

        public static void Apply(ICharacter character, LightSourceKey key, LightState? light, GameWorld? world)
        {
            if (character.Lights.Set(key, light) && world is not null)
            {
                Broadcast(character, world);
            }
        }

        public static void Broadcast(ICharacter character, GameWorld world)
        {
            Map? map = world.MapHandler.GetMap(character.MapID);
            if (map is null)
            {
                return;
            }

            string packet = P.Light(character);
            foreach (Player player in map.GetPlayersInRange(character))
            {
                world.SendCharacterPacket(player, character, packet);
            }

            if (character is Player self)
            {
                world.Send(self, packet);
            }
        }

        public static void RefreshEquipment(Player player, GameWorld? world)
        {
            bool changed = player.Lights.RemoveAll(LightSourceType.Equipment);
            ItemSlot?[] slots = player.Inventory.GetEquippedSlots();
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i]?.Item.Template is not { } template ||
                    !template.Properties.TryGetValue("light", out object? value))
                {
                    continue;
                }

                if (!LightState.TryParse(value, LightState.ItemPriority, out LightState light))
                {
                    log.Error("item template {0} ({1}): unreadable light property", template.Name, template.ID);
                }
                else if (!light.IsOff)
                {
                    changed |= player.Lights.Set(new LightSourceKey(LightSourceType.Equipment, i), light);
                }
            }

            if (changed && world is not null)
            {
                Broadcast(player, world);
            }
        }
    }
}
