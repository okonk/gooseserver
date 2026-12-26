using System.Text;
using System.Data;
using System.Data.Common;

using Goose.Events;
using System.Data.SQLite;

namespace Goose
{
    /// <summary>
    /// Pets yay. Internally a player object since it's easier than adding another character type
    /// </summary>
    public class Pet : Player
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();
        private const int CooldownSeconds = 120;

        /// <summary>
        /// Maps Login IDs to pet objects
        /// </summary>
        public static Dictionary<int, Pet> LoginIDToPet = [];
        /// <summary>
        /// Returns the first empty login id for a pet
        /// </summary>
        /// <returns></returns>
        public static int GetLoginID(GooseSettings settings)
        {
            int startpoint = settings.MaxPlayers + settings.MaxNPCs + 1;
            for (int i = startpoint; ; i++)
            {
                if (!Pet.LoginIDToPet.ContainsKey(i)) return i;
            }
        }

        static int currentdbid = 1;
        /// <summary>
        /// Gets/sets the next available pet database id
        /// </summary>
        public static int CurrentID
        {
            get => Pet.currentdbid;
            set { Pet.currentdbid = value; }
        }

        public enum Modes
        {
            Neutral = 0, // Laze around owner
            Follow, // Follow owner
            Defend, // Defend owner
            Attack, // Attack something as directed by owner
        }

        /// <summary>
        /// ID of Pet in the database
        /// </summary>
        public int PetID { get; set; }

        /// <summary>
        /// Owner of the pet
        /// </summary>
        public Player Owner { get; set; } = null!;

        /// <summary>
        /// UTC Unix seconds of allowed next respawn
        /// </summary>
        public long NextRespawnTime { get; set; }
        internal long SpawnedAt { get; private set; }
        internal int RefusedSpawns { get; set; }
        internal long FirstRefusedSpawn { get; set; }

        /// <summary>
        /// Total time between respawns in seconds
        /// </summary>
        public int RespawnTime { get; set; }

        /// <summary>
        /// Pet's Weapon Damage
        /// </summary>
        public override long WeaponDamage { get; set; }

        /// <summary>
        /// Items to display on humanoid pets
        /// </summary>
        public string EquippedItems { get; set; } = null!;

        /// <summary>
        /// Gets a boolean indicating whether the pet is spawned or not
        /// </summary>
        public bool IsAlive { get => (this.Map is not null); }

        /// <summary>
        /// The current move event
        /// </summary>
        public PetMoveEvent? MoveEvent { get; set; }

        /// <summary>
        /// Time between movement events
        /// </summary>
        public double MoveSpeed { get; set; }

        /// <summary>
        /// The current attack event
        /// </summary>
        public PetAttackEvent? AttackEvent { get; set; }

        /// <summary>
        /// Time between attack events
        /// </summary>
        public double AttackSpeed { get; set; }

        /// <summary>
        /// Maximum distance in tiles from pet that can be hit
        /// </summary>
        public int AttackRange { get; set; }

        /// <summary>
        /// Current mode of Pet, defined in enum above
        /// </summary>
        public Modes Mode { get; set; }

        /// <summary>
        /// Current target, used in both attack and defend modes
        /// </summary>
        public ICharacter? Target { get; set; }

        /// <summary>
        /// Unused, aggro range
        /// </summary>
        public int AggroRange { get; set; }

        /// <summary>
        /// Does this pet need to be deleted?
        /// </summary>
        public bool Delete { get; set; }

