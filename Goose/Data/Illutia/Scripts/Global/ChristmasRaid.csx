#load "Christmas/ChristmasConfig.csx"
#load "Christmas/RaidTiles.csx"
#load "Christmas/GoblinMagic.csx"
#load "Christmas/HallDoors.csx"
#load "Christmas/TownShelter.csx"
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Goose;
using Goose.Commands;
using Goose.Scripting;

public enum RaidRole { Raider, Torchbearer, Shaman, Snatcher, Captain, Tree }

public enum SnatchPhase { Approach, Looting, Fleeing }

public sealed class RaidMob
{
    public NPC Npc { get; init; } = null!;
    public RaidRole Role { get; init; }
    public HouseRaid? House { get; init; }
    public int LastX { get; set; }
    public int LastY { get; set; }
    public long LastMovedAt { get; set; }
    public long NextBlinkAt { get; set; }
    public long NextAttackAt { get; set; }
    public long NextHealAt { get; set; }
    public long StrayingSince { get; set; }
    public long BlockedSince { get; set; }
    public long NextScreamAt { get; set; }
    public long EmpoweredUntil { get; set; }
    public long NextZoneAt { get; set; }
    public long NextPulseAt { get; set; }
    public (int X, int Y)? PatrolSpot { get; set; }
    public long PatrolPickedAt { get; set; }
    public long PatrolWaitUntil { get; set; }
}

public sealed class HouseRaid
{
    public int Index { get; init; }
    public RaidHouse House { get; init; } = null!;
    public int Wave { get; init; }
    public RaidMob Snatcher { get; set; } = null!;
    public List<RaidMob> Escort { get; } = [];
    public SnatchPhase Phase { get; set; }
    public bool Resolved { get; set; }
    public bool Escaped { get; set; }
    public int[] Exit { get; init; } = [];
    public HashSet<Player> Defenders { get; } = [];
    public (int X, int Y, int GoalX, int GoalY) HeadingFrom { get; set; } = (-1, -1, -1, -1);
    public (int X, int Y) Heading { get; set; }
}

public sealed class RaidWave
{
    public int Number { get; init; }
    public long StartedAt { get; init; }
    public List<HouseRaid> Houses { get; } = [];
}

public class ChristmasRaidController : BaseGlobalScript
{
    public const string FileName = "ChristmasRaid.csx";
    public const string RoleProperty = "christmasRaid";
    private const long TreeHit = 1000;
    private static readonly TimeSpan TickPeriod = TimeSpan.FromMilliseconds(250);

    private readonly Dictionary<NPC, RaidMob> mobs = new();
    private readonly Dictionary<int, NPC> trees = new();
    private readonly HashSet<int> looted = [];
    private readonly HashSet<Player> nightDefenders = [];
    private long lastTickAt;
    private long screamFadesAt;
    private long shelterSince;

    public bool Active { get; private set; }
    public bool Forced { get; private set; }
    public bool NightOver { get; private set; }
    public int WaveCount { get; private set; }
    public RaidWave? Current { get; private set; }
    public long NextWaveAt { get; private set; }
    public bool CaptainSpawned { get; private set; }
    public IReadOnlyCollection<int> Looted => looted;
    public IReadOnlyDictionary<int, NPC> Trees => trees;
    public IReadOnlyDictionary<NPC, RaidMob> Mobs => mobs;

    public override void OnLoaded(GameWorld world)
    {
        world.Commands.Register("/raid ", AccessPrivilege.SpawnNPC, "Christmas",
            "Christmas raid: start, end, wave, status",
            new Action<CommandContext, string, string[]>(CommandCurrent));

        ScriptTimerEvent? timer = null;
        timer = ScriptTimerEvent.Create(() =>
        {
            try
            {
                Invoke(world, "Tick", world, world.TimeNow);
            }
            finally
            {
                timer!.Reschedule(TickPeriod, world);
            }
        }, TickPeriod, world);

        var cfg = Config(world);
        if (RaidMap(world, cfg) is Map map)
        {
            foreach (var npc in map.NPCs.Where(n => n.Properties.ContainsKey(RoleProperty)).ToList())
                npc.Despawn(world);
            OpenHall(world, cfg, map, announce: false);
        }
    }

    public static ChristmasRaidConfig Config(GameWorld world) => ChristmasConfig.Get(world).Raid;

    private static Map? RaidMap(GameWorld world, ChristmasRaidConfig cfg) =>
        cfg.Enabled && world.MapHandler.Maps.TryGetValue(cfg.Map, out var map) ? map : null;

    private static long Ticks(GameWorld world, double seconds) => (long)(world.TimerFrequency * seconds);

    public static object? Invoke(GameWorld world, string method, params object?[] args)
    {
        foreach (var script in world.ScriptHandler.GetGlobalScripts())
            if (Path.GetFileName(script.FilePath) == FileName)
                return script.Object.GetType().GetMethod(method)!.Invoke(script.Object, args);
        return null;
    }

    private static void CommandCurrent(CommandContext ctx, string sub, string[] rest) =>
        Invoke(ctx.World, "Command", ctx, sub, rest);

    public void Tick(GameWorld world, long now)
    {
        if (now - lastTickAt < Ticks(world, TickPeriod.TotalSeconds) * 9 / 10) return;
        lastTickAt = now;

        var cfg = Config(world);
        var map = RaidMap(world, cfg);
        if (map is null)
        {
            if (Active || mobs.Count > 0) Shutdown(world);
            return;
        }

        EnsureTrees(world, cfg, map);
        if (!Active) return;
        UpdateShelter(world, cfg, map, now);

        if (screamFadesAt > 0 && now >= screamFadesAt)
        {
            screamFadesAt = 0;
            Announce(world, map, "The goblins' fury fades.");
        }

        foreach (var mob in mobs.Values.ToList())
        {
            if (mob.Npc.State != NPC.States.Alive) continue;
            if (now < mob.EmpoweredUntil && now >= mob.NextPulseAt)
            {
                mob.NextPulseAt = now + Ticks(world, cfg.WarScream.PulseSeconds);
                GoblinMagic.ShowSpell(world, mob.Npc, cfg.WarScream.Animation);
            }
            if (mob.Role == RaidRole.Snatcher && mob.House is { Phase: SnatchPhase.Looting } house)
                AttackTree(world, cfg, map, mob, house, now);
            else if (mob.Role == RaidRole.Shaman)
            {
                if (now >= mob.NextHealAt) Heal(world, cfg, mob, now);
                if (now >= mob.NextZoneAt) HealingZone(world, cfg, mob, now);
            }
            else if (mob.Role == RaidRole.Captain && now >= mob.NextScreamAt && mob.Npc.MaxHP > 0 &&
                     (double)mob.Npc.CurrentHP / mob.Npc.MaxHP <= cfg.WarScream.At)
                WarScream(world, cfg, map, mob, now);
        }

        if (Current is not null)
        {
            if (Current.Houses.All(h => h.Resolved))
                EndWave(world, cfg, map, now);
            else if (now - Current.StartedAt >= Ticks(world, cfg.WaveTimeoutSeconds))
                TimeOutWave(world, cfg, map, now);
        }
        else if (CanStartWave(world, cfg, map, now))
        {
            StartWave(world, cfg, map, now);
        }
    }

