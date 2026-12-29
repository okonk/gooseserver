using System.Text;
using System.Collections;

using Goose.Events;
using Goose.Quests;
using Goose.Scripting;

namespace Goose
{
    /**
     * NPC
     *
     */
    public class NPC : ICharacter
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public Goose.Lighting.LightResolver Lights { get; } = new();

        private CharacterParticles? particles;
        public CharacterParticles Particles => this.particles ??= new(this);

        public enum States
        {
            Alive = 0,
            Dead
        }
        public States State { get; set; }

        /**
         * Hidden, GM-invisible style: clients were sent ERC, the NPC is off its tile and out of
         * every range lookup, and it takes no damage and does not regen until Reveal.
         */
        public bool Hidden { get; private set; }

        public class Aggro
        {
            public long Taunt;
            public long Damage;

            public Aggro(long damage, long taunt)
            {
                this.Taunt = taunt;
                this.Damage = damage;
            }

            public static bool operator >(Aggro lhs, Aggro rhs)
            {
                if (lhs.Taunt + lhs.Damage > rhs.Taunt + rhs.Damage) return true;
                return false;
            }
            public static bool operator <(Aggro lhs, Aggro rhs)
            {
                if (lhs.Taunt + lhs.Damage < rhs.Taunt + rhs.Damage) return true;
                return false;
            }
        }

        public bool ShouldRespawn { get; set; }

        public enum ActiveTimes
        {
            Always,
            Day,
            Night,
        }

        public ActiveTimes ActiveAt { get; set; }

        public bool AwaitingActiveTime { get; private set; }

        public PropertiesDictionary Properties { get; set; } = new PropertiesDictionary();

        /**
         * LoginID is the ID assigned by the server on login
         */
        public int LoginID { get; set; }
        /**
         * Current map id
         */
        public int MapID { get; set; }
        /**
         * Current map x
         */
        public int MapX { get; set; }
        /**
         * Current map y
         */
        public int MapY { get; set; }
        /**
         * Current Map object
         */
        public Map Map { get; set; } = null!;
        /**
         * Stats from base, items, buffs
         */
        public AttributeSet MaxStats { get; set; } = null!;
        /**
         * Current HP
         */
        long currentHP;
        public long CurrentHP
        {
            get => this.currentHP;
            set
            {
                this.currentHP = Math.Min(value, this.MaxHP);
            }
        }
        /**
         * Current MP
         */
        long currentMP;
        public long CurrentMP
        {
            get => this.currentMP;
            set
            {
                currentMP = Math.Min(value, this.MaxMP);
            }
        }
        /**
          * Current SP
          */
        long currentSP;
        public long CurrentSP
        {
            get => this.currentSP;
            set
            {
                this.currentSP = Math.Min(value, this.MaxSP);
            }
        }

        public long MaxHP
        {
            get => this.TemporaryMaxHP ?? this.MaxStats.HP;
        }

        public long MaxMP
        {
            get => this.TemporaryMaxMP ?? this.MaxStats.MP;
        }

        public long MaxSP
        {
            get => this.TemporaryMaxSP ?? this.MaxStats.SP;
        }

        public long? TemporaryMaxHP { get; set; }

        public long? TemporaryMaxMP { get; set; }
        public long? TemporaryMaxSP { get; set; }

        /**
         * spawn map x
         */
        public int SpawnX { get; set; }
        /**
         * spawn map y
         */
        public int SpawnY { get; set; }


        public NPCTemplate.Types NPCType { get; set; }
        /**
         * Template ID
         */
        public int NPCTemplateID { get; set; }
        /**
         *
         */
        public NPCTemplate NPCTemplate { get; set; } = null!;
        /**
         * Character name
         */
        public string Name { get; set; } = null!;
        /**
         * Name prefix
         */
        public string Title { get; set; } = null!;
        /**
         * Name postfix
         */
        public string Surname { get; set; } = null!;
        /**
         * Facing direction
         */
        public Direction Facing { get; set; }
        /**
         * BaseStats, stats loaded from database
         */
        public AttributeSet BaseStats { get; set; } = null!;
        /**
         * Hair style id
         */
        public int HairID { get; set; }
        /**
         * Hair colour r
         */
        public int HairR { get; set; }
        /**
         * Hair colour g
         */
        public int HairG { get; set; }
        /**
         * Hair colour b
         */
        public int HairB { get; set; }
        /**
         * Hair colour a
         */
        public int HairA { get; set; }
        /**
         * Body colour r
         */
        public int BodyR { get; set; }
        /**
         * Body colour g
         */
        public int BodyG { get; set; }
        /**
         * Body colour b
         */
        public int BodyB { get; set; }
        /**
         * Body colour a
         */
        public int BodyA { get; set; }
        /**
         * Face id
         */
        public int FaceID { get; set; }
        /**
         * Body ID
         */
        public int BodyID { get; set; }
        /**
         * Body ID
         */
        public int CurrentBodyID { get; set; }
        /**
         * Body state/pose
         */
        public int BodyState { get; set; }
        /**
         * Experience
         */
        public long Experience { get; set; }
        /**
         * Level
         */
        public int Level { get; set; }
        /**
         * Class ID
         */
        public int ClassID { get; set; }
        /**
         * Class object
         */
        public Class Class { get; set; } = null!;
        /**
         * Respawn time in seconds
         */
        public int RespawnTime { get; set; }

        public long LastSpawnTime { get; set; }

        public int LastRespawnTimeSeconds { get; set; }

        /**
         * Aggro range in tiles
         */
        public int AggroRange { get; set; }
        /**
         * Attack range in tiles
         */
        public int AttackRange { get; set; }
        /**
         * Does Root effect this npc
         */
        public bool CanBeRooted { get; set; }
        /**
         * Does Stun effect this npc
         */
        public bool CanBeStunned { get; set; }
        /**
         * Does snare effect this npc
         */
        public bool CanBeSlowed { get; set; }
        /**
         * Is npc invincible
         */
        public bool CanBeKilled { get; set; }
        // Damage applied by the latest player hit after every interceptor; spell scripts read it
        // because the formula result they see is the pre-interception value.
        public long LastDamageTaken { get; private set; }
        /**
         * Attack speed in seconds
         */
        public double AttackSpeed { get; set; }
        /**
         * Move speed in seconds
         */
        public double MoveSpeed { get; set; }
        /**
         * Stationary
         */
        public bool CanMove { get; set; }
        public bool HideName { get; set; }

        private Direction SpawnFacing(NPCTemplate template)
        {
            var facing = this.Properties.GetProperty("facing", template.Facing);
            return Enum.IsDefined(facing) ? facing : template.Facing;
        }
        /**
         * Items part of MKC String
         */
        public string EquippedItems { get; set; } = null!;
        /**
         * Weapon damage
         */
        public long WeaponDamage { get; set; }
        /**
         * So regen event doesn't double up
         */
        public bool RegenEventExists { get; set; }

        /**
         * AggroTarget, the player the npc is aggro at if any
         */
        public Player? AggroTarget { get; set; }
        /**
         * AggroValue, the amount of aggro the npc has against target
         */
        public Aggro AggroValue { get; set; } = null!;
        /**
         * Mapping of all aggros
         */
        public Dictionary<Player, Aggro> AggroTargetToValue { get; set; } = null!;

        public List<NPCTemplate>? Allies { get => this.NPCTemplate.Allies; }

        /**
         * So move event doesn't double up
         */
        public Event? MoveEvent { get; set; }

        /**
          * So attack event doesn't double up
          */
        public Event? AttackEvent { get; set; }

        public List<Buff> Buffs { get; set; } = null!;

        /**
         * Count of buffs with an Invisible/SeeInvisible spell effect. Public set is
         * intentional: scripts may drive invisibility directly, and the counters are
         * the authoritative invis state. AddBuff/RemoveBuff keep them in sync with
         * Buffs for buff-driven changes.
         */
        public int InvisibleBuffCount { get; set; }
        public int SeeInvisibleBuffCount { get; set; }