        /// <summary>
        /// Constructs a Pet object with info from another character
        /// </summary>
        /// <param name="character">character to take info from</param>
        public static Pet FromCharacter(NPC character, GooseSettings settings)
        {
            Pet pet = new Pet();

            pet.PetID = Pet.CurrentID;
            Pet.CurrentID++;
            pet.Title = "";
            pet.Surname = "";
            pet.Name = character.Name;
            pet.Level = character.Level;
            pet.Class = character.Class;
            pet.ClassID = character.ClassID;
            pet.BaseStats = character.BaseStats + new AttributeSet();
            pet.BaseStats.HPPercentRegen = 0;
            pet.BaseStats.HPStaticRegen = 0;
            pet.BaseStats.MPPercentRegen = 0;
            pet.BaseStats.MPStaticRegen = 0;
            pet.MaxStats = pet.BaseStats + pet.Class.GetLevel(pet.Level)!.BaseStats;
            pet.MaxStats.Haste += settings.BaseHaste;
            pet.MaxStats.SpellDamage += settings.BaseSpellDamage;
            pet.MaxStats.SpellCrit += settings.BaseSpellCrit;
            pet.MaxStats.MeleeDamage += settings.BaseMeleeDamage;
            pet.MaxStats.MeleeCrit += settings.BaseMeleeCrit;
            pet.MaxStats.DamageReduction += settings.BaseDamageReduction;
            pet.MaxStats.HPPercentRegen += settings.BaseHPPercentRegen;
            pet.MaxStats.HPStaticRegen += settings.BaseHPStaticRegen;
            pet.MaxStats.MPPercentRegen += settings.BaseMPPercentRegen;
            pet.MaxStats.MPStaticRegen += settings.BaseMPStaticRegen;
            pet.MaxStats.SPPercentRegen += settings.BaseSPPercentRegen;
            pet.MaxStats.SPStaticRegen += settings.BaseSPStaticRegen;
            pet.CurrentHP = pet.MaxHP;
            pet.CurrentMP = pet.MaxMP;
            pet.Experience = pet.Class.GetLevel(pet.Level)!.Experience/2;
            pet.ExperienceSold = 0;
            pet.WeaponDamage = character.WeaponDamage;

            pet.RespawnTime = character.RespawnTime;

            pet.HairID = character.HairID;
            pet.HairR = character.HairR;
            pet.HairG = character.HairG;
            pet.HairB = character.HairB;
            pet.HairA = character.HairA;
            pet.Facing = character.Facing;
            pet.FaceID = character.FaceID;
            pet.BodyID = character.BodyID;
            pet.BodyR = character.BodyR;
            pet.BodyG = character.BodyG;
            pet.BodyB = character.BodyB;
            pet.BodyA = character.BodyA;
            pet.CurrentBodyID = pet.BodyID;
            pet.EquippedItems = character.EquippedItems;
            pet.BodyState = character.BodyState;

            pet.MoveSpeed = character.MoveSpeed;
            pet.AttackRange = character.AttackRange;
            pet.AttackSpeed = character.AttackSpeed;
            pet.AggroRange = character.AggroRange;

            pet.AutoCreatedNotSaved = true;
            pet.Delete = false;

            return pet;
        }