    public override void OnHourChanged(Map map, int hour, GameWorld world)
    {
        var cfg = Config(world);
        if (RaidMap(world, cfg) != map) return;

        bool night = MapAmbience.IsNightHour(hour);
        if (hour == cfg.DuskWarningHour && !Active)
            Announce(world, map, "The sun is setting. Goblins have been seen on the pass road!");
        if (night && !Active)
            StartNight(world, cfg, map, forced: false);
        else if (!night && Active && !Forced)
            Dawn(world, cfg, map);
    }

    public void StartNight(GameWorld world, ChristmasRaidConfig cfg, Map map, bool forced)
    {
        Active = true;
        Forced = forced;
        NightOver = false;
        WaveCount = 0;
        CaptainSpawned = false;
        screamFadesAt = 0;
        Current = null;
        NextWaveAt = world.TimeNow;
        looted.Clear();
        nightDefenders.Clear();
        EnsureTrees(world, cfg, map);
        Announce(world, map, "Night falls. Goblins are coming down the pass to steal the presents!");
        world.SendToAll(P.ServerMessage("[Event] Night has fallen on Hollybrook. The goblin raids have begun!"));
        BeginShelter(world, cfg, map);
    }

    public void Dawn(GameWorld world, ChristmasRaidConfig cfg, Map map)
    {
        DespawnGoblins(world);
        Current = null;

        if (WaveCount > 0 && looted.Count < cfg.Houses.Length && cfg.Presents.TownHeldBonus > 0)
        {
            foreach (var player in nightDefenders.Where(p => p.State == Player.States.Ready))
                Give(world, cfg, player, cfg.Presents.TownHeldBonus, "for holding the town");
        }

        foreach (int index in looted)
            SetHouseLights(world, cfg, map, index, true);
        looted.Clear();
        nightDefenders.Clear();
        Active = false;
        Forced = false;
        NightOver = false;
        foreach (var tree in trees.Values.Where(t => t.State == NPC.States.Alive && t.CurrentHP < t.MaxHP))
        {
            tree.CurrentHP = tree.MaxHP;
            UpdateTreeStage(world, cfg, tree);
            string packet = P.VitalsPercentage(tree);
            foreach (var player in map.GetPlayersInRange(tree))
                world.Send(player, packet);
        }
        EnsureTrees(world, cfg, map);
        Announce(world, map, "Dawn breaks and the goblins retreat to the pass.");
        OpenHall(world, cfg, map, announce: true);
    }

    private void Shutdown(GameWorld world)
    {
        var cfg = Config(world);
        if (world.MapHandler.Maps.TryGetValue(cfg.Map, out var map)) OpenHall(world, cfg, map, announce: false);
        foreach (var npc in mobs.Keys.ToList())
            npc.Despawn(world);
        mobs.Clear();
        trees.Clear();
        Active = false;
        Forced = false;
        Current = null;
    }

    private static NPC? Resident(Map map, ShelterResident resident) =>
        map.NPCs.FirstOrDefault(n => n.NPCTemplateID == resident.Npc && n.State == NPC.States.Alive);

    private void BeginShelter(GameWorld world, ChristmasRaidConfig cfg, Map map)
    {
        shelterSince = world.TimeNow;
        foreach (var resident in cfg.Shelter.Townspeople)
            if (Resident(map, resident) is NPC npc) TownShelter.SendToShelter(npc, resident.Spot[0], resident.Spot[1]);
    }

    private void UpdateShelter(GameWorld world, ChristmasRaidConfig cfg, Map map, long now)
    {
        if (shelterSince == 0) return;
        var shelter = cfg.Shelter;
        bool closed = HallDoors.IsClosed(map, shelter);
        bool allIn = true;
        foreach (var resident in shelter.Townspeople)
        {
            if (Resident(map, resident) is not NPC npc) continue;
            if (!TownShelter.Sheltering(npc, out _, out _)) TownShelter.SendToShelter(npc, resident.Spot[0], resident.Spot[1]);
            if (npc.MapX == resident.Spot[0] && npc.MapY == resident.Spot[1]) continue;
            allIn = false;
            if (closed) HopToSpot(world, map, npc, resident);
        }

        if (closed)
        {
            foreach (var player in map.Players.ToList())
                HallDoors.MoveOut(map, shelter, player, world);
            return;
        }
        if (shelter.Doors.Length == 0) return;
        if (allIn || now - shelterSince >= Ticks(world, shelter.CloseAfterSeconds)) CloseHall(world, cfg, map);
    }

    private static void CloseHall(GameWorld world, ChristmasRaidConfig cfg, Map map)
    {
        var shelter = cfg.Shelter;
        foreach (var player in map.Players.ToList())
            HallDoors.MoveOut(map, shelter, player, world);

        foreach (var resident in shelter.Townspeople)
            if (Resident(map, resident) is NPC npc) HopToSpot(world, map, npc, resident);

        HallDoors.SetClosed(map, shelter, true, world);
        if (!string.IsNullOrEmpty(shelter.ClosedMessage)) Announce(world, map, shelter.ClosedMessage);
    }

    private static void HopToSpot(GameWorld world, Map map, NPC npc, ShelterResident resident)
    {
        if (map.GetCharacterAt(resident.Spot[0], resident.Spot[1]) is null)
            TownShelter.Hop(npc, resident.Spot[0], resident.Spot[1], [], world);
    }

    private void OpenHall(GameWorld world, ChristmasRaidConfig cfg, Map map, bool announce)
    {
        shelterSince = 0;
        bool wasClosed = HallDoors.IsClosed(map, cfg.Shelter);
        HallDoors.SetClosed(map, cfg.Shelter, false, world);
        foreach (var resident in cfg.Shelter.Townspeople)
            if (Resident(map, resident) is NPC npc) TownShelter.SendHome(npc);
        if (announce && wasClosed && !string.IsNullOrEmpty(cfg.Shelter.OpenedMessage)) Announce(world, map, cfg.Shelter.OpenedMessage);
    }

    private bool CanStartWave(GameWorld world, ChristmasRaidConfig cfg, Map map, long now)
    {
        if (NightOver || now < NextWaveAt) return false;
        if (!Forced && HoursIntoNight(world, map) >= HoursIntoNight(cfg.LastWaveStartHour)) return false;
        if (PlayersInTown(map).Count == 0) return false;
        return Unlooted(cfg).Count > 0;
    }

