namespace Goose
{
    public readonly record struct PetResult(bool Ok, string Message);

    public static class PetOperations
    {
        public const int MaxAffordableBuyCap = 100_000;

        public static bool IsMaxLevel(Pet pet)
        {
            return pet.Class.GetLevel(pet.Level)?.Experience == 0;
        }

        private static long VitaCost(long hp, GooseSettings s)
        {
            double buyrate = (hp / s.IncreasePetVitaBuyCost) * 0.2 + 1;
            return Utils.MultiplyAndTruncate(s.PetVitaCost, buyrate);
        }

        private static long DamageCost(long damage, GooseSettings s)
        {
            double buyrate = (damage / s.IncreasePetDamageBuyCost) * 0.2 + 1;
            return Utils.MultiplyAndTruncate(s.PetDamageCost, buyrate);
        }

        public static long NextVitaCost(Pet pet, GooseSettings s)
        {
            return VitaCost(pet.BaseStats.HP, s);
        }

        public static long NextDamageCost(Pet pet, GooseSettings s)
        {
            return DamageCost(pet.WeaponDamage, s);
        }

        public static long MaxAffordableVita(Pet pet, GooseSettings s)
        {
            if (!IsMaxLevel(pet)) return 0;

            long exp = pet.Experience;
            long hp = pet.BaseStats.HP;
            long count = 0;
            while (count < MaxAffordableBuyCap)
            {
                long cost = VitaCost(hp, s);
                if (exp < cost) break;
                exp -= cost;
                hp += s.PetVitaBuyAmount;
                count++;
            }
            return count;
        }

        public static long MaxAffordableDamage(Pet pet, GooseSettings s)
        {
            if (!IsMaxLevel(pet)) return 0;

            long exp = pet.Experience;
            long damage = pet.WeaponDamage;
            long count = 0;
            while (count < MaxAffordableBuyCap)
            {
                long cost = DamageCost(damage, s);
                if (exp < cost) break;
                exp -= cost;
                damage += s.PetDamageBuyAmount;
                count++;
            }
            return count;
        }

        public static PetResult BuyVita(Pet pet, long buys, GameWorld world)
        {
            if (!IsMaxLevel(pet))
            {
                return new PetResult(false, pet.Name + " must be max level to buy stats.");
            }

            long bought = 0;
            long soldexp = 0;

            pet.RemoveStats(pet.BaseStats, world, false);

            for (long i = 1; i <= buys; i++)
            {
                long expcost = NextVitaCost(pet, world.Settings);

                if (pet.Experience >= expcost)
                {
                    pet.Experience -= expcost;
                    pet.ExperienceSold += expcost;
                    pet.BaseStats.HP += world.Settings.PetVitaBuyAmount;
                    bought += world.Settings.PetVitaBuyAmount;
                    soldexp += expcost;
                }
                else
                {
                    break;
                }
            }

            pet.AddStats(pet.BaseStats, world);

            if (bought == 0)
            {
                return new PetResult(false, pet.Name + " doesn't have enough experience.");
            }

            return new PetResult(true, "Bought " + bought + " hp for " + soldexp + " experience.");
        }

        public static PetResult BuyDamage(Pet pet, long buys, GameWorld world)
        {
            if (!IsMaxLevel(pet))
            {
                return new PetResult(false, pet.Name + " must be max level to buy stats.");
            }

            long bought = 0;
            long soldexp = 0;

            for (long i = 1; i <= buys; i++)
            {
                long expcost = NextDamageCost(pet, world.Settings);

                if (pet.Experience >= expcost)
                {
                    pet.Experience -= expcost;
                    pet.ExperienceSold += expcost;
                    pet.WeaponDamage += world.Settings.PetDamageBuyAmount;
                    bought += world.Settings.PetDamageBuyAmount;
                    soldexp += expcost;
                }
                else
                {
                    break;
                }
            }

            if (bought == 0)
            {
                return new PetResult(false, pet.Name + " doesn't have enough experience.");
            }

            return new PetResult(true, "Bought " + bought + " damage for " + soldexp + " experience.");
        }

        public static Pet? Find(Player owner, int petId)
        {
            foreach (var pet in owner.Pets)
            {
                if (pet.PetID == petId) return pet;
            }
            return null;
        }