        public static Pet? FromReader(DbDataReader reader, GameWorld world)
        {
            Pet pet = new Pet();

            pet.PetID = reader.GetInt32("pet_id");
            if (pet.PetID >= Pet.CurrentID)
            {
                Pet.CurrentID = pet.PetID + 1;
            }
            pet.Title = reader.GetString("pet_title");
            pet.Name = reader.GetString("pet_name");
            pet.Surname = reader.GetString("pet_surname");
            pet.Level = reader.GetInt32("pet_level");
            pet.ClassID = reader.GetInt32("class_id");

            pet.Experience = reader.GetInt64("experience");
            pet.ExperienceSold = reader.GetInt64("experience_sold");
            pet.BodyID = reader.GetInt32("body_id");
            pet.BodyR = reader.GetInt32("body_r");
            pet.BodyG = reader.GetInt32("body_g");
            pet.BodyB = reader.GetInt32("body_b");
            pet.BodyA = reader.GetInt32("body_a");
            pet.CurrentBodyID = pet.BodyID;
            pet.FaceID = reader.GetInt32("face_id");
            pet.HairID = reader.GetInt32("hair_id");
            pet.HairR = reader.GetInt32("hair_r");
            pet.HairG = reader.GetInt32("hair_g");
            pet.HairB = reader.GetInt32("hair_b");
            pet.HairA = reader.GetInt32("hair_a");

            pet.BaseStats = new AttributeSet();
            pet.BaseStats.HP = reader.GetInt64("pet_hp");
            pet.BaseStats.MP = reader.GetInt64("pet_mp");
            pet.BaseStats.SP = reader.GetInt64("pet_sp");
            pet.BaseStats.AC = reader.GetInt32("stat_ac");
            pet.BaseStats.Strength = reader.GetInt32("stat_str");
            pet.BaseStats.Stamina = reader.GetInt32("stat_sta");
            pet.BaseStats.Intelligence = reader.GetInt32("stat_int");
            pet.BaseStats.Dexterity = reader.GetInt32("stat_dex");
            pet.BaseStats.FireResist = reader.GetInt32("res_fire");
            pet.BaseStats.AirResist = reader.GetInt32("res_air");
            pet.BaseStats.EarthResist = reader.GetInt32("res_earth");
            pet.BaseStats.SpiritResist = reader.GetInt32("res_spirit");
            pet.BaseStats.WaterResist = reader.GetInt32("res_water");

            pet.MaxStats = new AttributeSet();
            pet.MaxStats += pet.BaseStats;
            pet.MaxStats.Haste += world.Settings.BaseHaste;
            pet.MaxStats.SpellDamage += world.Settings.BaseSpellDamage;
            pet.MaxStats.SpellCrit += world.Settings.BaseSpellCrit;
            pet.MaxStats.MeleeDamage += world.Settings.BaseMeleeDamage;
            pet.MaxStats.MeleeCrit += world.Settings.BaseMeleeCrit;
            pet.MaxStats.DamageReduction += world.Settings.BaseDamageReduction;
            pet.MaxStats.HPPercentRegen += world.Settings.BaseHPPercentRegen;
            pet.MaxStats.HPStaticRegen += world.Settings.BaseHPStaticRegen;
            pet.MaxStats.MPPercentRegen += world.Settings.BaseMPPercentRegen;
            pet.MaxStats.MPStaticRegen += world.Settings.BaseMPStaticRegen;
            pet.MaxStats.SPPercentRegen += world.Settings.BaseSPPercentRegen;
            pet.MaxStats.SPStaticRegen += world.Settings.BaseSPStaticRegen;

            Class? cls = world.ClassHandler.GetClass(pet.ClassID);
            if (cls is null || cls.GetLevel(pet.Level) is null)
            {
                log.Error("pet {0}: class {1}/level {2} not found; pet skipped",
                    pet.Name, pet.ClassID, pet.Level);
                return null;
            }
            pet.Class = cls;
            pet.MaxStats += cls.GetLevel(pet.Level)!.BaseStats;

            pet.CurrentHP = pet.MaxHP;
            pet.CurrentMP = pet.MaxMP;

            pet.WeaponDamage = reader.GetInt64("weapon_damage");

            pet.RespawnTime = reader.GetInt32("respawn_time");
            pet.NextRespawnTime = reader.GetInt64("next_respawn_time");

            pet.EquippedItems = reader.GetString("equipped_items");
            pet.BodyState = reader.GetInt32("body_state");

            pet.AggroRange = reader.GetInt32("aggro_range");
            pet.MoveSpeed = reader.GetDouble("move_speed");
            pet.AttackRange = reader.GetInt32("attack_range");
            pet.AttackSpeed = reader.GetDouble("attack_speed");

            pet.AutoCreatedNotSaved = false;
            pet.Delete = false;

            return pet;
        }

        public Pet()
        {
            this.Buffs = [];
        }


        public override void SaveToDatabase(GameWorld world)
        {
            // H8: standalone pet save (tame spell) - clear the flag only once committed.
            bool isNew = this.AutoCreatedNotSaved;
            world.Database.EnqueueTransaction(this.BuildSave(), isNew ? () => this.AutoCreatedNotSaved = false : null);
        }

