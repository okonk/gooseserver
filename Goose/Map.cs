using System.Diagnostics;
using System.Text;
using Goose.Scripting;

namespace Goose
{
    /**
     * Map, holds map information/methods
     *
     */
    public class Map
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        // Viewing ranges: the Godot client (1280x720, 32px tiles) sees 20 tiles out
        // left/right and ~11 up/down, so these must exceed that or objects pop in.
        public static int RANGE_X = 24;
        public static int RANGE_Y = 16;

        /**
         * map_id
         *
         */
        public int ID { get; set; }
        /**
         * map_name
         *
         */
        public string Name { get; set; } = null!;
        public string FileName { get; set; } = null!;
        /**
         * map_x
         *
         */
        public int Width { get; set; }
        /**
         * map_y
         *
         */
        public int Height { get; set; }

        public int MinLevel { get; set; }
        public int MaxLevel { get; set; }
        public long MinExperience { get; set; }
        public long MaxExperience { get; set; }

        public bool CanPVP { get; set; }
        public bool CanChat { get; set; }
        public bool CanAuction { get; set; }
        public bool CanShout { get; set; }
        public bool CanCast { get; set; }
        public bool CanBind { get; set; }
        public bool CanUseItems { get; set; }
        public bool CanSpawnPets { get; set; }
        public bool Muted { get; set; }

        public Script<IMapScript>? Script { get; set; }

        public string ScriptParams { get; set; } = null!;

        public object? ScriptStore { get; set; }

        public GroundZones GroundZones { get; }
        public TileParticles TileParticles { get; }

        // Field block: when adding a field to Map, mirror it in CloneAs below or clones
        // will silently diverge from the maps they were copied from.
        public ICharacter?[] characters = null!;
        public ITile?[] tiles = null!;
        public LightingConfig Lighting { get; set; } = LightingConfig.None;
        public WeatherDistribution Weather { get; set; } = new();
        public MapAmbience Ambience { get; internal set; } = new(LightingConfig.None, new WeatherDistribution(), Random.Shared, Stopwatch.GetTimestamp());
        public IReadOnlyList<string> LightGroups { get; set; } = [];
        readonly Dictionary<string, bool> lightGroupStates = new();
        List<Player> players;
        List<int> requiredItems;
        List<NPC> npcs;
        List<ItemTile> items;

        /**
         * Players, returns player list
         *
         */
        public List<Player> Players
        {
            get => this.players;
        }

        /**
         * Constructor
         *
         */
        public Map()
        {
            this.players = [];
            this.requiredItems = [];
            this.npcs = [];
            this.items = [];
            this.GroundZones = new GroundZones(this);
            this.TileParticles = new TileParticles(this);
        }

        /// <summary>Item template ids a player must carry to enter. Read-only - use
        /// AddRequiredItem to populate.</summary>
        public IReadOnlyList<int> RequiredItems { get => this.requiredItems; }

        /// <summary>Lowest item-family dimension accepted for RequiredItems; 0 keeps the exact-template gate.
        /// Runtime metadata set by dimension map generation, never persisted.</summary>
        public int RequiredItemMinimumDimension { get; set; }

        public void AddRequiredItem(int itemTemplateId)
        {
            this.requiredItems.Add(itemTemplateId);
        }