        public static int ActiveCount(Player owner)
        {
            return owner.Pets.Count(p => p.IsAlive);
        }

        public static PetResult TrySpawn(Player owner, Pet pet, PetSpawnSource source, GameWorld world)
        {
            string? refusal = SpawnRefusal(owner, pet, world);
            if (refusal is not null)
            {
                PetLog.Refused(pet, world);
                return new PetResult(false, refusal);
            }

            pet.Spawn(world);
            PetLog.Spawned(owner, pet, source, world);
            owner.UpdateIdleStatus(world);
            return new PetResult(true, pet.Name + " has been summoned.");
        }

        private static string? SpawnRefusal(Player owner, Pet pet, GameWorld world)
        {
            if (!owner.Map.CanSpawnPets)
            {
                return "Pets are disabled in this map.";
            }

            if (pet.IsAlive)
            {
                return "That pet is already spawned.";
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (pet.NextRespawnTime > now)
            {
                long wait = pet.NextRespawnTime - now;
                return "You must wait " + wait + " seconds to spawn this pet.";
            }

            if (ActiveCount(owner) >= world.Settings.ActivePetLimit)
            {
                return "You can only have " + world.Settings.ActivePetLimit + " pets out at once.";
            }

            return null;
        }

        public static PetResult TryDespawn(Pet pet, PetDespawnReason reason, GameWorld world)
        {
            if (!pet.IsAlive)
            {
                return new PetResult(false, pet.Name + " isn't out.");
            }

            pet.DestroyWithCooldown(world, reason);
            return new PetResult(true, pet.Name + " has been dismissed.");
        }

        public static PetResult Release(Player owner, Pet pet, GameWorld world)
        {
            pet.Destroy(world, PetDespawnReason.Released);
            PetLog.Released(owner, pet, world);
            owner.Pets.Remove(pet);
            pet.Delete = true;
            pet.SaveToDatabase(world);

            foreach (var w in owner.Windows.Where(w => w.Type == Window.WindowTypes.PetInfo && w.Data == pet).ToList())
            {
                w.Close(owner, world);
            }

            return new PetResult(true, pet.Name + " has been released.");
        }

        public static void ShowInfo(Player owner, Pet pet, GameWorld world)
        {
            foreach (var window in owner.Windows)
            {
                if (window.Type == Window.WindowTypes.PetInfo && window.Data == pet)
                {
                    window.Refresh(owner, world);
                    return;
                }
            }

            Window w = new Window();
            w.Title = "Pet Info For ID " + pet.PetID;
            w.Type = Window.WindowTypes.PetInfo;
            w.Buttons = "0,0,0,0,0";
            w.Data = pet;

            owner.Windows.Add(w);
            w.Create(owner, world);
        }

        public static PetResult Rename(Player owner, Pet pet, string name, GameWorld world)
        {
            if (!NameRules.IsValidPetName(name))
            {
                return new PetResult(false, "Pet names must be 3-16 letters, with single spaces between words.");
            }

            string old = pet.Name;
            pet.Name = name;
            pet.SaveToDatabase(world);

            if (pet.IsAlive)
            {
                string erase = P.EraseCharacter(pet.LoginID);
                string make = P.MakePetCharacter(pet);
                foreach (var p in pet.Map.GetPlayersInRange(pet))
                {
                    world.Send(p, erase);
                    world.Send(p, make);
                }
            }

            foreach (var w in owner.Windows.Where(w => w.Type == Window.WindowTypes.PetInfo && w.Data == pet).ToList())
            {
                w.Refresh(owner, world);
            }

            world.LogHandler.Log(Log.Types.PetRename, owner, $"pet {pet.PetID}: {old} -> {name}");
            return new PetResult(true, $"{old} is now known as {name}.");
        }

        public static PetResult SetMode(Pet pet, Pet.Modes mode)
        {
            if (mode == Pet.Modes.Attack)
            {
                throw new ArgumentOutOfRangeException(nameof(mode), "Attack mode is set by the attack spell, not SetMode.");
            }

            if (!pet.IsAlive)
            {
                return new PetResult(false, pet.Name + " isn't out.");
            }

            pet.Target = null;
            pet.Mode = mode;
            return new PetResult(true, pet.Name + " is now in " + mode + " mode.");
        }
    }
}