    private static int HoursIntoNight(int hour) => (hour - MapAmbience.NightStartHour + 24) % 24;

    private static int HoursIntoNight(GameWorld world, Map map) => HoursIntoNight(map.Ambience.WholeHour(world.TimeNow) ?? 0);

    private static List<Player> PlayersInTown(Map map) =>
        map.Players.Where(p => p.State == Player.States.Ready && !p.IsDead && !p.IsGMInvisible).ToList();

    private List<int> Unlooted(ChristmasRaidConfig cfg) =>
        Enumerable.Range(0, cfg.Houses.Length).Where(i => !looted.Contains(i)).ToList();

    public void StartWave(GameWorld world, ChristmasRaidConfig cfg, Map map, long now)
    {
        DespawnGoblins(world);

        var unlooted = Unlooted(cfg);
        if (unlooted.Count == 0) return;

        WaveCount++;
        var wave = new RaidWave { Number = WaveCount, StartedAt = now };
        Current = wave;

        int players = Math.Max(1, PlayersInTown(map).Count);
        int count = Math.Clamp((players + cfg.HousesPerWave.PerPlayers - 1) / cfg.HousesPerWave.PerPlayers,
            cfg.HousesPerWave.Min, cfg.HousesPerWave.Max);
        count = Math.Min(count, unlooted.Count);

        var group = cfg.Groups.Where(g => g.FromWave <= wave.Number).OrderBy(g => g.FromWave).LastOrDefault() ?? cfg.Groups[0];
        foreach (int index in unlooted.OrderBy(_ => world.Random.Next()).Take(count))
        {
            var house = new HouseRaid
            {
                Index = index,
                House = cfg.Houses[index],
                Wave = wave.Number,
                Exit = cfg.Exits[world.Random.Next(cfg.Exits.Length)],
            };
            var entry = cfg.Entries[world.Random.Next(cfg.Entries.Length)];
            var snatcher = Spawn(world, cfg, map, RaidRole.Snatcher, house, entry);
            if (snatcher is null) continue;
            house.Snatcher = snatcher;
            SpawnEscort(world, cfg, map, house, entry, RaidRole.Raider, Roll(world, group.Raiders));
            SpawnEscort(world, cfg, map, house, entry, RaidRole.Torchbearer, Roll(world, group.Torchbearers));
            SpawnEscort(world, cfg, map, house, entry, RaidRole.Shaman, Roll(world, group.Shamans));
            wave.Houses.Add(house);
        }

        if (!CaptainSpawned && wave.Houses.Count > 0 && CaptainDue(world, cfg, map, wave))
        {
            var house = wave.Houses[world.Random.Next(wave.Houses.Count)];
            SpawnEscort(world, cfg, map, house, cfg.Entries[world.Random.Next(cfg.Entries.Length)], RaidRole.Captain, 1);
            CaptainSpawned = true;
            Announce(world, map, "A Goblin Raid Captain leads this wave!");
        }

        string names = string.Join(", ", wave.Houses.Select(h => h.House.Name));
        Announce(world, map, "Goblins are heading for " + names + "!");
    }

    private bool CaptainDue(GameWorld world, ChristmasRaidConfig cfg, Map map, RaidWave wave) =>
        Forced ? wave.Number >= cfg.ForcedCaptainWave : HoursIntoNight(world, map) >= HoursIntoNight(cfg.CaptainAfterHour);

    private static int Roll(GameWorld world, int[] range) => world.Random.Next(range[0], range[1] + 1);

    private void SpawnEscort(GameWorld world, ChristmasRaidConfig cfg, Map map, HouseRaid house, int[] entry, RaidRole role, int count)
    {
        for (int i = 0; i < count; i++)
        {
            var mob = Spawn(world, cfg, map, role, house, entry);
            if (mob is not null) house.Escort.Add(mob);
        }
    }

    private static string Key(RaidRole role) => role.ToString().ToLowerInvariant();

    private RaidMob? Spawn(GameWorld world, ChristmasRaidConfig cfg, Map map, RaidRole role, HouseRaid house, int[] entry)
    {
        var mobCfg = cfg.Mob(Key(role));
        var template = world.NPCHandler.GetNPCTemplate(mobCfg.Template);
        var tile = RaidTiles.FreeTileNear(map, entry[0], entry[1], 6, house.House.Door[0], house.House.Door[1]);
        if (template is null || tile is null) return null;

        var npc = world.NPCHandler.SpawnNPC(world, map.ID, tile.Value.X, tile.Value.Y, template, false,
            new PropertiesDictionary { [RoleProperty] = Key(role) });
        if (npc is null) return null;

        npc.TemporaryMaxHP = mobCfg.CapPerHit * mobCfg.Hits;
        npc.CurrentHP = npc.MaxHP;
        var mob = new RaidMob { Npc = npc, Role = role, House = house, LastX = npc.MapX, LastY = npc.MapY, LastMovedAt = world.TimeNow };
        mobs[npc] = mob;
        return mob;
    }

    private void EnsureTrees(GameWorld world, ChristmasRaidConfig cfg, Map map)
    {
        var template = world.NPCHandler.GetNPCTemplate(cfg.Tree.Template);
        if (template is null) return;

        for (int i = 0; i < cfg.Houses.Length; i++)
        {
            if (looted.Contains(i)) continue;
            if (trees.TryGetValue(i, out var existing) && existing.State == NPC.States.Alive) continue;

            var house = cfg.Houses[i];
            var npc = world.NPCHandler.SpawnNPC(world, map.ID, house.Tree[0], house.Tree[1], template, false,
                new PropertiesDictionary { [RoleProperty] = Key(RaidRole.Tree) });
            if (npc is null) continue;

            npc.TemporaryMaxHP = TreeHit * TreeHits(cfg);
            npc.CurrentHP = npc.MaxHP;
            trees[i] = npc;
            mobs[npc] = new RaidMob { Npc = npc, Role = RaidRole.Tree };
            UpdateTreeStage(world, cfg, npc);
        }
    }

    private static long TreeHits(ChristmasRaidConfig cfg) =>
        Math.Max(1, (long)Math.Ceiling(cfg.Tree.Seconds / cfg.Snatcher.AttackSeconds));

    private static void UpdateTreeStage(GameWorld world, ChristmasRaidConfig cfg, NPC tree)
    {
        if (cfg.Tree.StageBodies.Length != 3) return;

        double health = (double)tree.CurrentHP / tree.MaxHP;
        int body = cfg.Tree.StageBodies[health > 2.0 / 3 ? 0 : health > 1.0 / 3 ? 1 : 2];
        if (body <= 0 || tree.CurrentBodyID == body) return;

        tree.CurrentBodyID = body;
        string packet = P.UpdateNPC(tree);
        foreach (var player in tree.Map.GetPlayersInRange(tree))
            world.Send(player, packet);
    }