        public bool IsInvisible { get => this.InvisibleBuffCount > 0; }

        public bool CanSeeInvisible { get => this.SeeInvisibleBuffCount > 0; }

        private void AddToInvisCounters(SpellEffect effect)
        {
            if (effect is null) return;
            if (effect.EffectType == SpellEffect.EffectTypes.Invisible) this.InvisibleBuffCount++;
            else if (effect.EffectType == SpellEffect.EffectTypes.SeeInvisible) this.SeeInvisibleBuffCount++;
        }

        private void RemoveFromInvisCounters(SpellEffect effect)
        {
            if (effect is null) return;
            if (effect.EffectType == SpellEffect.EffectTypes.Invisible) this.InvisibleBuffCount--;
            else if (effect.EffectType == SpellEffect.EffectTypes.SeeInvisible) this.SeeInvisibleBuffCount--;
        }

        public NPCVendorSlot[]? VendorItems { get => this.NPCTemplate.VendorItems; }
        public List<NPCVendorSection>? VendorSections { get => this.NPCTemplate.VendorSections; }
        public bool IsVendor { get => this.VendorItems is not null || this.VendorSections is { Count: > 0 }; }

        public NPCTemplate.BehaviourTypes Behaviour { get => this.NPCTemplate.Behaviour; }
        public long BehaviourTimeout { get => this.NPCTemplate.BehaviourTimeout; }
        public long LastAttackTime { get; set; }

        public string? CurrencyId { get => this.NPCTemplate.CurrencyId; }

        internal List<Quest> Quests { get; set; } = null!;

        public Script<INPCScript>? Script { get => this.NPCTemplate.Script; }

        public string ScriptParams { get => this.NPCTemplate.ScriptParams; }

        public object? ScriptStore { get; set; }

        public int ArmorPierce { get => this.NPCTemplate.ArmorPierce; }

        /**
         * CanMoveTo, checks if character can move to the specified x,y
         *
         */
        public bool CanMoveTo(int x, int y)
        {
            return this.Map.CanMoveTo(this, x, y);
        }

        public void OnMoveEvent(GameWorld world)
        {
            try
            {
                this.Script?.Object.OnMoveEvent(this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC OnMoveEvent {0} Exception", this.Name);
            }
        }

        public void HandleMoveEvent(GameWorld world)
        {
            if (this.Hidden)
            {
                this.AddMoveEvent(world);
                return;
            }

            foreach (var b in this.Buffs)
            {
                // can't move when stunned or rooted
                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun ||
                    b.SpellEffect.EffectType == SpellEffect.EffectTypes.Root)
                {
                    this.AddMoveEvent(world);
                    return;
                }
            }

            Direction direction;
            if (this.AggroTarget is null)
            {
                if (this.MoveSpeed <= 0) return;
                if (!this.CanMove)
                {
                    // Return to spawn point if stationary npc
                    if (this.MapX != this.SpawnX || this.MapY != this.SpawnY)
                    {
                        direction = this.NextStepTo(this.SpawnX, this.SpawnY, world);
                    }
                    else
                    {
                        return;
                    }
                }
                else
                {
                    // if outside of spawn area, try to move back to it
                    if (Math.Abs(this.MapX - this.SpawnX) > 10 || Math.Abs(this.MapY - this.SpawnY) > 10)
                    {
                        direction = this.NextStepTo(this.SpawnX, this.SpawnY, world);
                    }
                    else
                    {
                        direction = (Direction)world.Random.Next(1, 5);
                    }
                }
            }
            else
            {
                // Fix being hit from across map bug.
                // If the player isn't on same map/in screen range then lose aggro
                if (this.AggroTarget.Map == this.Map &&
                    Math.Abs(this.AggroTarget.MapX - this.MapX) < Map.RANGE_X &&
                    Math.Abs(this.AggroTarget.MapY - this.MapY) < Map.RANGE_Y)
                {
                    direction =
                        this.NextStepTo(this.AggroTarget.MapX, this.AggroTarget.MapY, world);
                }
                else
                {
                    this.AggroTargetToValue.Remove(this.AggroTarget);
                    this.AggroTarget = null;

                    List<Player> remove = [];

                    Player? highest = null;
                    NPC.Aggro aggro = new NPC.Aggro(0, 0);
                    foreach (KeyValuePair<Player, NPC.Aggro> p in this.AggroTargetToValue)
                    {
                        if (p.Value > aggro)
                        {
                            if (p.Key.Map == this.Map &&
                                Math.Abs(p.Key.MapX - this.MapX) < Map.RANGE_X &&
                                Math.Abs(p.Key.MapY - this.MapY) < Map.RANGE_Y)
                            {
                                aggro = p.Value;
                                highest = p.Key;
                            }
                            else
                            {
                                remove.Add(p.Key);
                            }
                        }
                    }

                    foreach (var p in remove)
                    {
                        this.AggroTargetToValue.Remove(p);
                    }

                    if (highest is null)
                    {
                        this.AddMoveEvent(world);
                        return;
                    }
                    else
                    {
                        this.AggroTarget = highest;
                        this.AggroValue = aggro;

                        direction =
                            this.NextStepTo(this.AggroTarget.MapX, this.AggroTarget.MapY, world);
                    }
                }
            }


            this.StepTo(direction, world);
            this.AddMoveEvent(world);
        }

        public bool StepTo(Direction direction, GameWorld world)
        {
            int x = this.MapX;
            int y = this.MapY;

            (x, y) = direction switch
            {
                Direction.Up => (x, y - 1),
                Direction.Right => (x + 1, y),
                Direction.Down => (x, y + 1),
                Direction.Left => (x - 1, y),
                _ => (x, y),
            };

            if (this.CanMoveTo(x, y))
            {
                this.MoveTo(world, x, y);
                this.Facing = direction;
                return true;
            }

            this.FaceTo(direction, world);
            return false;
        }

        public Direction? PathStepTo(int x, int y, GameWorld world, Func<int, int, bool>? isBlocked = null)
        {
            List<(int X, int Y)>? path = this.Map.FindPath(this.MapX, this.MapY, x, y, isBlocked);
            if (path is null || path.Count == 0) return null;

            var (sx, sy) = path[0];
            return sx > this.MapX ? Direction.Right :
                   sx < this.MapX ? Direction.Left :
                   sy > this.MapY ? Direction.Down :
                   Direction.Up;
        }

        /**
         * MoveTo, moves character
         *
         */
        public void MoveTo(GameWorld world, int x, int y)
        {
            List<Player> beforeRange = this.Map.GetPlayersInRange(this);
            // move off this square so null
            this.Map.SetCharacter(null, this.MapX, this.MapY);
            this.MapX = x;
            this.MapY = y;
            // moveto this square so this
            this.Map.SetCharacter(this, this.MapX, this.MapY);
            this.Map.GroundZones.RecheckBuffs(this, world);

            List<Player> afterRange = this.Map.GetPlayersInRange(this);

            string mkc = P.MakeNPCCharacter(this);
            // Send to all people that are in after but aren't in before MKC
            foreach (var player in afterRange.Except<Player>(beforeRange))
            {
                world.Send(player, mkc);
                world.QuestHandler.SendIcon(player, this, world);
            }
            // Send to everyone MOC
            string packet = P.MoveCharacter(this);
            foreach (var player in afterRange.Union<Player>(beforeRange).Distinct<Player>())
            {
                world.Send(player, packet);

                if (!player.IsGMInvisible)
                    this.AggroIfInRange(player, world);
            }
            string erc = P.EraseCharacter(this.LoginID);
            // Send to all people that aren't in after but are in before ERC
            foreach (var player in beforeRange.Except<Player>(afterRange))
            {
                world.Send(player, erc);
                this.RemoveAggro(player);
            }

            if (this.AggroTarget is not null)
            {
                packet = "";

                List<NPC> npcs = this.Map.GetNPCsInRange(this);
                foreach (var npc in npcs)
                {
                    if (!this.Allies!.Contains(npc.NPCTemplate)) continue;
                    if (npc.AggroTarget is not null) continue;

                    if (Math.Abs(npc.MapX - this.MapX) <= npc.AggroRange &&
                        Math.Abs(npc.MapY - this.MapY) <= npc.AggroRange)
                    {
                        npc.AddAggro(this.AggroTarget, 1, world);
                        packet += P.NPCAngryEmote(npc) + "\x1";

                        npc.AddMoveEvent(world);
                        npc.AddAttackEvent(world);
                    }
                }
                if (packet.Equals("")) return;
                packet = packet.TrimEnd('\x1');
                foreach (var p in afterRange.Union<Player>(beforeRange).Distinct<Player>())
                {
                    world.Send(p, packet);
                }
            }
        }