        /**
         * BuildSave, snapshots state and returns the work to persist this pet
         *
         * Returned rather than enqueued so the owning player's save can run every part,
         * pets included, inside one transaction.
         *
         */
        public Action<SQLiteConnection> BuildSave()
        {
            string petName = this.Name;
            string petTitle = this.Title;
            string petSurname = this.Surname;
            long nextRespawnTime = this.NextRespawnTime;

            if (this.AutoCreatedNotSaved)
            {
                string query = "INSERT INTO pets (pet_id, pet_name, pet_title, pet_surname, " +
                    "pet_facing, pet_level, experience, experience_sold, " +
                    "pet_hp, pet_mp, pet_sp, class_id, stat_ac, stat_str, stat_sta, " +
                    "stat_dex, stat_int, res_fire, res_water, res_spirit, res_air, res_earth, body_id, body_r, body_g, body_b, body_a, " +
                    "face_id, hair_id, hair_r, hair_g, hair_b, hair_a, respawn_time, next_respawn_time, aggro_range, attack_speed, attack_range, " +
                    "move_speed, body_state, equipped_items, weapon_damage, hp_percent_regen, hp_static_regen, " +
                    "mp_percent_regen, mp_static_regen, owner_id) VALUES" +
                    "(" +
                    this.PetID + "," +
                    " @petName, @petTitle, @petSurname, " +
                    (int)this.Facing + ", " +
                    this.Level + ", " +
                    this.Experience + ", " +
                    this.ExperienceSold + ", " +
                    this.BaseStats.HP + ", " +
                    this.BaseStats.MP + ", " +
                    this.BaseStats.SP + ", " +
                    this.Class.ClassID + ", " +
                    this.BaseStats.AC + ", " +
                    this.BaseStats.Strength + ", " +
                    this.BaseStats.Stamina + ", " +
                    this.BaseStats.Dexterity + ", " +
                    this.BaseStats.Intelligence + ", " +
                    this.BaseStats.FireResist + ", " +
                    this.BaseStats.WaterResist + ", " +
                    this.BaseStats.SpiritResist + ", " +
                    this.BaseStats.AirResist + ", " +
                    this.BaseStats.EarthResist + ", " +
                    this.BodyID + ", " +
                    this.BodyR + ", " +
                    this.BodyG + ", " +
                    this.BodyB + ", " +
                    this.BodyA + ", " +
                    this.FaceID + ", " +
                    this.HairID + ", " +
                    this.HairR + ", " +
                    this.HairG + ", " +
                    this.HairB + ", " +
                    this.HairA + ", " +
                    this.RespawnTime + ", " +
                    nextRespawnTime + ", " +
                    this.AggroRange + ", " +
                    this.AttackSpeed + ", " +
                    this.AttackRange + ", " +
                    this.MoveSpeed + ", " +
                    this.BodyState + ", " +
                    "'" + this.EquippedItems + "', " +
                    this.WeaponDamage + ", " +
                    this.BaseStats.HPPercentRegen + ", " +
                    this.BaseStats.HPStaticRegen + ", " +
                    this.BaseStats.MPPercentRegen + ", " +
                    this.BaseStats.MPStaticRegen + ", " +
                    this.Owner.PlayerID +
                    ")";
                return conn =>
                {
                    using var command = conn.CreateCommand();
                    command.CommandText = query;
                    command.Parameters.Add(new SQLiteParameter("@petName", DbType.String) { Value = petName });
                    command.Parameters.Add(new SQLiteParameter("@petTitle", DbType.String) { Value = petTitle });
                    command.Parameters.Add(new SQLiteParameter("@petSurname", DbType.String) { Value = petSurname });
                    command.ExecuteNonQuery();
                };
            }
            else if (this.Delete)
            {
                string query = "DELETE FROM pets WHERE pet_id=" + this.PetID;
                return conn =>
                {
                    using var command = conn.CreateCommand();
                    command.CommandText = query;
                    command.ExecuteNonQuery();
                };
            }
            else
            {
                string query = "UPDATE pets SET " +
                    "pet_name=@petName, " +
                    "pet_title=@petTitle, " +
                    "pet_surname=@petSurname, " +
                    "pet_facing=" + (int)this.Facing + ", " +
                    "pet_level=" + this.Level + ", " +
                    "experience=" + this.Experience + ", " +
                    "experience_sold=" + this.ExperienceSold + ", " +
                    "pet_hp=" + this.BaseStats.HP + ", " +
                    "pet_mp=" + this.BaseStats.MP + ", " +
                    "pet_sp=" + this.BaseStats.SP + ", " +
                    "class_id=" + this.ClassID + ", " +
                    "stat_ac=" + this.BaseStats.AC + ", " +
                    "stat_str=" + this.BaseStats.Strength + ", " +
                    "stat_sta=" + this.BaseStats.Stamina + ", " +
                    "stat_dex=" + this.BaseStats.Dexterity + ", " +
                    "stat_int=" + this.BaseStats.Intelligence + ", " +
                    "res_fire=" + this.BaseStats.FireResist + ", " +
                    "res_water=" + this.BaseStats.WaterResist + ", " +
                    "res_spirit=" + this.BaseStats.SpiritResist + ", " +
                    "res_air=" + this.BaseStats.AirResist + ", " +
                    "res_earth=" + this.BaseStats.EarthResist + ", " +
                    "body_id=" + this.BodyID + ", " +
                    "body_r=" + this.BodyR + ", " +
                    "body_g=" + this.BodyG + ", " +
                    "body_b=" + this.BodyB + ", " +
                    "body_a=" + this.BodyA + ", " +
                    "face_id=" + this.FaceID + ", " +
                    "hair_id=" + this.HairID + ", " +
                    "hair_r=" + this.HairR + ", " +
                    "hair_g=" + this.HairG + ", " +
                    "hair_b=" + this.HairB + ", " +
                    "hair_a=" + this.HairA + ", " +
                    "respawn_time=" + this.RespawnTime + ", " +
                    "next_respawn_time=" + nextRespawnTime + ", " +
                    "aggro_range=" + this.AggroRange + ", " +
                    "attack_speed=" + this.AttackSpeed + ", " +
                    "attack_range=" + this.AttackRange + ", " +
                    "move_speed=" + this.MoveSpeed + ", " +
                    "body_state=" + this.BodyState + ", " +
                    "equipped_items='" + this.EquippedItems + "', " +
                    "weapon_damage=" + this.WeaponDamage + ", " +
                    "hp_percent_regen=" + this.BaseStats.HPPercentRegen + ", " +
                    "hp_static_regen=" + this.BaseStats.HPStaticRegen + ", " +
                    "mp_percent_regen=" + this.BaseStats.MPPercentRegen + ", " +
                    "mp_static_regen=" + this.BaseStats.MPStaticRegen + ", " +
                    "owner_id=" + this.Owner.PlayerID + " " +
                    "WHERE pet_id=" + this.PetID;

                return conn =>
                {
                    using var command = conn.CreateCommand();
                    command.CommandText = query;
                    command.Parameters.Add(new SQLiteParameter("@petName", DbType.String) { Value = petName });
                    command.Parameters.Add(new SQLiteParameter("@petTitle", DbType.String) { Value = petTitle });
                    command.Parameters.Add(new SQLiteParameter("@petSurname", DbType.String) { Value = petSurname });
                    command.ExecuteNonQuery();
                };
            }
        }

