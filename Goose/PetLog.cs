using System.Globalization;

namespace Goose
{
    public enum PetSpawnSource
    {
        Command,
        Menu,
    }

    public enum PetDespawnReason
    {
        Menu,
        Spell,
        Killed,
        Idle,
        MapChange,
        OwnerDied,
        Logout,
        Released,
    }

    internal static class PetLog
    {
        public static void Spawned(Player owner, Pet pet, PetSpawnSource source, GameWorld world)
        {
            long now = world.TimeNow;
            string text = $"{Describe(pet)}: via={source} idle={Seconds(now - owner.LastActive, world)}";

            if (pet.NextRespawnTime > 0)
            {
                double ready = (DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - pet.NextRespawnTime * 1000) / 1000.0;
                text += " ready=" + Format(ready);
            }

            if (pet.RefusedSpawns > 0)
                text += $" refused={pet.RefusedSpawns} over={Seconds(now - pet.FirstRefusedSpawn, world)}";

            pet.RefusedSpawns = 0;
            Write(Log.Types.PetSpawn, pet, text, world);
        }

        public static void Refused(Pet pet, GameWorld world)
        {
            if (pet.RefusedSpawns++ == 0) pet.FirstRefusedSpawn = world.TimeNow;
        }

        public static void Despawned(Pet pet, PetDespawnReason reason, ICharacter? killer, GameWorld world)
        {
            string text = $"{Describe(pet)}: reason={reason} alive={Seconds(world.TimeNow - pet.SpawnedAt, world)}";
            if (killer is not null) text += " by=" + killer.Name;
            Write(Log.Types.PetDespawn, pet, text, world);
        }

        public static void Released(Player owner, Pet pet, GameWorld world) =>
            world.LogHandler.Log(Log.Types.PetRelease, owner, $"{Describe(pet)}: level={pet.Level} exp={pet.Experience}");

        public static void Tamed(Player owner, Pet pet, GameWorld world) =>
            world.LogHandler.Log(Log.Types.PetTame, owner, Describe(pet));

        private static void Write(Log.Types type, Pet pet, string text, GameWorld world) =>
            world.LogHandler.Log(type, pet.Owner.PlayerID, text, 0, pet.Map.ID, pet.MapX, pet.MapY);

        private static string Describe(Pet pet) => $"pet {pet.PetID} ({pet.Name})";

        private static string Seconds(long ticks, GameWorld world) => Format((double)ticks / world.TimerFrequency);

        private static string Format(double seconds) => seconds.ToString("0.000", CultureInfo.InvariantCulture) + "s";
    }
}