        /**
         * LoadFromTemplate
         *
         */
        public bool LoadFromTemplate(GameWorld world, int map_id, int map_x, int map_y, NPCTemplate template, bool shouldRespawn,
            PropertiesDictionary? properties = null)
        {
            if (!NPCHandler.ValidateAndNormalize(template))
            {
                log.Error("NPC template {0}: invalid template; spawn skipped", template?.NPCTemplateID);
                return false;
            }

            this.ShouldRespawn = shouldRespawn;
            this.Properties = template.Properties.Clone();
            if (properties is not null)
            {
                foreach (var (key, value) in properties)
                    this.Properties[key] = value;
            }

            this.Map = world.MapHandler.GetMap(map_id)!;
            if (this.Map is null) return false;
            this.MapID = map_id;
            this.MapX = map_x;
            this.MapY = map_y;
            this.State = States.Dead;

            this.AggroRange = template.AggroRange;
            this.AttackRange = template.AttackRange;
            this.AttackSpeed = template.AttackSpeed;
            this.BaseStats = new AttributeSet();
            this.BaseStats += template.BaseStats;
            this.BodyID = template.BodyID;
            this.BodyA = template.BodyA;
            this.BodyB = template.BodyB;
            this.BodyG = template.BodyG;
            this.BodyR = template.BodyR;
            this.BodyState = template.BodyState;
            this.CanBeKilled = template.CanBeKilled;
            this.CanBeRooted = template.CanBeRooted;
            this.CanBeSlowed = template.CanBeSlowed;
            this.CanBeStunned = template.CanBeStunned;
            // Template see-invisible is a persistent +1 so buff churn can never
            // drop it, and it stacks with real SeeInvisible buffs.
            if (template.SeeInvisible) this.SeeInvisibleBuffCount++;
            this.CanMove = this.Properties.GetProperty("canMove", template.CanMove);
            this.HideName = this.Properties.GetProperty("hideName", template.HideName);
            var lightKey = new Goose.Lighting.LightSourceKey(Goose.Lighting.LightSourceType.Template, 0);
            Goose.Lighting.LightState? light = null;
            if (this.Properties.TryGetValue("light", out object? lightValue))
            {
                if (Goose.Lighting.LightState.TryParse(lightValue, Goose.Lighting.LightState.TemplatePriority, out var parsed))
                    light = parsed;
                else
                    log.Error("npc {0} on map {1} at {2},{3}: unreadable light property", template.NPCTemplateID, map_id, map_x, map_y);
            }
            CharacterLights.Apply(this, lightKey, light, null);
            this.ActiveAt = ParseActiveAt(this.Properties, template.NPCTemplateID, map_id, map_x, map_y);
            if (this.ActiveAt != ActiveTimes.Always && !this.Map.Ambience.HasDayCycle)
                log.Warn("npc {0} on map {1} at {2},{3}: activeAt is set but the map has no day cycle", template.NPCTemplateID, map_id, map_x, map_y);
            this.ClassID = template.ClassID;
            this.EquippedItems = template.EquippedItems;
            this.Experience = template.Experience;
            this.FaceID = template.FaceID;
            this.Facing = this.SpawnFacing(template);
            this.HairA = template.HairA;
            this.HairB = template.HairB;
            this.HairG = template.HairG;
            this.HairID = template.HairID;
            this.HairR = template.HairR;
            this.Level = template.Level;
            this.MaxStats = new AttributeSet();
            this.MaxStats += this.BaseStats;
            this.MoveSpeed = template.MoveSpeed;
            this.Name = template.Name;
            this.NPCTemplateID = template.NPCTemplateID;
            this.NPCTemplate = template;
            this.NPCType = template.NPCType;
            this.RespawnTime = template.RespawnTime;
            this.LastRespawnTimeSeconds = this.RespawnTime;
            this.Surname = template.Surname;
            this.Title = template.Title;
            this.WeaponDamage = template.WeaponDamage;
            Class? cls = world.ClassHandler.GetClass(this.ClassID);
            if (cls is null || cls.GetLevel(this.Level) is null)
            {
                log.Error("NPC template {0}: class {1}/level {2} not found; spawn skipped",
                    template.NPCTemplateID, this.ClassID, this.Level);
                return false;
            }
            this.Class = cls;
            this.MaxStats += cls.GetLevel(this.Level)!.BaseStats;
            this.Quests = template.Quests;

            this.SpawnX = this.MapX;
            this.SpawnY = this.MapY;

            this.Buffs = [];

            this.Map.AddNPC(this);

            this.SpawnIfActive(world);

            return true;
        }

        private static ActiveTimes ParseActiveAt(PropertiesDictionary properties, int templateId, int mapId, int x, int y)
        {
            if (!properties.TryGetValue("activeAt", out object? value) || value is null) return ActiveTimes.Always;

            switch (value.ToString()?.Trim().ToLowerInvariant())
            {
                case "" or "always": return ActiveTimes.Always;
                case "day": return ActiveTimes.Day;
                case "night": return ActiveTimes.Night;
                default:
                    log.Error("npc {0} on map {1} at {2},{3}: unknown activeAt '{4}'", templateId, mapId, x, y, value);
                    return ActiveTimes.Always;
            }
        }

        public bool IsActiveTime(GameWorld world)
        {
            if (this.ActiveAt == ActiveTimes.Always || !this.Map.Ambience.HasDayCycle) return true;

            return this.Map.IsNight(world) == (this.ActiveAt == ActiveTimes.Night);
        }

        public void SpawnIfActive(GameWorld world)
        {
            if (this.IsActiveTime(world))
                this.Spawn(world);
            else
                this.AwaitingActiveTime = true;
        }

        public void UpdateActiveTime(GameWorld world)
        {
            if (this.ActiveAt == ActiveTimes.Always) return;

            bool active = this.IsActiveTime(world);
            if (active && this.AwaitingActiveTime && this.State == States.Dead)
            {
                this.Spawn(world);
            }
            else if (!active && this.State == States.Alive)
            {
                if (this.ShouldRespawn)
                    this.Withdraw(world);
                else
                    this.Despawn(world);
            }
        }

        public void Withdraw(GameWorld world)
        {
            if (this.State != States.Alive) return;

            string packet = P.EraseCharacter(this.LoginID);
            foreach (var player in this.Map.GetPlayersInRange(this))
                world.Send(player, packet);

            this.LeaveTile();
            this.State = States.Dead;
            this.MoveEvent = null;
            this.CurrentHP = 0;
            foreach (var b in this.Buffs.ToList())
                this.RemoveBuff(b, world);
            this.AggroTarget = null;
            this.AggroTargetToValue = [];
            this.AwaitingActiveTime = true;
        }