        /// <summary>
        /// Spawns this Pet
        /// </summary>
        /// <param name="world"></param>
        public void Spawn(GameWorld world)
        {
            // Only a pet that is not on a map may be spawned: re-spawning an alive pet
            // would tear it down and build a duplicate copy instead of repositioning it.
            if (this.IsAlive) return;

            this.LoginID = Pet.GetLoginID(world.Settings);
            Pet.LoginIDToPet[this.LoginID] = this;

            this.Facing = this.Owner.Facing;

            this.CurrentHP = this.MaxHP;
            this.CurrentMP = this.MaxMP;
            this.CurrentSP = this.MaxSP;
            this.CurrentBodyID = this.BodyID;

            this.LastAttack = world.TimeNow;
            this.SpawnedAt = world.TimeNow;

            // Fixes regen event
            this.State = States.Ready;

            this.Map = this.Owner.Map;
            this.MapX = this.Owner.MapX;
            this.MapY = this.Owner.MapY;
            this.Map.PlaceCharacter(this);
            this.Map.SetCharacter(this, this.MapX, this.MapY);
            this.Map.AddPlayer(this, world);

            this.Mode = Modes.Neutral;

            string packet = P.MakePetCharacter(this);
            List<Player> range = this.Map.GetPlayersInRange(this);
            foreach (var player in range)
            {
                world.Send(player, packet);
            }

            List<NPC> npcrange = this.Map.GetNPCsInRange(this);
            foreach (var npc in npcrange)
            {
                npc.AggroIfInRange(this, world);
            }

            this.AddMoveEvent(world);
        }