    private void AttackTree(GameWorld world, ChristmasRaidConfig cfg, Map map, RaidMob snatcher, HouseRaid house, long now)
    {
        if (now < snatcher.NextAttackAt) return;
        snatcher.NextAttackAt = now + Ticks(world, cfg.Snatcher.AttackSeconds);

        if (!trees.TryGetValue(house.Index, out var tree) || tree.State != NPC.States.Alive)
        {
            TreeFell(world, cfg, map, house);
            return;
        }
        if (RaidTiles.WalkDistance(snatcher.Npc, tree, cfg.Snatcher.Range) > cfg.Snatcher.Range)
        {
            house.Phase = SnatchPhase.Approach;
            return;
        }

        tree.CurrentHP -= TreeHit;
        string packet = P.Attack(snatcher.Npc) + "\x1" + P.BattleTextDamage(tree, TreeHit) + "\x1" + P.VitalsPercentage(tree);
        foreach (var player in map.GetPlayersInRange(tree))
            world.Send(player, packet);

        if (tree.CurrentHP <= 0)
            TreeFell(world, cfg, map, house);
        else
            UpdateTreeStage(world, cfg, tree);
    }

    private void TreeFell(GameWorld world, ChristmasRaidConfig cfg, Map map, HouseRaid house)
    {
        if (trees.Remove(house.Index, out var tree))
        {
            mobs.Remove(tree);
            tree.Despawn(world);
        }
        looted.Add(house.Index);
        SetHouseLights(world, cfg, map, house.Index, false);
        house.Phase = SnatchPhase.Fleeing;
        house.Snatcher.Npc.MoveSpeed = cfg.Snatcher.FleeMoveSeconds;
        foreach (var escort in house.Escort) escort.Npc.MoveSpeed = cfg.Snatcher.FleeMoveSeconds;
        Announce(world, map, "The goblins have looted " + house.House.Name + "! Catch the Snatcher before it escapes!");
    }

    private static void SetHouseLights(GameWorld world, ChristmasRaidConfig cfg, Map map, int index, bool on)
    {
        string group = cfg.Houses[index].LightGroup;
        if (!string.IsNullOrEmpty(group)) map.SetLightGroup(group, on, world);
    }

    private void WarScream(GameWorld world, ChristmasRaidConfig cfg, Map map, RaidMob captain, long now)
    {
        var goblins = mobs.Values.Where(m => m != captain && m.Role != RaidRole.Tree && m.Npc.State == NPC.States.Alive).ToList();
        if (goblins.Count == 0) return;
        captain.NextScreamAt = now + Ticks(world, cfg.WarScream.CooldownSeconds);
        foreach (var goblin in goblins)
        {
            goblin.EmpoweredUntil = now + Ticks(world, cfg.WarScream.Seconds);
            goblin.NextPulseAt = now;
        }
        screamFadesAt = now + Ticks(world, cfg.WarScream.Seconds);
        world.SendToMap(map, P.Attack(captain.Npc));
        GoblinMagic.ShowSpell(world, captain.Npc, cfg.WarScream.Animation);
        Announce(world, map, "The Raid Captain lets out a war scream! His goblins hit twice as hard and shrug off blows!");
    }

    private static bool Empowered(GameWorld world, RaidMob mob) => world.TimeNow < mob.EmpoweredUntil;

    private void Heal(GameWorld world, ChristmasRaidConfig cfg, RaidMob shaman, long now)
    {
        shaman.NextHealAt = now + Ticks(world, cfg.Shaman.HealSeconds);
        if (shaman.House is null || cfg.Shaman.HealHits <= 0) return;

        var candidates = new List<RaidMob> { shaman.House.Snatcher };
        candidates.AddRange(shaman.House.Escort.Where(m => m.Role is RaidRole.Raider or RaidRole.Captain));
        var target = candidates.FirstOrDefault(m => m.Npc.State == NPC.States.Alive && m.Npc.CurrentHP < m.Npc.MaxHP &&
            RaidTiles.Chebyshev(m.Npc, shaman.Npc) <= cfg.Escort.LeashTiles + 3);
        if (target is null) return;

        GoblinMagic.Heal(world, target.Npc, cfg.Mob(Key(target.Role)).CapPerHit * cfg.Shaman.HealHits, cfg.Shaman.HealAnimation);
    }

    private void HealingZone(GameWorld world, ChristmasRaidConfig cfg, RaidMob shaman, long now)
    {
        if (cfg.Shaman.ZoneSeconds <= 0 || cfg.Shaman.ZoneHealHits <= 0) return;
        var hurt = mobs.Values
            .Where(m => m.Role != RaidRole.Tree && m.Npc.State == NPC.States.Alive && m.Npc.CurrentHP < m.Npc.MaxHP &&
                RaidTiles.Chebyshev(m.Npc, shaman.Npc) <= cfg.Shaman.ZoneRange)
            .OrderBy(m => (double)m.Npc.CurrentHP / m.Npc.MaxHP)
            .FirstOrDefault();
        if (hurt is null) return;

        shaman.NextZoneAt = now + Ticks(world, cfg.Shaman.ZoneCooldownSeconds);
        GoblinMagic.HealingZone(world, shaman.Npc, hurt.Npc.MapX, hurt.Npc.MapY, cfg.Shaman.ZoneSize, cfg.Shaman.ZoneSeconds, cfg.Shaman.ZoneStyle,
            npc => mobs.TryGetValue(npc, out var m) && m.Role != RaidRole.Tree,
            npc => mobs.TryGetValue(npc, out var m) ? (long)Math.Ceiling(cfg.Mob(Key(m.Role)).CapPerHit * cfg.Shaman.ZoneHealHits) : 0);
    }

    private void EndWave(GameWorld world, ChristmasRaidConfig cfg, Map map, long now)
    {
        Current = null;
        NextWaveAt = now + Ticks(world, cfg.NextWaveDelaySeconds);
        if (Unlooted(cfg).Count == 0)
        {
            NightOver = true;
            Announce(world, map, "The goblins have taken every present in town. The raid is over for tonight.");
        }
    }

    private void TimeOutWave(GameWorld world, ChristmasRaidConfig cfg, Map map, long now)
    {
        foreach (var house in Current!.Houses.Where(h => !h.Resolved))
        {
            if (house.Phase == SnatchPhase.Fleeing)
                Resolve(house);
            else
                Saved(world, cfg, map, house);
        }
        DespawnGoblins(world);
        EndWave(world, cfg, map, now);
    }

    private void DespawnGoblins(GameWorld world)
    {
        foreach (var mob in mobs.Values.Where(m => m.Role != RaidRole.Tree).ToList())
        {
            mobs.Remove(mob.Npc);
            mob.Npc.Despawn(world);
        }
    }

    private static void Resolve(HouseRaid house) => house.Resolved = true;