        /// <summary>Copies this map as a new map at another id. Every setting comes across,
        /// including the private requiredItems list, which is why this lives here and not in a
        /// script. The clone gets its own occupancy state - characters, players, npcs, items -
        /// which is what keeps two copies of the same map independent.
        ///
        /// tiles is a shallow copy: the tile objects are shared. BlockedTile is a stateless
        /// marker; WarpTile is expected to be replaced by the caller if it should point somewhere
        /// else; ItemTile only ever appears at runtime, after loading.
        ///
        /// Deliberately not LoadData: that re-parses the .map file and issues two SQL queries
        /// keyed on the new id (Map.cs:466-520), which match no rows for a clone.</summary>
        public Map CloneAs(int id, string name)
        {
            var clone = new Map
            {
                ID = id,
                Name = name,
                FileName = this.FileName,
                Width = this.Width,
                Height = this.Height,
                MinLevel = this.MinLevel,
                MaxLevel = this.MaxLevel,
                MinExperience = this.MinExperience,
                MaxExperience = this.MaxExperience,
                CanPVP = this.CanPVP,
                CanChat = this.CanChat,
                CanAuction = this.CanAuction,
                CanShout = this.CanShout,
                CanCast = this.CanCast,
                CanBind = this.CanBind,
                CanUseItems = this.CanUseItems,
                CanSpawnPets = this.CanSpawnPets,
                Muted = this.Muted,
                RequiredItemMinimumDimension = this.RequiredItemMinimumDimension,
                Lighting = this.Lighting,
                Weather = this.Weather,
                Ambience = this.Ambience.CloneForNewMap(Stopwatch.GetTimestamp()),
                LightGroups = this.LightGroups,
                Script = this.Script,
                ScriptParams = this.ScriptParams,
                tiles = (ITile?[])this.tiles.Clone(),
                characters = new ICharacter[this.characters.Length],
            };

            clone.requiredItems.AddRange(this.requiredItems);
            return clone;
        }

        public static bool InRange(ICharacter a, ICharacter b)
        {
            return (a.Map.ID == b.Map.ID &&
                Math.Abs(a.MapX - b.MapX) < RANGE_X &&
                Math.Abs(a.MapY - b.MapY) < RANGE_Y);
        }

        public static bool CanSeeCharacter(Player viewer, ICharacter character, bool requireRange = false)
        {
            if (viewer == character) return true;
            if (character is Player player && player.IsGMInvisible) return false;
            if (!requireRange) return true;
            int viewerMapId = viewer.Map?.ID ?? viewer.MapID;
            int characterMapId = character.Map?.ID ?? character.MapID;
            return viewerMapId == characterMapId &&
                Math.Abs(viewer.MapX - character.MapX) < RANGE_X &&
                Math.Abs(viewer.MapY - character.MapY) < RANGE_Y;
        }

        /**
         * GetPlayersInRange, returns all players that the character can see
         *
         */
        public List<Player> GetPlayersInRange(ICharacter character)
        {
            List<Player> range = (from p in this.players
                                  where Math.Abs(p.MapX - character.MapX) < RANGE_X &&
                                        Math.Abs(p.MapY - character.MapY) < RANGE_Y &&
                                        p != character
                                  select p).ToList<Player>();
            return range;
        }

        public IReadOnlyList<Player> GetPlayersWhoCanSee(ICharacter target, bool includeSelf = false)
        {
            var viewers = new List<Player>();
            if (includeSelf && target is Player player && CanSeeCharacter(player, target)) viewers.Add(player);
            viewers.AddRange(this.GetPlayersInRange(target).Where(p => CanSeeCharacter(p, target)));
            return viewers;
        }

        /**
         * GetNPCsInRange, returns all npcs that the character can see
         *
         */
        public List<NPC> GetNPCsInRange(ICharacter character)
        {
            List<NPC> range = (from p in this.npcs
                               where Math.Abs(p.MapX - character.MapX) < RANGE_X &&
                                     Math.Abs(p.MapY - character.MapY) < RANGE_Y &&
                                     p != character &&
                                     p.State == NPC.States.Alive &&
                                     !p.Hidden
                               select p).ToList<NPC>();
            return range;
        }