        /**
         * Spawn, spawns npc
         *
         * adds it to map list, adds a movement event if npc can move
         *
         */
        public void Spawn(GameWorld world)
        {
            this.AwaitingActiveTime = false;
            world.NPCHandler.AssignNewId(world, this);

            this.Particles.ClearScripted();

            try
            {
                this.Script?.Object.OnSpawnEvent(this, world);
                this.Map.Script?.Object.OnNPCSpawnEvent(this.Map, this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC OnSpawnEvent {0} Exception", this.Name);
            }

            this.LastSpawnTime = world.TimeNow;

            this.MapX = this.SpawnX;
            this.MapY = this.SpawnY;
            //ICharacter old = this.Map.GetCharacterAt(this.MapX, this.MapY);

            this.Map.PlaceCharacter(this);
            this.Particles.Refresh(world);
            this.State = States.Alive;
            this.Hidden = false;
            // move to this square so this
            this.Map.SetCharacter(this, this.MapX, this.MapY);

            this.CurrentHP = this.MaxHP;
            this.CurrentMP = this.MaxMP;
            this.CurrentSP = this.MaxSP;

            this.CurrentBodyID = this.BodyID;

            this.Facing = this.SpawnFacing(this.NPCTemplate);

            this.MoveEvent = null;

            this.AggroTarget = null;
            this.AggroValue = new Aggro(0, 0);
            this.AggroTargetToValue = [];

            List<Player> range = this.Map.GetPlayersInRange(this);
            string packet = P.MakeNPCCharacter(this);
            foreach (var player in range)
            {
                world.Send(player, packet);
                world.QuestHandler.SendIcon(player, this, world);

                if (!player.IsGMInvisible)
                    this.AggroIfInRange(player, world);
            }

            this.Map.GroundZones.RecheckBuffs(this, world);
            this.AddMoveEvent(world);
        }

        public void Hide(GameWorld world)
        {
            if (this.Hidden || this.State != States.Alive) return;

            string packet = P.EraseCharacter(this.LoginID);
            foreach (var player in this.Map.GetPlayersInRange(this))
                world.Send(player, packet);
            this.LeaveTile();
            this.Hidden = true;
            this.Map.GroundZones.RecheckBuffs(this, world);
        }

        public void Reveal(GameWorld world, int x, int y)
        {
            if (!this.Hidden || this.State != States.Alive) return;

            this.MapX = x;
            this.MapY = y;
            this.Map.PlaceCharacter(this);
            this.Map.SetCharacter(this, this.MapX, this.MapY);
            this.Hidden = false;
            this.Map.GroundZones.RecheckBuffs(this, world);

            string packet = P.MakeNPCCharacter(this);
            foreach (var player in this.Map.GetPlayersInRange(this))
            {
                world.Send(player, packet);
                world.QuestHandler.SendIcon(player, this, world);
            }
        }

        private void LeaveTile()
        {
            // A hidden NPC is already off its tile, and a player may be standing there now.
            if (this.Map.GetCharacterAt(this.MapX, this.MapY) == this)
                this.Map.SetCharacter(null, this.MapX, this.MapY);
            this.Hidden = false;
        }

        public void Despawn(GameWorld world)
        {
            if (this.State != States.Alive) return;

            string packet = P.EraseCharacter(this.LoginID);
            foreach (var player in this.Map.GetPlayersInRange(this))
            {
                world.Send(player, packet);
            }

            this.LeaveTile();
            this.State = States.Dead;
            this.MoveEvent = null;
            this.CurrentHP = 0;
            this.ShouldRespawn = false;

            List<Buff> removebuff = [];
            foreach (var b in this.Buffs)
            {
                removebuff.Add(b);
            }
            foreach (var b in removebuff)
            {
                this.RemoveBuff(b, world);
            }

            this.Map.RemoveNPC(this);
            world.NPCHandler.Release(this);
        }

        // Only the strongest snare applies, matching players.
        public double SnarePercent =>
            this.Buffs.Where(b => b.SpellEffect.EffectType == SpellEffect.EffectTypes.Snare)
                      .Select(b => b.SpellEffect.SnarePercent)
                      .DefaultIfEmpty(0)
                      .Max();

        /**
         * AddMoveEvent, adds move event to event handler
         *
         */
        public void AddMoveEvent(GameWorld world)
        {
            if (this.MoveEvent is null && this.MoveSpeed > 0)
            {
                double snared = this.SnarePercent / 100.0;

                NPCMoveEvent ev = new NPCMoveEvent();
                ev.Ticks += (long)((this.MoveSpeed * (1 + snared)) * world.TimerFrequency);
                ev.NPC = this;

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
            int f1=0, f2=0, f3=0, f4=0;
            int d1=0, d2=0, d3=0, d4=0;
            nx = this.MapX;
            ny = this.MapY - 1;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d1=1;
                if (this.CanMoveTo(nx,ny)) {
                    shortestpath = temp;
                    shortest = Direction.Up;
                    f1++;
                }
            }

            nx = this.MapX + 1;
            ny = this.MapY;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d2=1;
                if (this.CanMoveTo(nx, ny)) {
                    shortestpath = temp;
                    shortest = Direction.Right;
                    f2++;
                }
            }

            nx = this.MapX;
            ny = this.MapY + 1;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d3=1;
                if (this.CanMoveTo(nx, ny)) {
                    shortestpath = temp;
                    shortest = Direction.Down;
                    f3++;
                }
            }

            nx = this.MapX - 1;
            ny = this.MapY;
            if ((temp = (Math.Abs(x - nx) + Math.Abs(y - ny))) <= shortestpath)
            {
                d4=1;
                if (this.CanMoveTo(nx, ny)) {
                    shortestpath = temp;
                    shortest = Direction.Left;
                    f4++;
                }
            }
            nx = this.MapX;
            ny = this.MapY;
            if ((f1==f2) && (f1 == 1)) { shortest = (Math.Abs(x-nx)>Math.Abs(y-ny))? Direction.Right : Direction.Up; }
            if ((f1==f4) && (f1 == 1)) { shortest = (Math.Abs(x-nx)>Math.Abs(y-ny))? Direction.Left : Direction.Up; }
            if ((f2==f3) && (f2 == 1)) { shortest = (Math.Abs(x-nx)>Math.Abs(y-ny))? Direction.Right : Direction.Down; }
            if ((f3==f4) && (f3 == 1)) { shortest = (Math.Abs(x-nx)>Math.Abs(y-ny))? Direction.Left : Direction.Down; }

            int rand = 0;

            if (shortestpath == Math.Abs(x - (this.MapX)) + Math.Abs(y - (this.MapY)))
            {
                rand = world.Random.Next(1,3);
                if (d1==1)  { shortest = (rand == 1)? Direction.Right : Direction.Left; }
                if (d2==1)  { shortest = (rand == 1)? Direction.Up : Direction.Down; }
                if (d3==1)  { shortest = (rand == 1)? Direction.Right : Direction.Left; }
                if (d4==1)  { shortest = (rand == 1)? Direction.Up : Direction.Down; }
            }
            return shortest;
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

        /**
         * AddRegenEvent, adds regen event to eventhandler if needed
         *
         */
        public void AddRegenEvent(GameWorld world)
        {
            if (this.RegenEventExists) return;
            if (this.State == States.Dead) return;
            if (!this.CanRegenByScript(world)) return;

            if ((this.CurrentHP == this.MaxHP) &&
                (this.CurrentMP == this.MaxMP))
            {
                // Already max stats
                return;
            }

            RegenEvent ev = new RegenEvent();
            // H6: clamp to >= 1, a 0/negative period re-enqueues at now and spins EventHandler.Update
            ev.Ticks += (long)(Math.Max(1.0, world.Settings.RegenSpeed) * world.TimerFrequency);
            ev.NPC = this;

            this.RegenEventExists = true;

            world.EventHandler.AddEvent(ev);
        }

        /**
         *
         *
         */
        public void AddAggro(Player player, long value, GameWorld world)
        {
            this.AddAggro(player, value, false, world);
        }

        private void SendMessageToRange(GameWorld world, string message)
        {
            if (string.IsNullOrEmpty(message)) return;

            string packet = P.Chat(this.LoginID, this.Name, message);
            foreach (var p in this.Map.GetPlayersInRange(this))
            {
                world.Send(p, packet);
            }
        }