    private void Saved(GameWorld world, ChristmasRaidConfig cfg, Map map, HouseRaid house)
    {
        Resolve(house);

        var defenders = DefendersOf(cfg, map, house);
        foreach (var player in defenders)
        {
            nightDefenders.Add(player);
            Give(world, cfg, player, cfg.Presents.SavedHouseEach, "for saving " + house.House.Name);
        }
        Announce(world, map, char.ToUpperInvariant(house.House.Name[0]) + house.House.Name[1..] + " is safe!");
    }

    private static List<Player> DefendersOf(ChristmasRaidConfig cfg, Map map, HouseRaid house)
    {
        var result = new HashSet<Player>(house.Defenders.Where(p => p.State == Player.States.Ready));
        foreach (var defender in house.Defenders.ToList())
        {
            if (defender.Group is null) continue;
            foreach (var member in defender.Group.Players)
            {
                if (member.State == Player.States.Ready && member.Map == map &&
                    RaidTiles.Chebyshev(member.MapX, member.MapY, house.House.Door[0], house.House.Door[1]) <= cfg.Presents.PartyAssistTiles)
                    result.Add(member);
            }
        }
        return result.ToList();
    }

    public override void OnNPCKilled(NPC npc, ICharacter killer, IReadOnlyList<Player> credited, GameWorld world)
    {
        if (!mobs.Remove(npc, out var mob) || mob.Role == RaidRole.Tree) return;

        var cfg = Config(world);
        if (cfg.Presents.Kill.TryGetValue(Key(mob.Role), out var range))
        {
            foreach (var player in credited)
                Give(world, cfg, player, world.Random.Next(range[0], range[1] + 1), null);
        }

        if (mob.Role != RaidRole.Snatcher || mob.House is not { Resolved: false } house) return;
        var map = npc.Map;
        if (house.Phase == SnatchPhase.Fleeing)
        {
            Resolve(house);
            foreach (var escort in house.Escort) escort.Npc.MoveSpeed = escort.Npc.NPCTemplate.MoveSpeed;
            foreach (var player in DefendersOf(cfg, map, house))
                Give(world, cfg, player, cfg.Presents.CaughtSnatcher, "for catching the Snatcher");
            Announce(world, map, "The Snatcher from " + house.House.Name + " was caught!");
        }
        else
        {
            Saved(world, cfg, map, house);
        }
        if (house.Escort.Any(e => e.Npc.State == NPC.States.Alive))
            Announce(world, map, "The goblins from " + house.House.Name + " retreat to the pass.");
    }

    public long MobDamage(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        if (!mobs.TryGetValue(npc, out var mob)) return damage;
        if (mob.Role == RaidRole.Tree || damage <= 0) return 0;

        var cfg = Config(world);
        int reach = mob.Role == RaidRole.Snatcher && mob.House?.Phase == SnatchPhase.Fleeing ? cfg.Reach.FleeingTiles : cfg.Reach.Tiles;
        if (RaidTiles.WalkDistance(npc, attacker, reach) > reach) return 0;

        var player = attacker as Player ?? (attacker as Pet)?.Owner;
        if (player is not null) mob.House?.Defenders.Add(player);
        long capped = Math.Min(damage, cfg.Mob(Key(mob.Role)).CapPerHit);
        return Empowered(world, mob) ? Math.Max(1, (long)Math.Round(capped * cfg.WarScream.DamageTaken)) : capped;
    }

    public bool MobMove(NPC npc, GameWorld world)
    {
        if (!mobs.TryGetValue(npc, out var mob)) return false;
        if (mob.Role == RaidRole.Tree) return true;

        var cfg = Config(world);
        long now = world.TimeNow;
        if (npc.MapX != mob.LastX || npc.MapY != mob.LastY)
        {
            mob.LastX = npc.MapX;
            mob.LastY = npc.MapY;
            mob.LastMovedAt = now;
        }

        if (!npc.Buffs.Any(b => b.SpellEffect.EffectType is SpellEffect.EffectTypes.Stun or SpellEffect.EffectTypes.Root))
        {
            if (mob.Role == RaidRole.Snatcher)
                MoveSnatcher(world, cfg, mob, now);
            else
                MoveEscort(world, cfg, mob, now);
        }
        if (npc.State == NPC.States.Alive) npc.AddMoveEvent(world);
        return true;
    }

    private void MoveSnatcher(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, long now)
    {
        var npc = mob.Npc;
        var house = mob.House!;
        npc.AggroTarget = null;

        if (house.Phase == SnatchPhase.Fleeing)
        {
            if (RaidTiles.Chebyshev(npc.MapX, npc.MapY, house.Exit[0], house.Exit[1]) <= 1)
            {
                Escaped(world, npc.Map, house);
                return;
            }
            var (fx, fy) = FleeTarget(npc.Map, house.Exit[0], house.Exit[1]);
            Advance(world, cfg, mob, fx, fy, now);
            return;
        }

        if (!trees.TryGetValue(house.Index, out var tree)) return;
        if (RaidTiles.WalkDistance(npc, tree, cfg.Snatcher.Range) <= cfg.Snatcher.Range)
        {
            if (house.Phase == SnatchPhase.Approach)
            {
                house.Phase = SnatchPhase.Looting;
                mob.NextAttackAt = now + Ticks(world, cfg.Snatcher.AttackSeconds);
            }
            if (RaidTiles.Chebyshev(npc, tree) > 1 &&
                npc.PathStepTo(tree.MapX, tree.MapY, world, (bx, by) => npc.Map.GetCharacterAt(bx, by) is not null) is Direction closer)
                npc.StepTo(closer, world);
            return;
        }

        house.Phase = SnatchPhase.Approach;
        Advance(world, cfg, mob, tree.MapX, tree.MapY, now);
    }

    private const double PatrolGiveUpSeconds = 10;

    private static (int X, int Y) Patrol(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, long now)
    {
        var npc = mob.Npc;
        if (mob.PatrolSpot is { } spot && now - mob.PatrolPickedAt < Ticks(world, PatrolGiveUpSeconds))
        {
            bool arrived = npc.MapX == spot.X && npc.MapY == spot.Y;
            if (!arrived && npc.Map.GetCharacterAt(spot.X, spot.Y) is null) return spot;
            if (arrived)
            {
                if (mob.PatrolWaitUntil == 0) mob.PatrolWaitUntil = now + Ticks(world, cfg.Escort.PatrolPauseSeconds);
                if (now < mob.PatrolWaitUntil) return spot;
            }
        }

        var door = mob.House!.House.Door;
        var choices = RaidTiles.TilesWithin(npc.Map, door[0], door[1], cfg.Escort.PatrolTiles)
            .Where(t => RaidTiles.IsFree(npc.Map, t.X, t.Y) && RaidTiles.Chebyshev(t.X, t.Y, npc.MapX, npc.MapY) >= 2)
            .ToList();
        mob.PatrolPickedAt = now;
        mob.PatrolWaitUntil = 0;
        mob.PatrolSpot = choices.Count > 0 ? choices[world.Random.Next(choices.Count)] : (npc.MapX, npc.MapY);
        return mob.PatrolSpot.Value;
    }