        /// <summary>
        /// Kills this Pet
        /// </summary>
        /// <param name="world"></param>
        public void Destroy(GameWorld world, PetDespawnReason reason, ICharacter? killer = null)
        {
            if (!this.IsAlive) return;

            PetLog.Despawned(this, reason, killer, world);

            List<Buff> removebuff = [];
            foreach (var b in this.Buffs)
            {
                if (!b.ItemBuff) removebuff.Add(b);
            }

            // Strip before erasing so the 1->0 invis CHP reaches bystanders while
            // the pet still exists on their side of the world.
            foreach (var b in removebuff)
            {
                this.RemoveBuff(b, world, false, updateCharacter: false);
            }

            string erase = P.EraseCharacter(this.LoginID);
            List<Player> oldrange = this.Map.GetPlayersInRange(this);
            foreach (var player in oldrange)
            {
                world.Send(player, erase);
            }
            List<NPC> oldnpcrange = this.Map.GetNPCsInRange(this);
            foreach (var npc in oldnpcrange)
            {
                npc.RemoveAggro(this);
            }

            this.State = States.NotLoggedIn;

            this.Map.RemovePlayer(this, world);

            Pet.LoginIDToPet.Remove(this.LoginID);
            this.Map.SetCharacter(null, this.MapX, this.MapY);
            this.Map = null!;
        }

        public void DestroyWithCooldown(GameWorld world, PetDespawnReason reason, ICharacter? killer = null)
        {
            if (!this.IsAlive) return;

            this.NextRespawnTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + CooldownSeconds;
            this.SaveToDatabase(world);
            this.Destroy(world, reason, killer);
        }

        public void AddMoveEvent(GameWorld world)
        {
            if (this.MoveEvent is null)
            {
                PetMoveEvent ev = new PetMoveEvent();
                ev.Ticks += (long)(this.MoveSpeed * world.TimerFrequency);
                ev.Player = this;

                world.EventHandler.AddEvent(ev);

                this.MoveEvent = ev;
            }
        }

        /**
         * NextStepTo, returns direction to go to get to x,y
         *
         * 1,2,3,4 = up,right,down,left
         *
         */
        public Direction NextStepTo(int x, int y, GameWorld world)
        {
            int nx, ny;
            int dx, dy;

            dx = x - this.MapX;
            dy = y - this.MapY;

            if (dx == 0 && dy == -1) return Direction.Up;
            if (dx == 0 && dy == 1) return Direction.Down;
            if (dx == 1 && dy == 0) return Direction.Right;
            if (dx == -1 && dy == 0) return Direction.Left;

            int shortestpath = Math.Abs(x - (this.MapX)) + Math.Abs(y - (this.MapY));
            Direction shortest = Direction.Up;

            int temp;
            int f1 = 0, f2 = 0, f3 = 0, f4 = 0;
            int d1 = 0, d2 = 0, d3 = 0, d4 = 0;
            nx = this.MapX;
            ny = this.MapY - 1;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d1 = 1;
                if (this.CanMoveTo(nx, ny))
                {
                    shortestpath = temp;
                    shortest = Direction.Up;
                    f1++;
                }
            }