        /**
         * AddAggro, adds aggro to player
         *
         */
        public void AddAggro(Player player, long value, bool wastaunt, GameWorld world)
        {
            if (player.IsDead) return;

            // no target so just add to max/mapping
            if (this.AggroTarget is null)
            {
                this.AggroTarget = player;
                if (wastaunt) this.AggroValue = new Aggro(0, value);
                else this.AggroValue = new Aggro(value, 0);

                this.AggroTargetToValue[this.AggroTarget] = this.AggroValue;

                // Set last attack time so it doesn't teleport/whatever right away
                this.LastAttackTime = world.TimeNow;

                this.SendMessageToRange(world, this.NPCTemplate.AggroMessage);
            }
            // already got max aggro so increase it
            else if (this.AggroTarget == player)
            {
                if (wastaunt) this.AggroValue.Taunt += value;
                else this.AggroValue.Damage += value;

                this.AggroTargetToValue[player] = this.AggroValue;
            }
            else
            {
                Aggro? current = new Aggro(0, 0);
                // if player exists increment their aggro and check for max
                if (this.AggroTargetToValue.TryGetValue(player, out current))
                {
                    if (wastaunt) current.Taunt += value;
                    else current.Damage += value;

                    if (current > this.AggroValue)
                    {
                        this.AggroTarget = player;
                        this.AggroValue = current;
                    }
                    else
                    {
                        this.AggroTargetToValue[player] = current;
                    }
                }
                // else player didn't exist so check if they're the new max and add them
                else
                {
                    current = new Aggro(0, 0);

                    if (wastaunt) current.Taunt += value;
                    else current.Damage += value;
                    if (current > this.AggroValue)
                    {
                        this.AggroTarget = player;
                        this.AggroValue = current;

                        this.AggroTargetToValue[player] = this.AggroValue;
                    }
                    else
                    {
                        this.AggroTargetToValue[player] = current;
                    }
                }
            }

            // After the target is set: AddAttackEvent does nothing while AggroTarget is null.
            this.AddMoveEvent(world);
            this.AddAttackEvent(world);
        }

        /**
         * RemoveAggro, removes aggro towards player
         *
         */
        public void RemoveAggro(Player player)
        {
            this.AggroTargetToValue.Remove(player);

            if (this.AggroTarget == player)
            {
                // Set aggro to next highest
                Player? newaggro = null;
                Aggro highest = new Aggro(0, 0);

                foreach (KeyValuePair<Player, Aggro> p in this.AggroTargetToValue)
                {
                    if (p.Value > highest)
                    {
                        highest = p.Value;
                        newaggro = p.Key;
                    }
                }

                this.AggroTarget = newaggro;
                this.AggroValue = highest;
            }
        }

        public bool CanScriptTarget(Player player) =>
            player.IsScriptTargetable && (!player.IsInvisible || this.CanSeeInvisible);

        public List<Player> GetScriptTargetsInRange() =>
            this.Map.GetPlayersInRange(this).Where(this.CanScriptTarget).ToList();

        /**
         * AggroIfInRange, sets aggro to player if needed
         *
         */
        public void AggroIfInRange(Player player, GameWorld world)
        {
            if (player.IsDead) return;
            if (this.AggroRange == 0) return;
            if (this.AggroTarget is not null) return;
            if (player.IsInvisible && !this.CanSeeInvisible) return;

            if (Math.Abs(this.MapX - player.MapX) <= this.AggroRange &&
                Math.Abs(this.MapY - player.MapY) <= this.AggroRange)
            {
                string packet = P.NPCAngryEmote(this) + "\x1";

                this.AddAggro(player, 1, world);

                List<NPC> npcs = this.Map.GetNPCsInRange(this);
                foreach (var npc in npcs)
                {
                    if (!this.Allies!.Contains(npc.NPCTemplate)) continue;
                    if (npc.AggroTarget is not null) continue;

                    if (Math.Abs(npc.MapX - this.MapX) <= npc.AggroRange &&
                        Math.Abs(npc.MapY - this.MapY) <= npc.AggroRange)
                    {
                        npc.AddAggro(player, 1, world);
                        packet += P.NPCAngryEmote(npc) + "\x1";

                        npc.AddMoveEvent(world);
                        npc.AddAttackEvent(world);
                    }
                }

                List<Player> range = this.Map.GetPlayersInRange(this);
                packet = packet.TrimEnd('\x1');
                foreach (var p in range)
                {
                    world.Send(p, packet);
                }

                this.AddMoveEvent(world);
                this.AddAttackEvent(world);
            }
        }