    // Goblins are walked around, or swapped with when they box the Snatcher in; a player (or pet) on
    // the next two tiles counts as a body block, which holds the Snatcher for blinkStuckSeconds
    // before it blinks to the first free tile past them, at most blinkTiles from where it stands.
    private void Advance(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, int x, int y, long now)
    {
        var npc = mob.Npc;
        var map = npc.Map;
        var path = map.FindPath(npc.MapX, npc.MapY, x, y, (bx, by) => map.GetCharacterAt(bx, by) is NPC);
        var direct = map.FindPath(npc.MapX, npc.MapY, x, y, (bx, by) => map.GetCharacterAt(bx, by) is NPC other && !IsGoblin(other));
        if (direct is [var next, ..] && map.GetCharacterAt(next.X, next.Y) is NPC goblin && IsGoblin(goblin) &&
            (path is null || path.Count > direct.Count + SwapDetourTiles))
        {
            mob.BlockedSince = 0;
            SwapPlaces(world, npc, goblin);
            return;
        }
        path ??= direct;
        if (path is null || path.Count == 0)
        {
            mob.BlockedSince = 0;
            return;
        }

        int blocker = -1;
        for (int i = 0; i < Math.Min(2, path.Count); i++)
        {
            if (map.GetCharacterAt(path[i].X, path[i].Y) is Player)
            {
                blocker = i;
                break;
            }
        }

        if (blocker < 0)
        {
            mob.BlockedSince = 0;
            StepOnto(world, npc, path[0]);
            return;
        }

        if (mob.BlockedSince == 0) mob.BlockedSince = now;
        if (now - mob.BlockedSince >= Ticks(world, cfg.Snatcher.BlinkStuckSeconds) && now >= mob.NextBlinkAt)
        {
            for (int i = blocker + 1; i < Math.Min(path.Count, cfg.Snatcher.BlinkTiles); i++)
            {
                if (!RaidTiles.IsFree(map, path[i].X, path[i].Y)) continue;
                Blink(world, cfg.Snatcher.BlinkAnimation, mob, path[i].X, path[i].Y, now, cfg.Snatcher.BlinkCooldownSeconds);
                mob.BlockedSince = 0;
                return;
            }
        }

        if (blocker > 0) StepOnto(world, npc, path[0]);
    }

    private const int SwapDetourTiles = 2;

    private bool IsGoblin(NPC npc) => mobs.TryGetValue(npc, out var other) && other.Role != RaidRole.Tree;

    // NPC.MoveTo clears the tile it leaves, which by then holds the Snatcher, so the grid is restored after.
    private static void SwapPlaces(GameWorld world, NPC snatcher, NPC goblin)
    {
        int sx = snatcher.MapX, sy = snatcher.MapY, gx = goblin.MapX, gy = goblin.MapY;
        snatcher.MoveTo(world, gx, gy);
        goblin.MoveTo(world, sx, sy);
        snatcher.Map.SetCharacter(snatcher, gx, gy);
    }

    private static bool StepOnto(GameWorld world, NPC npc, (int X, int Y) tile) =>
        npc.StepTo(tile.X > npc.MapX ? Direction.Right : tile.X < npc.MapX ? Direction.Left :
                   tile.Y > npc.MapY ? Direction.Down : Direction.Up, world);

    // Exits sit on map-edge warp tiles, which FindPath refuses as a destination.
    private static (int X, int Y) FleeTarget(Map map, int x, int y)
    {
        if (!map.IsTileStaticBlocked(x, y)) return (x, y);
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (!map.IsTileStaticBlocked(x + dx, y + dy) && (dx == 0 || dy == 0))
                    return (x + dx, y + dy);
        for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
                if (!map.IsTileStaticBlocked(x + dx, y + dy))
                    return (x + dx, y + dy);
        return (x, y);
    }

    private static void Blink(GameWorld world, int[] animation, RaidMob mob, int x, int y, long now, double cooldownSeconds)
    {
        var npc = mob.Npc;
        var map = npc.Map;
        if (animation is [var anim, var file])
            world.SendToMap(map, P.SpellTile(npc.MapX, npc.MapY, anim, file));
        npc.MoveTo(world, x, y);
        if (animation is [var anim2, var file2])
            world.SendToMap(map, P.SpellTile(x, y, anim2, file2));
        mob.NextBlinkAt = now + Ticks(world, cooldownSeconds);
        mob.LastMovedAt = now;
        mob.LastX = x;
        mob.LastY = y;
        mob.StrayingSince = 0;
    }

    private void Escaped(GameWorld world, Map map, HouseRaid house)
    {
        Resolve(house);
        house.Escaped = true;
        mobs.Remove(house.Snatcher.Npc);
        house.Snatcher.Npc.Despawn(world);
        Announce(world, map, "The Snatcher got away with the presents from " + house.House.Name + ".");
    }