            nx = this.MapX + 1;
            ny = this.MapY;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d2 = 1;
                if (this.CanMoveTo(nx, ny))
                {
                    shortestpath = temp;
                    shortest = Direction.Right;
                    f2++;
                }
            }

            nx = this.MapX;
            ny = this.MapY + 1;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d3 = 1;
                if (this.CanMoveTo(nx, ny))
                {
                    shortestpath = temp;
                    shortest = Direction.Down;
                    f3++;
                }
            }

            nx = this.MapX - 1;
            ny = this.MapY;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d4 = 1;
                if (this.CanMoveTo(nx, ny))
                {
                    shortestpath = temp;
                    shortest = Direction.Left;
                    f4++;
                }
            }
            nx = this.MapX;
            ny = this.MapY;
            if ((f1 == f2) && (f1 == 1)) { shortest = (Math.Abs(x - nx) > Math.Abs(y - ny)) ? Direction.Right : Direction.Up; }
            if ((f1 == f4) && (f1 == 1)) { shortest = (Math.Abs(x - nx) > Math.Abs(y - ny)) ? Direction.Left : Direction.Up; }
            if ((f2 == f3) && (f2 == 1)) { shortest = (Math.Abs(x - nx) > Math.Abs(y - ny)) ? Direction.Right : Direction.Down; }
            if ((f3 == f4) && (f3 == 1)) { shortest = (Math.Abs(x - nx) > Math.Abs(y - ny)) ? Direction.Left : Direction.Down; }

            int rand = 0;

            if (shortestpath == Math.Abs(x - (this.MapX)) + Math.Abs(y - (this.MapY)))
            {
                rand = world.Random.Next(1, 3);
                if (d1 == 1) { shortest = (rand == 1) ? Direction.Right : Direction.Left; }
                if (d2 == 1) { shortest = (rand == 1) ? Direction.Up : Direction.Down; }
                if (d3 == 1) { shortest = (rand == 1) ? Direction.Right : Direction.Left; }
                if (d4 == 1) { shortest = (rand == 1) ? Direction.Up : Direction.Down; }
            }
            return shortest;
        }

        public override void MoveTo(GameWorld world, int x, int y)
        {
            List<Player> beforeRange = this.Map.GetPlayersInRange(this);
            List<NPC> beforeNPCRange = this.Map.GetNPCsInRange(this);

            // move off this square so null
            this.Map.SetCharacter(null, this.MapX, this.MapY);
            this.MapX = x;
            this.MapY = y;
            // move onto this square so this
            this.Map.SetCharacter(this, this.MapX, this.MapY);
            this.Map.GroundZones.RecheckBuffs(this, world);

            try
            {
                this.Map.Script?.Object.OnPetMove(this.Map, this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnPetMove {0} ({1}) owner {2} ({3}) Exception", this.Map.Name, this.Map.ID, this.Owner.Name, this.Owner.LoginID);
            }

            List<Player> afterRange = this.Map.GetPlayersInRange(this);
            List<NPC> afterNPCRange = this.Map.GetNPCsInRange(this);

            string mkc = P.MakePetCharacter(this);
            // Send to all people that are in after but aren't in before MKC
            foreach (var player in afterRange.Except<Player>(beforeRange))
            {
                world.Send(player, mkc);
            }

            // Send to everyone MOC
            string packet = P.MoveCharacter(this);
            foreach (var player in afterRange.Union<Player>(beforeRange).Distinct<Player>())
            {
                world.Send(player, packet);
            }
            // check if aggro any npcs
            foreach (var npc in afterNPCRange.Union<NPC>(beforeNPCRange).Distinct<NPC>())
            {
                npc.AggroIfInRange(this, world);
            }

            string erc = P.EraseCharacter(this.LoginID);
            // Send to all people that aren't in after but are in before ERC
            foreach (var player in beforeRange.Except<Player>(afterRange))
            {
                world.Send(player, erc);
            }

            // Remove npc aggro towards player
            foreach (var npc in beforeNPCRange.Except<NPC>(afterNPCRange))
            {
                npc.RemoveAggro(this);
            }
        }

        public void TeleportToOwner(GameWorld world)
        {
            List<Player> beforeRange = this.Map.GetPlayersInRange(this);
            List<NPC> beforeNPCRange = this.Map.GetNPCsInRange(this);

            // ERC + MKC instead of the MOC MoveTo would send: clients tween MOC,
            // so a long jump would sprint the pet across the screen.
            string erase = P.EraseCharacter(this.LoginID);
            foreach (var player in beforeRange)
            {
                world.Send(player, erase);
            }

            this.Map.SetCharacter(null, this.MapX, this.MapY);

            this.MapX = this.Owner.MapX;
            this.MapY = this.Owner.MapY;
            this.Map.PlaceCharacter(this);
            this.Map.SetCharacter(this, this.MapX, this.MapY);
            this.Map.GroundZones.RecheckBuffs(this, world);

            this.Facing = this.Owner.Facing;

            try
            {
                this.Map.Script?.Object.OnPetMove(this.Map, this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnPetMove {0} ({1}) owner {2} ({3}) Exception", this.Map.Name, this.Map.ID, this.Owner.Name, this.Owner.LoginID);
            }

            string mkc = P.MakePetCharacter(this);
            List<Player> afterRange = this.Map.GetPlayersInRange(this);
            foreach (var player in afterRange)
            {
                world.Send(player, mkc);
            }

            List<NPC> afterNPCRange = this.Map.GetNPCsInRange(this);

            foreach (var npc in beforeNPCRange.Except<NPC>(afterNPCRange))
            {
                npc.RemoveAggro(this);
            }
            foreach (var npc in afterNPCRange.Union<NPC>(beforeNPCRange).Distinct<NPC>())
            {
                npc.AggroIfInRange(this, world);
            }
        }

        /**
         * FaceTo, faces to direction
         *
         */
        public void FaceTo(Direction direction, GameWorld world)
        {
            if (this.Facing == direction) return;

            this.Facing = direction;
            string packet = P.ChangeHeading(this);
            List<Player> range = this.Map.GetPlayersInRange(this);
            foreach (var player in range)
            {
                world.Send(player, packet);
            }
        }

        public bool IsOwnerIdle(GameWorld world)
        {
            return this.Owner.LastActive + (world.Settings.PetIdleTimeout * world.TimerFrequency) <= world.TimeNow;
        }

        public void AddAttackEvent(GameWorld world)
        {
            if (this.AttackEvent is null)
            {
                PetAttackEvent ev = new PetAttackEvent();
                ev.Ticks += (long)(this.AttackSpeed * world.TimerFrequency);
                ev.Player = this;

                world.EventHandler.AddEvent(ev);

                this.AttackEvent = ev;
            }
        }

        /**
         * Player was attacked by character
         *
         */
        public override void Attacked(ICharacter character, long damage, GameWorld world)
        {
            if (!this.IsAlive) return;

            // pvp 1/2 damage
            if (damage > 0 && character is Player) damage /= 2;

            damage = DamageIntercept.Apply(this, character, damage, world);

            List<Player> range = this.Map.GetPlayersInRange(this);

            string packet;

            if (damage == 0)
            {
                packet = P.BattleTextMiss(this);
                foreach (var p in range)
                {
                    world.Send(p, packet);
                }
                return;
            }

            if (Utils.Dodges(this.MaxStats.Dexterity, world.Settings.DexterityPerDodgePercent, world.Settings.MaxDodgeChance, world.Random))
            {
                packet = P.BattleTextMiss(this);
                foreach (var p in range)
                {
                    world.Send(p, packet);
                }
                return;
            }

            if (damage > 0)
            {
                packet = P.BattleTextDamage(this, damage) + "\x1";
            }
            else
            {
                packet = P.BattleTextHeal(this, damage) + "\x1";
            }

            this.CurrentHP -= damage;

            if (this.CurrentHP <= 0)
            {
                this.DestroyWithCooldown(world, PetDespawnReason.Killed, character);
            }
            else
            {
                packet += P.VitalsPercentage(this);
                this.AddRegenEvent(world);
            }

            foreach (var p in range)
            {
                world.Send(p, packet);
            }
        }

        public override void AddExperience(long exp, GameWorld world, ExperienceMessage message)
        {
            if (world.Settings.ExperienceCap > 0 &&
                this.Experience + this.ExperienceSold > world.Settings.ExperienceCap)
            {
                return;
            }

            // Experience modifier for everyone under the limit
            if (!(world.Settings.ExperienceModifierLimit > 0 &&
                this.Experience + this.ExperienceSold > world.Settings.ExperienceModifierLimit))
            {
                exp = (long)(exp * world.Settings.ExperienceModifier);
            }

            this.Experience += exp;

            long levelup;
            int levels = 0;

            int i = this.Level;
            ClassLevel? level = this.Class.GetLevel(i);
            while (this.Class.GetLevel(i) is not null)
            {
                levelup = level!.Experience;
                if (levelup == 0) break;
                if (this.Experience >= levelup)
                {
                    levels++;
                }
                else
                {
                    break;
                }

                i++;
                level = this.Class.GetLevel(i);
            }

            if (levels == 0)
            {
                return;
            }

            this.RemoveStats(this.Class.GetLevel(this.Level)!.BaseStats, world);
            this.Level += levels;
            this.AddStats(this.Class.GetLevel(this.Level)!.BaseStats, world);
            this.CurrentHP = this.MaxHP;
            this.CurrentMP = this.MaxMP;

            this.WeaponDamage += (levels * 3) + (world.Random.Next(0, 3) * levels);

            List<Player> range = this.Map.GetPlayersInRange(this);
            string packet = P.BattleTextYellow(this, "Level Up!");
            world.Send(this, packet);
            foreach (var player in range)
            {
                world.Send(player, packet);
            }
        }

        public override int WeaponDelay
        {
            get => (int)this.AttackSpeed;
            set
            {

            }
        }
    }
}