        /**
         * NPC was attacked by character
         *
         * BattleText ids:
         * 1 - Red text
         * 7 - Green text
         * 10 - STUNNED
         * 11 - ROOTED
         * 20 - DODGE
         * 21 - MISS
         * 60 - Yellow text
         *
         */
        public void Attacked(ICharacter character, long damage, GameWorld world)
        {
            this.LastDamageTaken = 0;
            if (this.State == States.Dead || this.Hidden) return;

            try
            {
                this.Script?.Object.OnAttackedEvent(this, character, damage, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC OnAttackedEvent {0} ({1}) Exception", this.Name, this.NPCTemplateID);
            }

            if (character is Player)
            {
                List<Player> range = this.Map.GetPlayersInRange(this);

                Player player = (Player)character;
                string packet;

                if (!this.CanBeKilled)
                {
                    packet = P.BattleTextMiss(this);
                    foreach (var p in range)
                    {
                        world.Send(p, packet);
                    }
                    return;
                }

                damage = DamageIntercept.Apply(this, character, damage, world);
                damage = this.InterceptDamageTakenByScript(character, damage, world);
                this.LastDamageTaken = Math.Max(0, damage);

                packet = "";
                if (damage <= 0)
                {
                    packet = P.BattleTextMiss(this);
                    foreach (var p in range)
                    {
                        world.Send(p, packet);
                    }
                    this.AddAggro(player, 1, world);
                    this.AddAttackEvent(world);
                    return;
                }

                this.CurrentHP -= damage;
                packet += P.BattleTextDamage(this, damage) + "\x1";

                this.AddAggro(player, damage, world);
                this.AddAttackEvent(world);

                if (this.CurrentHP <= 0)
                {
                    // separate try/catch: a throwing NPC hook must not skip the map hook
                    try
                    {
                        this.Script?.Object.OnKilledEvent(this, character, world);
                    }
                    catch (Exception e)
                    {
                        log.Error(e, "NPC OnKilledEvent {0} ({1}) Exception", this.Name, this.NPCTemplateID);
                    }

                    try
                    {
                        this.Map.Script?.Object.OnNPCKilledEvent(this.Map, this, character, world);
                    }
                    catch (Exception e)
                    {
                        log.Error(e, "Map OnNPCKilledEvent {0} ({1}) npc {2} ({3}) Exception", this.Map.Name, this.Map.ID, this.Name, this.NPCTemplateID);
                    }

                    // move off this square so null
                    this.LeaveTile();
                    this.State = States.Dead;
                    this.MoveEvent = null;
                    this.CurrentHP = 0;
                    packet = P.EraseCharacter(this.LoginID);

                    if (this.ShouldRespawn)
                    {
                        this.AddRespawnEvent(world);
                    }
                    else
                    {
                        this.Map.RemoveNPC(this);
                        world.NPCHandler.Release(this);
                    }

                    Dictionary<Object, long> damages = [];
                    foreach (KeyValuePair<Player, Aggro> p in this.AggroTargetToValue)
                    {
                        if (p.Key.Group is not null)
                        {
                            if (damages.ContainsKey(p.Key.Group))
                            {
                                damages[p.Key.Group] = (long)damages[p.Key.Group] + p.Value.Damage;
                            }
                            else
                            {
                                damages[p.Key.Group] = p.Value.Damage;
                            }
                        }
                        else
                        {
                            damages[p.Key] = p.Value.Damage;
                        }
                    }

                    Object? highest = null;
                    bool rewarded = true;
                    long highestdamage = 0;
                    foreach (KeyValuePair<Object, long> p in damages)
                    {
                        if (p.Value > highestdamage)
                        {
                            highestdamage = p.Value;
                            highest = p.Key;
                        }
                    }

                    if (highest is not null)
                    {
                        if (highest is Group)
                        {
                            var credited = ((Group)highest).GainExperience(this, world);
                            this.NotifyKilled(character, credited, world);
                        }
                        else
                        {
                            Player.ExperienceMessage expMessage = Player.ExperienceMessage.Normal;
                            long experience = this.Experience;

                            if (this.Level + 9 < ((Player)highest!).Level)
                            {
                                experience = (long)(this.Experience * 0.10);
                                expMessage = Player.ExperienceMessage.TooHigh;
                            }

                            Player credited;
                            if (highest is Pet pet)
                            {
                                pet.Owner.Killed(this, world);
                                rewarded = pet.Owner.HasRecentKill(world);
                                if (rewarded)
                                {
                                    pet.Owner.AddExperience(experience, world, expMessage);
                                    ((Player)highest).AddExperience(experience, world, expMessage);
                                }
                                credited = pet.Owner;
                            }
                            else
                            {
                                ((Player)highest).LastKill = world.TimeNow;
                                ((Player)highest).Killed(this, world);
                                ((Player)highest).AddExperience(experience, world, expMessage);
                                credited = (Player)highest;
                            }
                            this.NotifyKilled(character, [credited], world);
                        }
                    }
                    else
                    {
                        log.Warn("NPC {0} died with no damage entries; kill reward skipped", this.NPCTemplateID);
                    }

                    List<Buff> removebuff = [];

                    foreach (var b in this.Buffs)
                    {
                        removebuff.Add(b);
                    }

                    foreach (var b in removebuff)
                    {
                        this.RemoveBuff(b, world);
                    }

                    if (highest is not null && rewarded)
                    {
                        if (highest is Group)
                            this.DropItems(((Group)highest).Players[0], world);
                        else
                            this.DropItems(((Player)highest), world);
                    }
                }
                else
                {
                    packet += P.VitalsPercentage(this);
                    this.AddRegenEvent(world);
                }

                packet = packet.TrimEnd('\x1');
                foreach (var p in range)
                {
                    world.Send(p, packet);
                }
            }
        }

        private bool CanRegenByScript(GameWorld world)
        {
            var script = this.Script;
            if (script is null) return true;

            try
            {
                return script.Object.CanRegen(this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC CanRegen {0} ({1}) Exception", this.Name, this.NPCTemplateID);
                return true;
            }
        }

        private long InterceptDamageTakenByScript(ICharacter attacker, long damage, GameWorld world)
        {
            var script = this.Script;
            if (script is null) return damage;

            try
            {
                return script.Object.InterceptDamageTaken(this, attacker, damage, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC InterceptDamageTaken {0} ({1}) Exception", this.Name, this.NPCTemplateID);
                return damage;
            }
        }

        private void NotifyKilled(ICharacter killer, IReadOnlyList<Player> credited, GameWorld world)
        {
            world.CommunityGoals.OnNpcKilled(this, credited, world);

            foreach (var script in world.ScriptHandler.GetGlobalScripts())
            {
                try
                {
                    script.Object.OnNPCKilled(this, killer, credited, world);
                }
                catch (Exception e)
                {
                    log.Error(e, "Global OnNPCKilled {0} npc {1} ({2}) Exception", script.FilePath, this.Name, this.NPCTemplateID);
                }
            }
        }

        /**
         * AddRespawnEvent, adds respawn event
         *
         */
        public void AddRespawnEvent(GameWorld world)
        {
            int respawnTime = this.LastRespawnTimeSeconds;

            if (this.RespawnTime < 120)
            {
                // Some more variance to hopefully force people to move around rather than macro in 1 spot
                long timeNow = world.TimeNow;
                long timeSinceSpawned = (timeNow - this.LastSpawnTime) / world.TimerFrequency;

                respawnTime = Math.Min(Math.Max(this.RespawnTime, (int)((respawnTime * world.Settings.RespawnTimeBackoff) - timeSinceSpawned)), 300);
                this.LastRespawnTimeSeconds = respawnTime;
            }

            int variance = Math.Min((int)(respawnTime * 0.15), 300);
            respawnTime = world.Random.Next(respawnTime - variance, respawnTime + variance + 1);

            NPCSpawnEvent ev = new NPCSpawnEvent();
            ev.Ticks += (long)(respawnTime * world.TimerFrequency);
            ev.NPC = this;

            world.EventHandler.AddEvent(ev);
        }

        public void OnAttackEvent(GameWorld world)
        {
            try
            {
                this.Script?.Object.OnAttackEvent(this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC OnAttackEvent {0} Exception", this.Name);
            }
        }

        public void HandleAttackEvent(GameWorld world, Action<ICharacter>? attack = null)
        {
            if (this.Hidden)
            {
                this.AddAttackEvent(world);
                return;
            }

            bool rooted = false;

            foreach (var b in this.Buffs)
            {
                // can't attack when stunned
                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun)
                {
                    this.LastAttackTime = world.TimeNow;
                    this.AddAttackEvent(world);
                    return;
                }

                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Root)
                {
                    rooted = true;
                    this.LastAttackTime = world.TimeNow;
                }

            }

            if (!rooted && this.Behaviour == NPCTemplate.BehaviourTypes.TeleportAggroIfUnreachable &&
                this.AggroTarget is not null && this.AggroTarget.Map == this.Map &&
                Math.Max(Math.Abs(this.MapX - this.AggroTarget.MapX),
                         Math.Abs(this.MapY - this.AggroTarget.MapY)) > Math.Max(4, this.AttackRange + 1) &&
                !this.Map.CanReachTile(this.MapX, this.MapY,
                    this.AggroTarget.MapX, this.AggroTarget.MapY, this.AttackRange))
            {
                this.AggroTarget.WarpTo(world, this.Map, this.MapX, this.MapY, false);
                this.LastAttackTime = world.TimeNow;
                this.SendMessageToRange(world, this.NPCTemplate.StuckMessage);
            }

            // Can't tele when rooted
            if (!rooted && this.LastAttackTime + this.BehaviourTimeout * world.TimerFrequency <
                world.TimeNow)
            {
                switch (this.Behaviour)
                {
                    case NPCTemplate.BehaviourTypes.TeleportAggro:
                        bool loseaggro = true;
                        this.AggroTarget!.WarpTo(world, this.Map,
                            this.MapX, this.MapY, !loseaggro);
                        // reset attack time so doesn't keep teleporting if it can't attack
                        this.LastAttackTime = world.TimeNow;
                        this.SendMessageToRange(world, this.NPCTemplate.StuckMessage);
                        break;
                    case NPCTemplate.BehaviourTypes.TeleportToAggro:
                        var originalX = this.MapX;
                        var originalY = this.MapY;

                        // Use PlaceCharacter to find the spot to tele to
                        this.Map.SetCharacter(null, this.MapX, this.MapY);
                        this.MapX = this.AggroTarget!.MapX;
                        this.MapY = this.AggroTarget.MapY;
                        this.Map.PlaceCharacter(this);

                        var teleportX = this.MapX;
                        var teleportY = this.MapY;

                        this.MapX = originalX;
                        this.MapY = originalY;
                        this.MoveTo(world, teleportX, teleportY);

                        // reset attack time so doesn't keep teleporting if it can't attack
                        this.LastAttackTime = world.TimeNow;
                        this.SendMessageToRange(world, this.NPCTemplate.StuckMessage);
                        break;
                }
            }

            // A script's OnAttackEvent can kill the target before calling in here, clearing aggro.
            if (this.AggroTarget is not Player aggro) return;
            // Try to attack main aggro first
            if (this.Map == aggro.Map &&
                Math.Abs(this.MapX - aggro.MapX) <= this.AttackRange &&
                Math.Abs(this.MapY - aggro.MapY) <= this.AttackRange)
            {
                Strike(aggro);
                this.AddAttackEvent(world);

                return;
            }

            foreach (var player in this.AggroTargetToValue.Keys)
            {
                if (player == aggro) continue;

                if (this.Map == player.Map &&
                    Math.Abs(this.MapX - player.MapX) <= this.AttackRange &&
                    Math.Abs(this.MapY - player.MapY) <= this.AttackRange)
                {
                    Strike(player);
                    this.AddAttackEvent(world);

                    return;
                }
            }

            this.AddAttackEvent(world);

            void Strike(ICharacter target)
            {
                if (attack is null) this.Attack(target, world);
                else attack(target);
            }
        }

        /**
         * AddAttackEvent, adds attack event if none exist
         *
         */
        public void AddAttackEvent(GameWorld world)
        {
            if (this.AttackEvent is not null) return;
            if (this.AggroTarget is null) return;
            if (this.AttackSpeed <= 0 || this.AttackRange <= 0) return;

            double snared = this.SnarePercent / 100.0;

            NPCAttackEvent ev = new NPCAttackEvent();
            ev.Ticks += (long)((this.AttackSpeed * (1 + snared)) * world.TimerFrequency);
            ev.NPC = this;

            this.AttackEvent = ev;

            world.EventHandler.AddEvent(ev);
        }

        /**
         * Attack, attack character
         *
         */
        public void Attack(ICharacter character, GameWorld world)
        {
            this.BreakInvisibility(world);

            double damage = this.MaxStats.Strength +
                            this.WeaponDamage +
                            this.Level +
                            (this.Level - character.Level);

            damage = this.MeleeBaseDamageByScript(character, damage, world);

            damage *= Utils.CritMultiplier(this.MaxStats.MeleeCrit, world.Random);
            damage = this.MitigateMelee(character, damage, world);

            List<Player> range = this.Map.GetPlayersInRange(this);

            string packet = P.Attack(this);
            foreach (var player in range)
            {
                world.Send(player, packet);
            }

            if (damage > 0)
            {
                character.Attacked(this, (long)damage, world);

                // A killing blow warps the player to their bind point, leaving Map null mid-load.
                if (character.Map == this.Map)
                {
                    character.OnMeleeHit(this, world);
                    this.OnMeleeAttack(character, world);
                }
            }
            else
            {
                packet = P.BattleTextMiss(character);
                foreach (var player in range)
                {
                    world.SendCharacterPacket(player, character, packet);
                }
            }

            if (character == this.AggroTarget) this.LastAttackTime = world.TimeNow;
        }

        public double MitigateMelee(ICharacter target, double damage, GameWorld world)
        {
            double maxac = world.Settings.MaxAC;
            double absorb = (1 - ((target.MaxStats.AC - this.ArmorPierce) * (double)target.Class.ACMultiplier) / maxac);

            damage *= (1 + (double)this.MaxStats.MeleeDamage);
            damage *= 1 - Utils.EffectiveDamageReduction(target.MaxStats.DamageReduction, world.Settings.DamageReductionSoftCap);
            damage *= absorb;
            damage -= (double)(target.MaxStats.AC * target.Class.ACMultiplier / 25);

            return damage;
        }

        private double MeleeBaseDamageByScript(ICharacter target, double damage, GameWorld world)
        {
            var script = this.Script;
            if (script is null) return damage;

            try
            {
                return script.Object.MeleeBaseDamage(this, target, damage, world);
            }
            catch (Exception e)
            {
                log.Error(e, "NPC MeleeBaseDamage {0} ({1}) Exception", this.Name, this.NPCTemplateID);
                return damage;
            }
        }

        /**
         * DropItems, drop items if any
         *
         */
        public void DropItems(Player player, GameWorld world)
        {
            foreach (var dropinfo in this.NPCTemplate.Drops!)
            {
                if (world.Random.Next(1, 1000000001) <= Utils.ExactProduct(
                    world.Settings.DropRateModifier, dropinfo.DropRate, 10000000))
                {
                    ItemSlot drop = new ItemSlot();
                    if (dropinfo.ItemTemplate.ID == world.Settings.GoldItemID)
                    {
                        Item? goldItem = world.ItemHandler.GetGold(world);
                        if (goldItem is null)
                        {
                            log.Error("npc {0}: gold drop skipped, gold items disabled", this.NPCTemplateID);
                            continue;
                        }
                        drop.Item = goldItem;
                    }
                    else
                    {
                        drop.Item = new Item();
                        if (!drop.Item.LoadFromTemplate(dropinfo.ItemTemplate)) continue;

                        world.ItemHandler.RollTitleAndSurname(drop.Item, world);

                        world.ItemHandler.AddAndAssignId(drop.Item, world);
                    }
                    drop.Stack = dropinfo.MaxStack > dropinfo.Stack
                        ? world.Random.Next(dropinfo.Stack, dropinfo.MaxStack + 1)
                        : dropinfo.Stack;

                    ItemTile tile = new ItemTile();
                    tile.ItemSlot = drop;
                    tile.X = this.MapX;
                    tile.Y = this.MapY;
                    if (player is Pet) tile.Owner = ((Pet)player).Owner;
                    else tile.Owner = player;
                    tile.PickupTime =
                        world.TimeNow + (world.Settings.ItemProtectedTime * world.TimerFrequency);
                    this.Map.PlaceItem(tile);

                    // tile can stack
                    ITile? tileResult = this.Map.GetTile(tile.X, tile.Y);
                    ItemTile? maptile = tileResult as ItemTile;
                    if (maptile is not null)
                    {
                        maptile.ItemSlot.Stack += drop.Stack;
                        maptile.Owner = tile.Owner;
                        maptile.PickupTime = tile.PickupTime;

                        world.SendToMap(this.Map, P.MakeObject(maptile));
                    }
                    else
                    {
                        this.Map.AddItem(tile, world);
                    }
                }
            }
        }

        public void AddBuff(Buff buff, GameWorld world)
        {
            bool wasInvisible = this.IsInvisible;
            var range = this.Map.GetPlayersInRange(this);

            foreach (var b in this.Buffs)
            {
                if (buff.SpellEffect.BuffDoesntStackOver.Contains(b.SpellEffect)) return;

                // already have that buff so renew the time cast
                if (buff.SpellEffect == b.SpellEffect ||
                    buff.SpellEffect.BuffStacksOver.Contains(b.SpellEffect))
                {
                    RenewBuff(b, buff, wasInvisible, range, world);

                    return;
                }
            }

            var packetBuilder = new StringBuilder();

            if (buff.SpellEffect.Duration > 0 && buff.SourceZone is null)
            {
                // else we don't have the buff. add it
                var ev = new BuffExpireEvent();
                ev.Ticks += buff.SpellEffect.Duration * world.TimerFrequency;
                ev.NPC = this;
                ev.Data = buff;

                world.EventHandler.AddEvent(ev);
                buff.BuffExpireEvent = ev;
            }

            if (buff.SpellEffect.EffectType == SpellEffect.EffectTypes.Tick ||
                buff.SpellEffect.EffectType == SpellEffect.EffectTypes.TickBuff ||
                buff.SpellEffect.EffectType == SpellEffect.EffectTypes.Viral ||
                buff.SpellEffect.EffectType == SpellEffect.EffectTypes.Root ||
                buff.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun)
            {
                // buff will expire before next tick
                if (buff.BuffExpireEvent is not null &&
                    buff.BuffExpireEvent.Ticks - world.TimeNow >
                    world.Settings.SpellEffectPeriod * world.TimerFrequency)
                {
                    var ev = new BuffTickEvent();
                    ev.Data = buff;
                    ev.NPC = this;
                    // H6: clamp to >= 1, a 0/negative period re-enqueues at now and spins EventHandler.Update
                    ev.Ticks += (long)(Math.Max(1.0, world.Settings.SpellEffectPeriod) * world.TimerFrequency);

                    world.EventHandler.AddEvent(ev);
                }
            }

            this.Buffs.Add(buff);
            this.AddToInvisCounters(buff.SpellEffect);

            // Add/remove stats
            this.MaxStats += buff.SpellEffect.Stats;

            try
            {
                buff.SpellEffect?.Script?.Object.OnBuffAdded(buff, world);
            }
            catch (Exception e)
            {
                var target = buff.Target;
                log.Error(e, "SpellEffect OnBuffAdded {0} ({1}) target {2} ({3}) Exception",
                    buff.SpellEffect.Name, buff.SpellEffect.ID, target.Name, target.LoginID);
            }

            if (buff.SpellEffect!.EffectType == SpellEffect.EffectTypes.Tick)
            {
                buff.SpellEffect.CastFormulaSpell(buff.Caster, buff.Target, world);
            }

            this.AddRegenEvent(world);

            packetBuilder.Append(P.VitalsPercentage(this));

            if (buff.SpellEffect.Animation != 0)
                packetBuilder.Append("\x1").Append(P.SpellPlayer(this.LoginID, buff.SpellEffect.Animation, buff.SpellEffect.AnimationFile));

            if (buff.SpellEffect.DoAttackAnimation)
                packetBuilder.Append("\x1").Append(P.Attack(this));

            if (wasInvisible != this.IsInvisible)
                packetBuilder.Append("\x1").Append(P.UpdateNPC(this));

            if (packetBuilder.Length > 0)
            {
                var packet = packetBuilder.ToString();

                foreach (var player in range)
                {
                    world.Send(player, packet);
                }
            }

            this.Particles.Refresh(world);
        }

        private void RenewBuff(Buff existingBuff, Buff newBuff, bool wasInvisible, List<Player> range, GameWorld world)
        {
            var packetBuilder = new StringBuilder();

            if (existingBuff.SpellEffect.EffectType != newBuff.SpellEffect.EffectType)
            {
                this.RemoveFromInvisCounters(existingBuff.SpellEffect);
                this.AddToInvisCounters(newBuff.SpellEffect);
            }

            // Add/remove stats - the old effect's stats leave, the new one's arrive,
            // exactly like Player.AddBuff's replacement branch. Without this, expiry
            // subtracts stats that were never added and MaxStats drifts below base.
            this.MaxStats -= existingBuff.SpellEffect.Stats;
            this.MaxStats += newBuff.SpellEffect.Stats;

            existingBuff.TimeCast = world.TimeNow;
            existingBuff.SpellEffect = newBuff.SpellEffect;
            existingBuff.Caster = newBuff.Caster;
            existingBuff.CasterMPAtCast = newBuff.CasterMPAtCast;

            if (newBuff.SpellEffect.Animation != 0)
            {
                packetBuilder.Append(P.SpellPlayer(this.LoginID, newBuff.SpellEffect.Animation, newBuff.SpellEffect.AnimationFile));

                if (newBuff.SpellEffect.DoAttackAnimation)
                    packetBuilder.Append("\x1").Append(P.Attack(this));
            }

            if (wasInvisible != this.IsInvisible)
            {
                if (packetBuilder.Length > 0)
                    packetBuilder.Append("\x1");
                packetBuilder.Append(P.UpdateNPC(this));
            }

            if (packetBuilder.Length > 0)
            {
                var packet = packetBuilder.ToString();

                foreach (var player in range)
                {
                    world.Send(player, packet);
                }
            }

            this.Particles.Refresh(world);
        }

        public void BreakInvisibility(GameWorld world)
        {
            if (!this.IsInvisible) return;

            var toRemove = this.Buffs
                .Where(b => b.SpellEffect.EffectType == SpellEffect.EffectTypes.Invisible)
                .ToList();

            foreach (var buff in toRemove)
            {
                this.RemoveBuff(buff, world);
            }
        }

        public void RemoveBuff(Buff buff, GameWorld world)
        {
            bool wasInvisible = this.IsInvisible;

            // Only decrement when the buff was actually on the list - a double-remove
            // must not drive the counters negative.
            if (this.Buffs.Remove(buff)) this.RemoveFromInvisCounters(buff.SpellEffect);

            if (buff.BuffExpireEvent is not null)
            {
                world.EventHandler.RemoveEvent(buff.BuffExpireEvent);
                buff.BuffExpireEvent = null;
            }

            // Add/remove stats
            this.MaxStats -= buff.SpellEffect.Stats;

            try
            {
                buff.SpellEffect?.Script?.Object.OnBuffRemoved(buff, world);
            }
            catch (Exception e)
            {
                log.Error(e, "SpellEffect OnBuffRemoved {0} ({1}) target {2} ({3}) Exception",
                    buff.SpellEffect.Name, buff.SpellEffect.ID, buff.Target?.Name, buff.Target?.LoginID);
            }

            var packetBuilder = new StringBuilder();

            this.AddRegenEvent(world);

            if (this.State == States.Alive)
            {
                var range = this.Map.GetPlayersInRange(this);

                packetBuilder.Append(P.VitalsPercentage(this));

                if (wasInvisible != this.IsInvisible)
                    packetBuilder.Append("\x1").Append(P.UpdateNPC(this));

                if (packetBuilder.Length > 0)
                {
                    var packet = packetBuilder.ToString();

                    foreach (var player in range)
                    {
                        world.Send(player, packet);
                    }
                }
            }

            this.Particles.Refresh(world);
        }

        /**
        * OnMeleeHit, when hit by melee cast any reaction spells
        *
        */
        public void OnMeleeHit(ICharacter hitter, GameWorld world)
        {
            foreach (var b in this.Buffs)
            {
                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.OnMeleeHit)
                {
                    SpellEffect? spell = b.SpellEffect.OnMeleeHitSpell;
                    if (spell is not null && world.Random.Next(1, 10001) <= Utils.ExactProduct(b.SpellEffect.OnMeleeHitSpellChance, 100))
                        spell.Cast(this, hitter, world);
                }
            }
        }

        /**
         * OnMeleeAttack, casts melee attack spells when we hit something
         *
         */
        public void OnMeleeAttack(ICharacter hit, GameWorld world)
        {
            foreach (var b in this.Buffs)
            {
                if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.OnAttack)
                {
                    SpellEffect? spell = b.SpellEffect.OnMeleeAttackSpell;
                    if (spell is not null && world.Random.Next(1, 10001) <= Utils.ExactProduct(b.SpellEffect.OnMeleeAttackSpellChance, 100))
                        spell.Cast(this, hit, world);
                }
            }
        }