    private void MoveEscort(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, long now)
    {
        var npc = mob.Npc;
        var house = mob.House!;
        var map = npc.Map;
        bool ranged = mob.Role is RaidRole.Torchbearer or RaidRole.Shaman;
        int stopAt = ranged ? 3 : 1;
        var players = PlayersInTown(map);

        Player? target = null;
        int anchorX, anchorY;
        var (exitX, exitY) = FleeTarget(map, house.Exit[0], house.Exit[1]);
        if (house.Resolved)
        {
            if (RaidTiles.Chebyshev(npc.MapX, npc.MapY, house.Exit[0], house.Exit[1]) <= 1)
            {
                mobs.Remove(npc);
                npc.Despawn(world);
                return;
            }
            npc.AggroTarget = null;
            WalkOrBlink(world, cfg, mob, exitX, exitY, now);
            return;
        }

        bool escorting = !house.Resolved && house.Phase is SnatchPhase.Approach or SnatchPhase.Fleeing &&
            house.Snatcher.Npc.State == NPC.States.Alive;
        int stepUntil = stopAt;
        if (escorting)
        {
            anchorX = house.Snatcher.Npc.MapX;
            anchorY = house.Snatcher.Npc.MapY;
            var goal = house.Phase == SnatchPhase.Fleeing ? (exitX, exitY) : HouseGoal(house);
            if (FormationSlot(house, mob, goal) is { } slot)
            {
                (anchorX, anchorY) = slot;
                stepUntil = 0;
            }
            target = Nearest(players, npc, p => RaidTiles.Chebyshev(p, npc) <= Math.Max(1, npc.AttackRange));
        }
        else
        {
            anchorX = house.House.Door[0];
            anchorY = house.House.Door[1];
            if (trees.TryGetValue(house.Index, out var tree))
                target = Nearest(players, npc, p => !p.IsDead && RaidTiles.Chebyshev(p, tree) <= cfg.Escort.TreeGuardTiles);
            target ??= Nearest(players, npc, p => !p.IsDead &&
                RaidTiles.Chebyshev(p.MapX, p.MapY, house.House.Door[0], house.House.Door[1]) <= cfg.Escort.GuardTiles);
            if (target is not null)
            {
                mob.PatrolSpot = null;
                anchorX = target.MapX;
                anchorY = target.MapY;
            }
            else if (cfg.Escort.PatrolTiles > 0)
            {
                (anchorX, anchorY) = Patrol(world, cfg, mob, now);
                stepUntil = 0;
            }
        }

        if (mob.Role == RaidRole.Shaman) target = null;
        if (mob.Role == RaidRole.Torchbearer) target = TorchTarget(cfg, players, npc);
        npc.AggroTarget = target;
        if (target is not null) npc.AddAttackEvent(world);

        int distance = RaidTiles.Chebyshev(npc.MapX, npc.MapY, anchorX, anchorY);
        bool inRange = target is not null && RaidTiles.Chebyshev(target, npc) <= Math.Max(1, npc.AttackRange);
        bool holding = inRange && !escorting;
        if (distance > stepUntil && !holding)
            WalkOrBlink(world, cfg, mob, anchorX, anchorY, now);
        else
        {
            mob.BlockedSince = 0;
        }

        double pace = house.Phase == SnatchPhase.Fleeing ? cfg.Snatcher.FleeMoveSeconds : npc.NPCTemplate.MoveSpeed;
        if (!holding && RaidTiles.Chebyshev(npc.MapX, npc.MapY, anchorX, anchorY) > cfg.Escort.LeashTiles + stopAt)
        {
            if (mob.StrayingSince == 0) mob.StrayingSince = now;
            long rampTicks = Ticks(world, cfg.Escort.CatchUpSeconds);
            double ramp = rampTicks <= 0 ? 1 : Math.Min(1, (double)(now - mob.StrayingSince) / rampTicks);
            npc.MoveSpeed = pace - (pace - Math.Min(pace, cfg.Escort.CatchUpMoveSeconds)) * ramp;
        }
        else
        {
            mob.StrayingSince = 0;
            npc.MoveSpeed = pace;
        }
    }

    private static void WalkOrBlink(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, int x, int y, long now)
    {
        var npc = mob.Npc;
        if (Walk(world, npc, x, y))
        {
            mob.BlockedSince = 0;
            return;
        }
        if (mob.BlockedSince == 0) mob.BlockedSince = now;
        else if (now - mob.BlockedSince >= Ticks(world, cfg.Escort.StuckSeconds) && now >= mob.NextBlinkAt &&
            BlinkPast(npc.Map, npc, x, y, cfg.Escort.BlinkTiles) is { } past)
        {
            Blink(world, cfg.Escort.BlinkAnimation, mob, past.X, past.Y, now, cfg.Escort.BlinkCooldownSeconds);
            mob.BlockedSince = 0;
        }
    }

    private const int WalkDetourTiles = 8;
    private const int WalkSearchNodes = 4000;

    // Routing around every body fails outright when a player or a crowd plugs a chokepoint further
    // on, so the goblin then walks the plain route and queues at the block, where BlinkPast takes over.
    private static bool Walk(GameWorld world, NPC npc, int x, int y)
    {
        var map = npc.Map;
        var direct = map.FindPath(npc.MapX, npc.MapY, x, y, null);
        if (direct is not [var first, ..]) return false;
        var around = map.FindPath(npc.MapX, npc.MapY, x, y, (bx, by) => map.GetCharacterAt(bx, by) is not null, WalkSearchNodes);
        var next = around is [var detour, ..] && around.Count <= direct.Count + WalkDetourTiles ? detour : first;
        return StepOnto(world, npc, next);
    }

    private static (int X, int Y)? BlinkPast(Map map, NPC npc, int x, int y, int maxTiles)
    {
        var path = map.FindPath(npc.MapX, npc.MapY, x, y, null);
        if (path is null) return null;
        int limit = Math.Min(path.Count, maxTiles);
        int blocker = path.FindIndex(0, limit, t => map.GetCharacterAt(t.X, t.Y) is not null);
        if (blocker < 0) return null;
        for (int i = blocker + 1; i < limit; i++)
            if (RaidTiles.IsFree(map, path[i].X, path[i].Y)) return path[i];
        return null;
    }

    private static readonly (int Forward, int Side)[] RaiderSlots = [(0, -1), (0, 1), (-1, -1), (-1, 1), (1, -1), (1, 1)];
    private static readonly (int Forward, int Side)[] TorchbearerSlots = [(-3, 0), (-3, -1), (-3, 1)];
    private static readonly (int Forward, int Side)[] ShamanSlots = [(-2, 0), (-2, -1), (-2, 1)];
    private static readonly (int Forward, int Side)[] CaptainSlots = [(2, 0), (2, -1), (2, 1)];

    private (int X, int Y) HouseGoal(HouseRaid house) =>
        trees.TryGetValue(house.Index, out var tree) ? (tree.MapX, tree.MapY) : (house.House.Door[0], house.House.Door[1]);

    private static (int X, int Y)? FormationSlot(HouseRaid house, RaidMob mob, (int X, int Y) goal)
    {
        var snatcher = house.Snatcher.Npc;
        var (fx, fy) = Heading(house, goal);
        if (fx == 0 && fy == 0) return null;

        var slots = mob.Role switch
        {
            RaidRole.Raider => RaiderSlots,
            RaidRole.Torchbearer => TorchbearerSlots,
            RaidRole.Shaman => ShamanSlots,
            _ => CaptainSlots,
        };
        int index = house.Escort.Where(m => m.Role == mob.Role).ToList().IndexOf(mob);
        var (f, side) = slots[Math.Max(0, index) % slots.Length];
        int x = snatcher.MapX + f * fx - side * fy, y = snatcher.MapY + f * fy + side * fx;
        return snatcher.Map.IsTileStaticBlocked(x, y) ? null : (x, y);
    }

    private const int HeadingLookahead = 4;

