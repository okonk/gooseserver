using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Goose;

public sealed class RaidHouse
{
    public string Name { get; set; } = "";
    public int[] Tree { get; set; } = [];
    public int[] Door { get; set; } = [];
    public string LightGroup { get; set; } = "";
}

public sealed class RaidMobConfig
{
    public int Template { get; set; }
    public long CapPerHit { get; set; }
    public int Hits { get; set; }
    public double HitPercent { get; set; }
}

public sealed class RaidGroup
{
    public int FromWave { get; set; } = 1;
    public int[] Raiders { get; set; } = [2, 2];
    public int[] Torchbearers { get; set; } = [1, 1];
    public int[] Shamans { get; set; } = [0, 0];
}

public sealed class RaidHousesPerWave
{
    public int PerPlayers { get; set; } = 3;
    public int Min { get; set; } = 1;
    public int Max { get; set; } = 6;
}

public sealed class RaidSnatcherConfig
{
    public int Range { get; set; } = 4;
    public double AttackSeconds { get; set; } = 1;
    public double FleeMoveSeconds { get; set; } = 0.25;
    public double BlinkStuckSeconds { get; set; } = 2;
    public double BlinkCooldownSeconds { get; set; } = 5;
    public int BlinkTiles { get; set; } = 3;
    public int[] BlinkAnimation { get; set; } = [];
}

public sealed class RaidEscortConfig
{
    public int LeashTiles { get; set; } = 3;
    public int TreeGuardTiles { get; set; } = 3;
    public int GuardTiles { get; set; } = 6;
    public int PatrolTiles { get; set; } = 3;
    public double PatrolPauseSeconds { get; set; } = 3;
    public double CatchUpSeconds { get; set; } = 4;
    public double CatchUpMoveSeconds { get; set; } = 0.35;
    public double StuckSeconds { get; set; } = 2;
    public int BlinkTiles { get; set; } = 3;
    public double BlinkCooldownSeconds { get; set; } = 5;
    public int[] BoltAnimation { get; set; } = [];
    public int[] TorchTargetClasses { get; set; } = [];
    public int BoltSplashRadius { get; set; } = 1;
    public int BurnEffect { get; set; }
    public int[] BlinkAnimation { get; set; } = [];
}

public sealed class RaidReachConfig
{
    public int Tiles { get; set; } = 4;
    public int FleeingTiles { get; set; } = 6;
}

public sealed class RaidShamanConfig
{
    public int HealHits { get; set; } = 3;
    public double HealSeconds { get; set; } = 8;
    public int[] HealAnimation { get; set; } = [];
    public double ZoneCooldownSeconds { get; set; } = 20;
    public double ZoneSeconds { get; set; } = 8;
    public int ZoneSize { get; set; } = 2;
    public int ZoneRange { get; set; } = 6;
    public double ZoneHealHits { get; set; } = 1;
    public string ZoneStyle { get; set; } = "heal";
}

public sealed class RaidWarScreamConfig
{
    public double At { get; set; } = 0.5;
    public double Seconds { get; set; } = 20;
    public double CooldownSeconds { get; set; } = 30;
    public double DamageMultiplier { get; set; } = 2;
    public double DamageTaken { get; set; } = 0.5;
    public int[] Animation { get; set; } = [];
    public double PulseSeconds { get; set; } = 2;
}

public sealed class RaidTreeConfig
{
    public int Template { get; set; }
    public double Seconds { get; set; } = 30;
    public int[] StageBodies { get; set; } = [];
}

public sealed class RaidPresentsConfig
{
    public int Item { get; set; }
    public Dictionary<string, int[]> Kill { get; set; } = new();
    public int CaughtSnatcher { get; set; } = 3;
    public int SavedHouseEach { get; set; } = 6;
    public int TownHeldBonus { get; set; } = 5;
    public int PartyAssistTiles { get; set; } = 10;
}

public sealed class ShelterResident
{
    public int Npc { get; set; }
    public int[] Spot { get; set; } = [];
}

public sealed class ShelterDoorTile
{
    public int[] Tile { get; set; } = [];
    public int Layer { get; set; }
    public int[] Graphic { get; set; } = [];
}

public sealed class RaidShelterConfig
{
    public ShelterResident[] Townspeople { get; set; } = [];
    public int[] Hall { get; set; } = [];
    public int[] Outside { get; set; } = [];
    public int[][] Doors { get; set; } = [];
    public ShelterDoorTile[] DoorTiles { get; set; } = [];
    public double CloseAfterSeconds { get; set; } = 45;
    public string ClosedMessage { get; set; } = "";
    public string OpenedMessage { get; set; } = "";
}

public sealed class ChristmasRaidConfig
{
    public static readonly string[] Roles = ["raider", "torchbearer", "shaman", "snatcher", "captain"];