        /**
         * OpenVendorWindow, opens vendor window with player if needed
         *
         */
        public void OpenVendorWindow(Player player, GameWorld world, NPCVendorSection? section = null)
        {
            foreach (var window in player.Windows)
            {
                if (window.Type == Window.WindowTypes.Vendor && window.NPC == this)
                {
                    window.VendorSlots = section?.Slots;
                    window.Refresh(player, world);
                    return;
                }
            }

            Window w = new Window();
            w.Type = Window.WindowTypes.Vendor;
            w.Title = section?.Name ?? "Welcome to my shop!";
            w.Buttons = "0,1,0,0,0";
            w.NPC = this;
            w.VendorSlots = section?.Slots;

            player.Windows.Add(w);

            w.Create(player, world);
        }

        // Plain (unsectioned) stock is listed first as "General" when a vendor also has sections.
        public void OpenVendor(Player player, GameWorld world)
        {
            if (this.VendorSections is not { Count: > 0 } sections)
            {
                this.OpenVendorWindow(player, world);
                return;
            }

            var choices = new List<NPCVendorSection?>();
            if (this.VendorItems is not null) choices.Add(null);
            choices.AddRange(sections);
            var lines = choices.Select(c => c?.Name ?? "General").ToList();
            _ = new OptionListWindow(player, world, this.Name, lines,
                (index, p, w) => this.OpenVendorWindow(p, w, choices[index]), this);
        }

        /**
         * CloseVendorWindow, removes vendor window from players info
         *
         */
        public void CloseVendorWindow(Window window, Player player, GameWorld world)
        {
            player.Windows.Remove(window);

        }
    }
}