    // Facing the straight line to the goal puts the side slots on the Snatcher's real route
    // whenever that route bends around a building, so the formation follows the walkable path.
    private static (int X, int Y) Heading(HouseRaid house, (int X, int Y) goal)
    {
        var snatcher = house.Snatcher.Npc;
        var key = (snatcher.MapX, snatcher.MapY, goal.X, goal.Y);
        if (house.HeadingFrom == key) return house.Heading;

        var (tx, ty) = goal;
        if (snatcher.Map.FindPath(snatcher.MapX, snatcher.MapY, goal.X, goal.Y, null) is { Count: > 0 } path)
            (tx, ty) = path[Math.Min(HeadingLookahead, path.Count) - 1];
        int dx = tx - snatcher.MapX, dy = ty - snatcher.MapY;
        int fx = Math.Abs(dx) >= Math.Abs(dy) ? Math.Sign(dx) : 0;
        int fy = fx == 0 ? Math.Sign(dy) : 0;
        house.HeadingFrom = key;
        house.Heading = (fx, fy);
        return house.Heading;
    }

    private static Player? TorchTarget(ChristmasRaidConfig cfg, List<Player> players, NPC npc)
    {
        var classes = cfg.Escort.TorchTargetClasses;
        return players
            .Where(p => !p.IsDead && RaidTiles.Chebyshev(p, npc) <= Math.Max(1, npc.AttackRange))
            .OrderBy(p => Array.IndexOf(classes, p.ClassID) is var rank and >= 0 ? rank : classes.Length)
            .ThenBy(p => RaidTiles.Chebyshev(p, npc))
            .FirstOrDefault();
    }

    private static Player? Nearest(List<Player> players, NPC npc, Func<Player, bool> filter) =>
        players.Where(filter).OrderBy(p => RaidTiles.Chebyshev(p, npc)).FirstOrDefault();

    public void MobAttack(NPC npc, GameWorld world)
    {
        if (!mobs.TryGetValue(npc, out var mob) || mob.Role is RaidRole.Tree or RaidRole.Snatcher or RaidRole.Shaman)
        {
            npc.AggroTarget = null;
            return;
        }

        var target = npc.AggroTarget;
        if (target is null || target.Map != npc.Map || target.IsDead || target.State != Player.States.Ready) return;

        if (RaidTiles.Chebyshev(target, npc) <= Math.Max(1, npc.AttackRange))
        {
            var cfg = Config(world);
            double percent = cfg.Mob(Key(mob.Role)).HitPercent * (Empowered(world, mob) ? cfg.WarScream.DamageMultiplier : 1);
            if (percent > 0)
                PercentHit(world, cfg, mob, target, percent);
            else if (mob.Role != RaidRole.Torchbearer)
                npc.Attack(target, world);
        }
        npc.AddAttackEvent(world);
    }

    // Like the Halloween Weeper: a fixed share of the target's max HP that skips AC and
    // damage reduction, so raid hits land the same whatever the defender's gear.
    private static void PercentHit(GameWorld world, ChristmasRaidConfig cfg, RaidMob mob, Player target, double percent)
    {
        var npc = mob.Npc;
        if (mob.Role != RaidRole.Torchbearer)
        {
            string packet = P.Attack(npc);
            foreach (var player in npc.Map.GetPlayersInRange(npc))
                world.Send(player, packet);
            target.Attacked(npc, (long)Math.Ceiling(target.MaxHP * percent), world);
            return;
        }

        var map = npc.Map;
        var burn = cfg.Escort.BurnEffect > 0 ? world.SpellHandler.GetSpellEffect(cfg.Escort.BurnEffect) : null;
        foreach (var hit in GoblinMagic.PlayersAround(map, target, cfg.Escort.BoltSplashRadius))
        {
            GoblinMagic.ShowSpell(world, hit, cfg.Escort.BoltAnimation);
            hit.Attacked(npc, (long)Math.Ceiling(hit.MaxHP * percent), world);
            if (burn is not null && hit.Map == map && !hit.IsDead)
                burn.Cast(npc, hit, world);
        }
    }

    private static void Give(GameWorld world, ChristmasRaidConfig cfg, Player player, int amount, string? reason)
    {
        if (amount <= 0) return;
        var template = world.ItemHandler.GetTemplate(cfg.Presents.Item);
        if (template is null) return;

        var item = new Item();
        if (!item.LoadFromTemplate(template)) return;

        var probe = new ItemSlot { Item = item, Stack = amount };
        bool stacks = player.Inventory.GetInventorySlots().Any(s => s is not null && s.CanStack(probe, amount));
        if (!stacks)
        {
            if (!player.Inventory.GetInventorySlots().Skip(1).Any(s => s is null))
            {
                Feed(world, player, "Your inventory is full! You missed out on " + amount + " " + template.Name + ".");
                return;
            }
            world.ItemHandler.AddAndAssignId(item, world);
        }
        player.Inventory.AddItem(item, amount, world);
        Feed(world, player, "+" + amount + " " + template.Name + (reason is null ? "" : " " + reason));
    }

    private static void Feed(GameWorld world, Player player, string text) =>
        world.Send(player, P.Notice(NoticeType.Info, "[Raid] " + text));

    private static void Announce(GameWorld world, Map map, string text) =>
        world.SendToMap(map, P.Notice(NoticeType.Info, "[Raid] " + text));

    public void Command(CommandContext ctx, string sub, string[] rest)
    {
        var world = ctx.World;
        var cfg = Config(world);
        var map = RaidMap(world, cfg);
        if (map is null)
        {
            ctx.Send("The Christmas raid is disabled or its map is missing; check christmas.json.");
            return;
        }

        switch (sub.ToLowerInvariant())
        {
            case "start":
                StartNight(world, cfg, map, forced: true);
                ctx.Send("Raid started. Waves begin when players are in town.");
                break;
            case "end":
                if (!Active)
                {
                    ctx.Send("No raid is running.");
                    return;
                }
                Dawn(world, cfg, map);
                ctx.Send("Raid ended.");
                break;
            case "wave":
                if (!Active) StartNight(world, cfg, map, forced: true);
                if (Current is not null) TimeOutWave(world, cfg, map, world.TimeNow);
                StartWave(world, cfg, map, world.TimeNow);
                ctx.Send("Started wave " + WaveCount + ".");
                break;
            case "status":
                ctx.Send(Status(world, cfg));
                break;
            default:
                ctx.Send("Usage: /raid start|end|wave|status");
                break;
        }
    }

    private string Status(GameWorld world, ChristmasRaidConfig cfg)
    {
        if (!Active) return "No raid running. Trees standing: " + trees.Count + "/" + cfg.Houses.Length + ".";

        string wave = Current is null
            ? "between waves, next in " + Math.Max(0, (NextWaveAt - world.TimeNow) / world.TimerFrequency) + "s"
            : "wave " + Current.Number + ": " + string.Join(", ", Current.Houses.Select(h =>
                h.House.Name + " " + (h.Resolved ? "done" : h.Phase.ToString().ToLowerInvariant())));
        return "Raid running" + (Forced ? " (forced)" : "") + ", " + WaveCount + " waves, " + looted.Count + "/" +
               cfg.Houses.Length + " houses looted" + (NightOver ? ", night over" : "") + "; " + wave + ".";
    }
}

return typeof(ChristmasRaidController);