    public bool Enabled { get; set; }
    public int Map { get; set; }
    public int DuskWarningHour { get; set; } = 19;
    public double NextWaveDelaySeconds { get; set; } = 60;
    public double WaveTimeoutSeconds { get; set; } = 240;
    public int LastWaveStartHour { get; set; } = 5;
    public int CaptainAfterHour { get; set; } = 2;
    public int ForcedCaptainWave { get; set; } = 3;
    public RaidHousesPerWave HousesPerWave { get; set; } = new();
    public RaidGroup[] Groups { get; set; } = [new RaidGroup()];
    public Dictionary<string, RaidMobConfig> Mobs { get; set; } = new();
    public RaidSnatcherConfig Snatcher { get; set; } = new();
    public RaidEscortConfig Escort { get; set; } = new();
    public RaidReachConfig Reach { get; set; } = new();
    public RaidShamanConfig Shaman { get; set; } = new();
    public RaidWarScreamConfig WarScream { get; set; } = new();
    public RaidTreeConfig Tree { get; set; } = new();
    public RaidPresentsConfig Presents { get; set; } = new();
    public RaidShelterConfig Shelter { get; set; } = new();
    public RaidHouse[] Houses { get; set; } = [];
    public int[][] Entries { get; set; } = [];
    public int[][] Exits { get; set; } = [];

    public RaidMobConfig Mob(string role) => this.Mobs[role];
}

public sealed class TreeTier
{
    public long At { get; set; }
    public double XpBonus { get; set; }
    public double DropBonus { get; set; }
    public double ModifierRollChance { get; set; }
    public string Message { get; set; } = "";
}

public sealed class ChristmasGoalConfig
{
    public int Goal { get; set; }
    public string Key { get; set; } = "presents";
    public int Template { get; set; }
    public int[] StageBodies { get; set; } = [];
    public TreeTier[] Tiers { get; set; } = [];
    public int[] FireworksAnimation { get; set; } = [];
    public int[] BonusDropItems { get; set; } = [];
    public int[] ModifierRollMaps { get; set; } = [];
}

public sealed class ChristmasConfig
{
    public ChristmasRaidConfig Raid { get; set; } = new();
    public ChristmasGoalConfig Goal { get; set; } = new();

    public static readonly ChristmasConfig Disabled = new();

    private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();
    private static ChristmasConfig? cached;
    private static string cachedKey = "";
    private static string lastErrorKey = "";

    public static string PathFor(GameWorld world) =>
        world.Settings.DataPathAbsolute + "/Scripts/Global/Christmas/christmas.json";