        /**
         * AddPlayer, adds player to players list
         *
         */
        public void AddPlayer(Player player, GameWorld world)
        {
            this.players.Add(player);
            this.GroundZones.RecheckBuffs(player, world);
            this.GroundZones.SendAll(player, world);
            this.TileParticles.SendAll(player, world);

            try
            {
                this.Script?.Object.OnPlayerEntered(this, player, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnPlayerEntered {0} ({1}) player {2} ({3}) Exception", this.Name, this.ID, player.Name, player.LoginID);
            }
        }

        /**
         * RemovePlayer, removes player from players list
         *
         */
        public void RemovePlayer(Player player, GameWorld world)
        {
            this.players.Remove(player);
            this.GroundZones.RecheckBuffs(player, world);

            try
            {
                this.Script?.Object.OnPlayerLeft(this, player, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnPlayerLeft {0} ({1}) player {2} ({3}) Exception", this.Name, this.ID, player.Name, player.LoginID);
            }
        }

        /**
         * AddNPC, adds npc to npcs list
         *
         */
        public void AddNPC(NPC npc)
        {
            this.npcs.Add(npc);
        }

        /**
         * RemoveNPC, removes npc from npcs list
         *
         */
        public void RemoveNPC(NPC npc)
        {
            this.npcs.Remove(npc);
        }

        /**
         * AddItem, adds item to items list
         * adds item to tiles array
         *
         * Updates everyone in the map about the item
         *
         */
        public void AddItem(ItemTile item, GameWorld world)
        {
            this.items.Add(item);
            this.tiles[item.Y * this.Width + item.X] = item;
            this.warpTiles = null;

            item.DroppedTime = world.TimeNow;

            world.SendToMap(this, P.MakeObject(item));
        }

        /**
         * RemoveItem, removes item from items list
         * removes item from tiles array
         *
         * Updates everyone in the map about the item
         *
         */
        public void RemoveItem(ItemTile item, GameWorld world)
        {
            this.items.Remove(item);
            this.tiles[item.Y * this.Width + item.X] = null;
            this.warpTiles = null;

            world.SendToMap(this, P.EraseObject(item));
        }

        /**
         * CanMoveTo, checks if character can move to x, y
         *
         */
        public bool CanMoveTo(ICharacter character, int x, int y)
        {
            // invalid coordinates
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return false;

            if ((Math.Abs(character.MapX - x) == 1 && Math.Abs(character.MapY - y) == 0) ||
                (Math.Abs(character.MapX - x) == 0 && Math.Abs(character.MapY - y) == 1))
            {
                ITile? tile = this.tiles[y * this.Width + x];
                if (tile is not null)
                {
                    if (tile is WarpTile)
                    {
                        if (character is Pet) return false;
                        else if (character is Player) return true;
                        else return false;
                    }
                }

                return !this.IsTileBlocked(character, x, y);
            }

            return false;
        }

        /**
         * PlacePlayer, places a character on the map
         *
         * This method checks if the players current coordinates are valid and not blocked
         * if they're blocked it moves the player until they can be placed
         *
         */
        public void PlaceCharacter(ICharacter character)
        {
            // radius at which we're searching
            int r = 0;
            // set origin
            int ox = character.MapX;
            int oy = character.MapY;

            // this loop is for increasing radius until we find a good tile
            while (true)
            {
                // searches the radius around origin
                for (int y = oy - r; y < oy + r + 1; y++)
                {
                    // within map bounds
                    if (y > 0 && y <= this.Height)
                    {
                        // searches the radius around origin
                        for (int x = ox - r; x < ox + r + 1; x++)
                        {
                            // within map bounds
                            if (x > 0 && x <= this.Width)
                            {
                                // if x or y is at the radius we're searching
                                // so we don't search already searched tiles
                                if ((y == oy - r || y == oy + r) || (x == ox - r || x == ox + r))
                                {
                                    if (!this.IsTileBlocked(character, x, y))
                                    {
                                        character.MapX = x;
                                        character.MapY = y;

                                        return;
                                    }
                                }
                            }
                        }
                    }
                }
                r++;
            }
        }

        /**
         * PlaceItem, places an item on the map
         *
         * This method checks if the items current coordinates are valid and not blocked
         * if they're blocked it moves the item until it can be placed
         *
         * returns true if could place item
         *
         */
        public bool PlaceItem(ItemTile item)
        {
            // radius at which we're searching
            int r = 0;
            // set origin
            int ox = item.X;
            int oy = item.Y;

            // this loop is for increasing radius until we find a good tile
            while (true)
            {
                // searches the radius around origin
                for (int y = oy - r; y < oy + r + 1; y++)
                {
                    // within map bounds
                    if (y > 0 && y <= this.Height)
                    {
                        // searches the radius around origin
                        for (int x = ox - r; x < ox + r + 1; x++)
                        {
                            // within map bounds
                            if (x > 0 && x <= this.Width)
                            {
                                // if x or y is at the radius we're searching
                                // so we don't search already searched tiles
                                if ((y == oy - r || y == oy + r) || (x == ox - r || x == ox + r))
                                {
                                    ITile? tile = this.GetTile(x, y);
                                    if (tile is null)
                                    {
                                        item.X = x;
                                        item.Y = y;

                                        return true;
                                    }
                                    else if (tile is ItemTile)
                                    {
                                        if (((ItemTile)tile).ItemSlot.CanStack(item.ItemSlot))
                                        {
                                            item.X = x;
                                            item.Y = y;

                                            return true;
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
                r++;
            }
        }

        /**
         * IsTileBlocked, checks if the tile at x,y is blocked
         *
         * Blocked either by another character or warp/unwalkable tiles
         *
         */
        public bool IsTileBlocked(ICharacter ignore, int x, int y)
        {
            // invalid coordinates
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return true;

            Player? ignorePlayer = ignore as Player;
            bool isgm = (ignorePlayer is not null && ignorePlayer.Access == Player.AccessStatus.GameMaster);

            ITile? tile = this.tiles[y * this.Width + x];
            if (tile is not null)
            {
                if (tile is WarpTile)
                {
                    return true;
                }
                if (tile is BlockedTile)
                {
                    return !isgm;
                }
            }

            ICharacter? character = this.GetCharacterAt(x, y);
            if (character is null || character == ignore || (isgm && ignorePlayer!.IsGMInvisible)) return false;

            return true;
        }

        public bool IsTileStaticBlocked(int x, int y)
        {
            if (x < 1 || x > this.Width || y < 1 || y > this.Height) return true;
            ITile? tile = this.tiles[y * this.Width + x];
            return tile is BlockedTile or WarpTile;
        }

        private long[]? reachStamp;
        private int[]? reachQueue;
        private long reachStampCounter;

        private long[]? pathStamp;
        private int[]? pathCameFrom;
        private int[]? pathGScore;
        private long pathStampCounter;

        // Runs on the game thread only; scratch buffers are not thread-safe.
        public bool CanReachTile(int fromX, int fromY, int targetX, int targetY, int radius)
        {
            if (fromX < 1 || fromX > this.Width || fromY < 1 || fromY > this.Height) return false;

            // Clipped to the aggro-hold box so "reachable" means reachable while the NPC can still hold aggro.
            int minX = Math.Max(1, fromX - (RANGE_X - 1));
            int maxX = Math.Min(this.Width, fromX + (RANGE_X - 1));
            int minY = Math.Max(1, fromY - (RANGE_Y - 1));
            int maxY = Math.Min(this.Height, fromY + (RANGE_Y - 1));

            int boxWidth = maxX - minX + 1;
            int boxHeight = maxY - minY + 1;
            int boxSize = boxWidth * boxHeight;

            if (this.reachStamp is null || this.reachStamp.Length < boxSize)
            {
                this.reachStamp = new long[boxSize];
                this.reachQueue = new int[boxSize];
            }

            long stamp = ++this.reachStampCounter;
            int head = 0;
            int tail = 0;

            int idx = (fromX - minX) + (fromY - minY) * boxWidth;
            this.reachStamp![idx] = stamp;
            this.reachQueue![tail++] = idx;

            while (head < tail)
            {
                idx = this.reachQueue[head++];
                int x = minX + idx % boxWidth;
                int y = minY + idx / boxWidth;

                if (Math.Max(Math.Abs(x - targetX), Math.Abs(y - targetY)) <= radius) return true;

                if (x > minX && this.reachStamp[idx - 1] != stamp && !this.IsTileStaticBlocked(x - 1, y))
                {
                    this.reachStamp[idx - 1] = stamp;
                    this.reachQueue[tail++] = idx - 1;
                }
                if (x < maxX && this.reachStamp[idx + 1] != stamp && !this.IsTileStaticBlocked(x + 1, y))
                {
                    this.reachStamp[idx + 1] = stamp;
                    this.reachQueue[tail++] = idx + 1;
                }
                if (y > minY && this.reachStamp[idx - boxWidth] != stamp && !this.IsTileStaticBlocked(x, y - 1))
                {
                    this.reachStamp[idx - boxWidth] = stamp;
                    this.reachQueue[tail++] = idx - boxWidth;
                }
                if (y < maxY && this.reachStamp[idx + boxWidth] != stamp && !this.IsTileStaticBlocked(x, y + 1))
                {
                    this.reachStamp[idx + boxWidth] = stamp;
                    this.reachQueue[tail++] = idx + boxWidth;
                }
            }

            return false;
        }

        // Runs on the game thread only; scratch buffers are not thread-safe.
        public List<(int X, int Y)>? FindPath(int fromX, int fromY, int toX, int toY,
            Func<int, int, bool>? isBlocked = null, int maxExpanded = 20000)
        {
            if (fromX < 1 || fromX > this.Width || fromY < 1 || fromY > this.Height) return null;
            if (toX < 1 || toX > this.Width || toY < 1 || toY > this.Height) return null;
            if (this.IsTileStaticBlocked(toX, toY)) return null;
            if (fromX == toX && fromY == toY) return new List<(int, int)>();

            int stride = this.Width + 1;
            if (this.pathStamp is null || this.pathCameFrom is null || this.pathGScore is null
                || this.pathStamp.Length < (this.Width + 1) * (this.Height + 1))
            {
                int size = (this.Width + 1) * (this.Height + 1);
                this.pathStamp = new long[size];
                this.pathCameFrom = new int[size];
                this.pathGScore = new int[size];
            }

            long stamp = ++this.pathStampCounter;
            int fromIdx = fromY * stride + fromX;
            int toIdx = toY * stride + toX;

            var open = new PriorityQueue<int, (int f, int h, int seq)>();
            int seq = 0;
            int h0 = Math.Abs(fromX - toX) + Math.Abs(fromY - toY);
            this.pathStamp[fromIdx] = stamp;
            this.pathGScore[fromIdx] = 0;
            open.Enqueue(fromIdx, (h0, h0, seq++));

            void Visit(int nIdx, int parentIdx, int ng)
            {
                if (this.pathStamp[nIdx] == stamp)
                {
                    if (ng >= this.pathGScore[nIdx]) return;
                }
                else
                {
                    int bx = nIdx % stride;
                    int by = nIdx / stride;
                    if (this.IsTileStaticBlocked(bx, by)) return;
                    if (nIdx != toIdx && isBlocked?.Invoke(bx, by) == true) return;
                    this.pathStamp[nIdx] = stamp;
                }

                int nx = nIdx % stride;
                int ny = nIdx / stride;
                int nh = Math.Abs(nx - toX) + Math.Abs(ny - toY);
                this.pathGScore[nIdx] = ng;
                this.pathCameFrom[nIdx] = parentIdx;
                open.Enqueue(nIdx, (ng + nh, nh, seq++));
            }

            int expanded = 0;
            while (open.Count > 0)
            {
                if (expanded >= maxExpanded) return null;

                if (!open.TryDequeue(out int idx, out (int f, int h, int s) priority)) break;
                if (priority.f != this.pathGScore[idx] + priority.h) continue;

                int x = idx % stride;
                int y = idx / stride;

                if (idx == toIdx)
                {
                    var path = new List<(int X, int Y)>();
                    int cur = idx;
                    while (cur != fromIdx)
                    {
                        path.Add((cur % stride, cur / stride));
                        cur = this.pathCameFrom[cur];
                    }
                    path.Reverse();
                    return path;
                }

                expanded++;
                int g = this.pathGScore[idx] + 1;

                if (x > 1) Visit(idx - 1, idx, g);
                if (x < this.Width) Visit(idx + 1, idx, g);
                if (y > 1) Visit(idx - stride, idx, g);
                if (y < this.Height) Visit(idx + stride, idx, g);
            }

            return null;
        }

        public static Action<BinaryReader, Map, GameWorld> IllutiaMapLoader = (mapReader, map, world) =>
        {
            var version = mapReader.ReadInt16();
            var editorVersion = mapReader.ReadInt16();
            map.Width = mapReader.ReadInt32();
            map.Height = mapReader.ReadInt32();

            map.characters = new ICharacter[(map.Width + 1) * (map.Height + 1)];
            map.tiles = new ITile[(map.Width + 1) * (map.Height + 1)];

            for (int y = 1; y <= map.Height; y++)
            {
                for (int x = 1; x <= map.Width; x++)
                {
                    var flags = mapReader.ReadInt32();

                    for (int k = 0; k < 5; k++)
                    {
                        var graphic = mapReader.ReadInt32();
                        var sheet = mapReader.ReadInt16();

                        try
                        {
                            map.Script?.Object.OnLoadTile(map, x, y, k, graphic, sheet, flags, world);
                        }
                        catch (Exception e)
                        {
                            log.Error(e, "Map OnLoadTile {0} ({1}) at {2},{3} layer {4} Exception",
                                map.Name, map.ID, x, y, k);
                        }
                    }

                    if ((flags & 2) > 0)
                    {
                        BlockedTile blocked = new BlockedTile();
                        map.tiles[y * map.Width + x] = blocked;
                    }
                }
            }

            var stream = mapReader.BaseStream;
            byte[] trailer = mapReader.ReadBytes((int)Math.Max(0, stream.Length - stream.Position));
            try
            {
                map.LightGroups = Goose.Lighting.MapSectionReader.ReadLightGroups(trailer);
            }
            catch (InvalidDataException e)
            {
                log.Error(e, "Map {0} ({1}): bad map sections; light groups ignored", map.Name, map.ID);
            }
        };

        public IReadOnlyDictionary<string, bool> LightGroupStates => this.lightGroupStates;

        public void SetLightGroup(string name, bool on, GameWorld world)
        {
            if (!this.LightGroups.Contains(name))
            {
                log.Warn("Map {0} ({1}): SetLightGroup on unknown group '{2}'", this.Name, this.ID, name);
            }

            this.lightGroupStates[name] = on;
            world.SendToMap(this, P.LightGroup(name, on));
        }

        public bool IsNight(GameWorld world) => this.Ambience.IsNight(world.TimeNow);

        public double? HourOfDay(GameWorld world) => this.Ambience.HourOfDay(world.TimeNow);

        public void OnHourChanged(int hour, GameWorld world)
        {
            foreach (var npc in this.npcs.ToList())
                npc.UpdateActiveTime(world);

            try
            {
                this.Script?.Object.OnHourChanged(this, hour, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnHourChanged {0} ({1}) Exception", this.Name, this.ID);
            }

            foreach (var script in world.ScriptHandler.GetGlobalScripts())
            {
                try
                {
                    script.Object.OnHourChanged(this, hour, world);
                }
                catch (Exception e)
                {
                    log.Error(e, "Global OnHourChanged {0} map {1} ({2}) Exception", script.FilePath, this.Name, this.ID);
                }
            }
        }

        public static Action<BinaryReader, Map, GameWorld> AsperetaMapLoader = (mapReader, map, world) =>
        {
            var version = mapReader.ReadInt16();
            var editorVersion = mapReader.ReadInt16();
            map.Width = 100;
            map.Height = 100;

            map.characters = new ICharacter[(map.Width + 1) * (map.Height + 1)];
            map.tiles = new ITile[(map.Width + 1) * (map.Height + 1)];

            for (int y = 1; y <= map.Height; y++)
            {
                for (int x = 1; x <= map.Width; x++)
                {
                    byte flags = mapReader.ReadByte();

                    for (int k = 0; k < 4; k++)
                    {
                        var graphic = mapReader.ReadInt32();
                        short sheet = 0;

                        try
                        {
                            map.Script?.Object.OnLoadTile(map, x, y, k, graphic, sheet, flags, world);
                        }
                        catch (Exception e)
                        {
                            log.Error(e, "Map OnLoadTile {0} ({1}) at {2},{3} layer {4} Exception",
                                map.Name, map.ID, x, y, k);
                        }
                    }

                    if ((flags & 1) > 0)
                    {
                        BlockedTile blocked = new BlockedTile();
                        map.tiles[y * map.Width + x] = blocked;
                    }
                }
            }
        };

        /**
         * LoadData, loads warp/blocked tiles, required items
         *
         */
        public void LoadData(GameWorld world)
        {
            this.warpTiles = null;

            try
            {
                this.Script?.Object.OnLoad(this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnLoad {0} ({1}) Exception", this.Name, this.ID);
            }

            using (var fileStream = File.Open(world.Settings.DataPathAbsolute + "/Maps/" + FileName, FileMode.Open, FileAccess.Read))
            using (var mapReader = new BinaryReader(fileStream))
            {
                if (world.Settings.ServerType == "Illutia")
                    IllutiaMapLoader(mapReader, this, world);
                else
                    AsperetaMapLoader(mapReader, this, world);
            }

            int mapId = this.ID;
            world.Database.Execute(conn =>
            {
                using (var command = conn.CreateCommand())
                {
                    command.CommandText = "SELECT * FROM warptiles WHERE map_id=" + mapId;
                    using var reader = command.ExecuteReader();

                    while (reader.Read())
                    {
                        int warpId = reader.GetInt32("warp_id");
                        int x = reader.GetInt32("map_x");
                        int y = reader.GetInt32("map_y");

                        Map? warpMap = world.MapHandler.GetMap(warpId);
                        if (warpMap is null)
                        {
                            log.Error("map {0}: warp tile at ({1},{2}) references unknown map {3}; tile skipped",
                                mapId, x, y, warpId);
                            continue;
                        }

                        WarpTile warp = new WarpTile();
                        warp.WarpMap = warpMap;
                        warp.WarpX = reader.GetInt32("warp_x");
                        warp.WarpY = reader.GetInt32("warp_y");

                        this.tiles[y * this.Width + x] = warp;
                    }
                }

                using (var command = conn.CreateCommand())
                {
                    command.CommandText = "SELECT * FROM map_required_items WHERE map_id=" + mapId;
                    using var reader = command.ExecuteReader();

                    while (reader.Read())
                    {
                        this.AddRequiredItem(reader.GetInt32("item_template_id"));
                    }
                }
            });

            try
            {
                this.Script?.Object.OnFinishedLoad(this, world);
            }
            catch (Exception e)
            {
                log.Error(e, "Map OnFinishedLoad {0} ({1}) Exception", this.Name, this.ID);
            }

            this.warpTiles = null;
        }

        // All runtime writes to tiles (SetTile, AddItem, RemoveItem) invalidate this cache; game thread only.
        // Deliberately outside the CloneAs field block: derived state, clones build their own.
        private List<WarpTileEntry>? warpTiles;

        public IReadOnlyList<WarpTileEntry> GetWarpTiles()
        {
            if (this.warpTiles is not null) return this.warpTiles;

            var list = new List<WarpTileEntry>();
            for (int y = 1; y <= this.Height; y++)
            {
                for (int x = 1; x <= this.Width; x++)
                {
                    if (this.tiles[y * this.Width + x] is WarpTile warp)
                    {
                        list.Add(new WarpTileEntry(x, y, warp));
                    }
                }
            }
            this.warpTiles = list;
            return list;
        }

        /**
         * GetTile, returns the tile at x, y
         *
         */
        public ITile? GetTile(int x, int y)
        {
            // invalid coordinates
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return null;

            return this.tiles[y * this.Width + x];
        }

        public void SetTile(int x, int y, ITile tile)
        {
            // invalid coordinates
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return;

            this.tiles[y * this.Width + x] = tile;
            this.warpTiles = null;
        }

        /**
         * PlayerCanJoin, checks if player meets requirements to join map
         *
         */
        public bool PlayerCanJoin(Player player, GameWorld world)
        {
            if (player.HasPrivilege(AccessPrivilege.IgnoreMapRequirements)) return true;

            string? refusal = null;
            try
            {
                refusal = this.Script?.Object.CanPlayerJoin(this, player, world);
            }
            catch (Exception e)
            {
                // Fail CLOSED. This is an access-control gate, not a cosmetic hook: a broken gate
                // script must refuse rather than admit. The player gets a generic message; the
                // detail goes to the log, where someone can act on it.
                log.Error(e, "Map CanPlayerJoin {0} Exception", this.Name);
                refusal = "You cannot enter this map right now.";
            }
            if (refusal is not null)
            {
                world.Send(player, "$7" + refusal);
                return false;
            }

            if (this.MinLevel != 0 && player.Level < this.MinLevel)
            {
                world.Send(player, $"$7You must be at least level {this.MinLevel} to enter this map.");
                return false;
            }
            if (this.MaxLevel != 0 && player.Level > this.MaxLevel)
            {
                world.Send(player, $"$7You must be at most level {this.MaxLevel} to enter this map.");
                return false;
            }
            if ((this.MinExperience != 0) &&
                (player.Experience + player.ExperienceSold < this.MinExperience))
            {
                world.Send(player, $"$7You must have at least {Utils.FormatNumber(this.MinExperience)} experience to enter this map.");
                return false;
            }
            if ((this.MaxExperience != 0) &&
                (player.Experience + player.ExperienceSold > this.MaxExperience))
            {
                world.Send(player, $"$7You must have at most {Utils.FormatNumber(this.MaxExperience)} experience to enter this map.");
                return false;
            }

            foreach (int id in this.requiredItems)
            {
                bool hasKey = this.RequiredItemMinimumDimension == 0
                    ? player.HasItem(id)
                    : player.Inventory.HasItemFamily(id, this.RequiredItemMinimumDimension);
                if (!hasKey)
                {
                    world.Send(player, $"$7You need '{world.ItemHandler.GetTemplate(id)?.Name ?? "<unknown item>"}' to enter this map.");
                    return false;
                }
            }

            return true;
        }

        /**
         * Items, returns items list
         *
         */
        public List<ItemTile> Items { get => this.items; }

        /**
         * GetCharacterAt, gets character at x,y
         *
         */
        public ICharacter? GetCharacterAt(int x, int y)
        {
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return null;

            return this.characters[y * this.Width + x]!;
        }

        /**
         * Set Character at x,y to character
         */
        public void SetCharacter(ICharacter? character, int x, int y)
        {
            if (x < 1 || x >= this.Width + 1 || y < 1 || y >= this.Height + 1) return;

            this.characters[y * this.Width + x] = character;
        }

        /**
         * NPCs, returns npcs list
         *
         */
        public List<NPC> NPCs { get => this.npcs; }
    }
}