    public static ChristmasConfig Get(GameWorld world)
    {
        string path = PathFor(world);
        string key = File.Exists(path) ? "mtime:" + File.GetLastWriteTimeUtc(path).ToString("O") : "missing:" + path;
        if (cachedKey == key) return cached ?? Disabled;

        cachedKey = key;
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var config = JsonSerializer.Deserialize<ChristmasConfig>(File.ReadAllText(path), options) ?? new ChristmasConfig();
            Validate(config.Raid);
            Validate(config.Goal);
            cached = config;
            return config;
        }
        catch (Exception e)
        {
            if (key != lastErrorKey)
            {
                lastErrorKey = key;
                log.Error(e, "Christmas config {0} unusable; the raid is disabled", path);
            }
            cached = null;
            return Disabled;
        }
    }

    private static void Validate(ChristmasRaidConfig raid)
    {
        if (raid is null) throw new JsonException("Christmas raid must not be null");
        if (!raid.Enabled) return;

        foreach (var role in ChristmasRaidConfig.Roles)
        {
            if (raid.Mobs is null || !raid.Mobs.TryGetValue(role, out var mob) || mob is null)
                throw new JsonException("Christmas raid.mobs." + role + " is missing");
            if (mob.Template <= 0 || mob.CapPerHit <= 0 || mob.Hits <= 0)
                throw new JsonException("Christmas raid.mobs." + role + " needs template, capPerHit and hits > 0");
            if (mob.HitPercent < 0 || mob.HitPercent > 1)
                throw new JsonException("Christmas raid.mobs." + role + ".hitPercent must be between 0 and 1");
        }
        if (raid.Tree is null || raid.Tree.Template <= 0 || raid.Tree.Seconds <= 0)
            throw new JsonException("Christmas raid.tree needs template and seconds > 0");
        if (raid.Tree.StageBodies is null || raid.Tree.StageBodies.Length is not (0 or 3))
            throw new JsonException("Christmas raid.tree.stageBodies must be [] or three body ids");
        if (raid.Presents is null || raid.Presents.Item <= 0)
            throw new JsonException("Christmas raid.presents.item must be set");
        if (raid.Presents.Kill is null || raid.Presents.Kill.Values.Any(r => r is null || r.Length != 2 || r[0] > r[1] || r[0] < 0))
            throw new JsonException("Christmas raid.presents.kill entries must be [min, max]");
        if (raid.Houses is null || raid.Houses.Length == 0)
            throw new JsonException("Christmas raid.houses must not be empty");
        foreach (var house in raid.Houses)
            if (house is null || !IsTile(house.Tree) || !IsTile(house.Door))
                throw new JsonException("Christmas raid house " + house?.Name + " needs tree and door [x, y]");
        if (raid.Entries is null || raid.Entries.Length == 0 || !raid.Entries.All(IsTile))
            throw new JsonException("Christmas raid.entries must be a non-empty list of [x, y]");
        if (raid.Exits is null || raid.Exits.Length == 0 || !raid.Exits.All(IsTile))
            throw new JsonException("Christmas raid.exits must be a non-empty list of [x, y]");
        if (raid.Groups is null || raid.Groups.Length == 0)
            throw new JsonException("Christmas raid.groups must not be empty");
        foreach (var group in raid.Groups)
            if (group is null || !IsRange(group.Raiders) || !IsRange(group.Torchbearers) || !IsRange(group.Shamans))
                throw new JsonException("Christmas raid.groups counts must be [min, max]");
        if (raid.HousesPerWave is null || raid.HousesPerWave.PerPlayers <= 0 || raid.HousesPerWave.Min < 1 ||
            raid.HousesPerWave.Max < raid.HousesPerWave.Min)
            throw new JsonException("Christmas raid.housesPerWave needs perPlayers > 0 and 1 <= min <= max");
        if (raid.Snatcher is null || raid.Snatcher.Range < 1 || raid.Snatcher.AttackSeconds <= 0 ||
            raid.Snatcher.FleeMoveSeconds <= 0 || raid.Snatcher.BlinkTiles < 1)
            throw new JsonException("Christmas raid.snatcher range, attackSeconds, fleeMoveSeconds and blinkTiles must be > 0");
        if (raid.Escort is null || raid.Escort.LeashTiles < 1 || raid.Escort.TreeGuardTiles < 0 || raid.Escort.CatchUpMoveSeconds <= 0)
            throw new JsonException("Christmas raid.escort leashTiles and catchUpMoveSeconds must be > 0");
        if (raid.Reach is null || raid.Reach.Tiles < 1 || raid.Reach.FleeingTiles < 1)
            throw new JsonException("Christmas raid.reach tiles must be > 0");
        if (raid.Shaman is null || raid.Shaman.HealSeconds <= 0 || raid.Shaman.HealHits < 0)
            throw new JsonException("Christmas raid.shaman healSeconds must be > 0");
        if (raid.NextWaveDelaySeconds < 0 || raid.WaveTimeoutSeconds <= 0)
            throw new JsonException("Christmas raid.nextWaveDelaySeconds must be >= 0 and waveTimeoutSeconds > 0");
        if (raid.Shelter is null || raid.Shelter.Townspeople is null || raid.Shelter.Doors is null)
            throw new JsonException("Christmas raid.shelter townspeople and doors must not be null");
        if (raid.Shelter.Townspeople.Any(t => t is null || t.Npc <= 0 || !IsTile(t.Spot)))
            throw new JsonException("Christmas raid.shelter townspeople need npc and spot [x, y]");
        if (raid.Shelter.Townspeople.Length > 0 && (raid.Shelter.Hall is not { Length: 4 } || !IsTile(raid.Shelter.Outside)))
            throw new JsonException("Christmas raid.shelter needs hall [x1, y1, x2, y2] and outside [x, y]");
        if (!raid.Shelter.Doors.All(IsTile))
            throw new JsonException("Christmas raid.shelter doors must be [x, y]");
        if (raid.Shelter.DoorTiles is null || raid.Shelter.DoorTiles.Any(d => d is null || !IsTile(d.Tile) || d.Layer is < 0 or > 4 || d.Graphic is not { Length: 2 }))
            throw new JsonException("Christmas raid.shelter doorTiles need tile [x, y], layer 0-4 and graphic [graphic, sheet]");
    }

    private static void Validate(ChristmasGoalConfig goal)
    {
        if (goal is null) throw new JsonException("Christmas goal must not be null");
        if (goal.Tiers is null || goal.StageBodies is null)
            throw new JsonException("Christmas goal tiers and stageBodies must not be null");
        for (int i = 0; i < goal.Tiers.Length; i++)
            if (goal.Tiers[i] is null || goal.Tiers[i].At <= 0 || (i > 0 && goal.Tiers[i].At <= goal.Tiers[i - 1].At))
                throw new JsonException("Christmas goal.tiers must be positive and strictly ascending");
        if (goal.StageBodies.Length != 0 && goal.StageBodies.Length != goal.Tiers.Length + 1)
            throw new JsonException("Christmas goal.stageBodies needs one body per tier plus the starting stage");
        if (goal.BonusDropItems is null || goal.Tiers.Any(t => t.DropBonus < 0))
            throw new JsonException("Christmas goal.bonusDropItems must not be null and tier dropBonus must not be negative");
        if (goal.ModifierRollMaps is null || goal.Tiers.Any(t => t.ModifierRollChance is < 0 or > 1))
            throw new JsonException("Christmas goal.modifierRollMaps must not be null and tier modifierRollChance must be between 0 and 1");
    }

    private static bool IsTile(int[] tile) => tile is { Length: 2 };

    private static bool IsRange(int[] range) => range is { Length: 2 } && range[0] >= 0 && range[0] <= range[1];
}
