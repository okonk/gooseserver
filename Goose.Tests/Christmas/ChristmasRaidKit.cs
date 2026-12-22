using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

public sealed class ChristmasRaidKit : IDisposable
{
    public const int MapId = 70;
    public const int RaiderId = 93001;
    public const int TorchbearerId = 93002;
    public const int ShamanId = 93003;
    public const int SnatcherId = 93004;
    public const int CaptainId = 93005;
    public const int TreeId = 93006;
    public const int PresentId = 93100;
    public const long Cap = 100;

    public TestWorldFixture Fixture { get; } = new();
    public GameWorld World => Fixture.World;
    public Map Map { get; }
    public string ConfigPath { get; }
    private long clock = Stopwatch.GetTimestamp();

    public ChristmasRaidKit(Action<JsonObject>? configure = null)
    {
        var scripts = Path.Combine(Fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/ChristmasRaid.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "Global/Christmas/RaidTiles.csx", "Global/Christmas/GoblinMagic.csx", "Global/Christmas/HallDoors.csx", "Global/Christmas/ChristmasItemSweep.csx", "Global/Christmas/TownShelter.csx", "NPC/ChristmasRaidMob.csx", "NPC/Townsperson.csx" })
            File.Copy(Path.Combine(ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);

        Map = Fixture.AddBaseMap(MapId, "Snowy Town", 40, 40);
        Map.Lighting = LightingConfig.Parse("{\"preset\":\"outside\",\"cycleDuration\":3600}", out _);
        Map.Ambience = new MapAmbience(Map.Lighting, Map.Weather, new Random(1), World.TimeNow);

        var mobScript = World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/ChristmasRaidMob.csx");
        foreach (var (id, name, range) in new[] { (RaiderId, "Raider", 1), (TorchbearerId, "Torchbearer", 4), (ShamanId, "Shaman", 1),
                                                   (SnatcherId, "Snatcher", 1), (CaptainId, "Captain", 1), (TreeId, "Tree", 0) })
        {
            Fixture.AddNpcTemplate(id, name, t =>
            {
                t.Script = mobScript;
                t.MoveSpeed = id == TreeId ? 0 : 0.5;
                t.AttackRange = range;
                t.AggroRange = 0;
            });
        }
        Fixture.AddBaseItemTemplate(PresentId, "Stolen Present", ItemTemplate.UseTypes.NoUse, t =>
        {
            t.Slot = ItemTemplate.ItemSlots.Misc;
            t.StackSize = 9999;
        });

        var config = DefaultConfig();
        configure?.Invoke(config["raid"]!.AsObject());
        ConfigPath = Path.Combine(scripts, "Global", "Christmas", "christmas.json");
        File.WriteAllText(ConfigPath, config.ToJsonString());

        World.LoadGlobalScripts();
    }

    public object Controller => World.ScriptHandler.GetGlobalScripts()
        .Single(s => Path.GetFileName(s.FilePath) == "ChristmasRaid.csx").Object;

    public object? Call(string method, params object?[] args) =>
        Controller.GetType().GetMethod(method)!.Invoke(Controller, args);

    public T Get<T>(string property) => (T)Controller.GetType().GetProperty(property)!.GetValue(Controller)!;

    public void Tick(double seconds = 1)
    {
        clock = Math.Max(clock, World.TimeNow) + (long)(seconds * Stopwatch.Frequency);
        Call("Tick", World, clock);
    }

    public void SetHour(double hour)
    {
        Map.Ambience.SetTimeOfDay(hour, World.TimeNow);
        Map.OnHourChanged(Map.Ambience.WholeHour(World.TimeNow)!.Value, World);
    }

    public TestWorldFixture.CapturingPlayer PlayerAt(int x, int y, string name = "Defender")
    {
        var player = Fixture.CommandPlayerOn(Map, x, y, name);
        player.MaxStats.HP = 100000;
        player.CurrentHP = player.MaxHP;
        Map.AddPlayer(player, World);
        Map.SetCharacter(player, x, y);
        return player;
    }

    public List<NPC> Npcs(int templateId) =>
        Map.NPCs.Where(n => n.NPCTemplateID == templateId && n.State == NPC.States.Alive).ToList();

    public NPC Tree(int houseIndex) => Get<IReadOnlyDictionary<int, NPC>>("Trees")[houseIndex];

    public void MoveAll(int rounds = 1)
    {
        for (int i = 0; i < rounds; i++)
            foreach (var npc in Map.NPCs.Where(n => n.State == NPC.States.Alive && n.NPCTemplateID != TreeId).ToList())
                if (npc.State == NPC.States.Alive) npc.OnMoveEvent(World);
    }

    public void Teleport(NPC npc, int x, int y) => npc.MoveTo(World, x, y);

    public void Hit(NPC npc, Player attacker, long damage) => npc.Attacked(attacker, damage, World);

    public long Presents(Player player) => player.Inventory.GetItemCount(PresentId);

    public void Dispose() => Fixture.Dispose();

    private static JsonObject DefaultConfig() => JsonNode.Parse(JsonSerializer.Serialize(new
    {
        raid = new
        {
            enabled = true,
            map = MapId,
            nextWaveDelaySeconds = 5,
            waveTimeoutSeconds = 600,
            housesPerWave = new { perPlayers = 3, min = 1, max = 1 },
            groups = new[] { new { fromWave = 1, raiders = new[] { 1, 1 }, torchbearers = new[] { 0, 0 }, shamans = new[] { 0, 0 } } },
            mobs = new Dictionary<string, object>
            {
                ["raider"] = new { template = RaiderId, capPerHit = Cap, hits = 5, hitPercent = 0.04 },
                ["torchbearer"] = new { template = TorchbearerId, capPerHit = Cap, hits = 4, hitPercent = 0.08 },
                ["shaman"] = new { template = ShamanId, capPerHit = Cap, hits = 3 },
                ["snatcher"] = new { template = SnatcherId, capPerHit = Cap, hits = 3 },
                ["captain"] = new { template = CaptainId, capPerHit = Cap, hits = 20 },
            },
            snatcher = new { range = 2, attackSeconds = 1, fleeMoveSeconds = 0.2, blinkStuckSeconds = 0, blinkCooldownSeconds = 0, blinkTiles = 4 },
            escort = new { leashTiles = 3, treeGuardTiles = 3, catchUpSeconds = 0, blinkCooldownSeconds = 0 },
            reach = new { tiles = 4, fleeingTiles = 6 },
            shaman = new { healHits = 1, healSeconds = 1 },
            tree = new { template = TreeId, seconds = 3, stageBodies = new[] { 501, 502, 503 } },
            presents = new
            {
                item = PresentId,
                kill = new Dictionary<string, int[]> { ["snatcher"] = new[] { 0, 0 }, ["raider"] = new[] { 0, 0 } },
                caughtSnatcher = 3, savedHouseEach = 6, townHeldBonus = 5, partyAssistTiles = 10,
            },
            houses = new[]
            {
                new { name = "the Baker's house", door = new[] { 20, 20 }, tree = new[] { 20, 17 }, lightGroup = "h1" },
                new { name = "the Tinker's shop", door = new[] { 30, 30 }, tree = new[] { 30, 27 }, lightGroup = "h2" },
            },
            entries = new[] { new[] { 20, 30 } },
            exits = new[] { new[] { 20, 38 } },
        },
    }))!.AsObject();

    public static string ShippedDataDirectory
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, "Goose", "Data", "Illutia");
                if (Directory.Exists(candidate)) return candidate;
                directory = directory.Parent;
            }
            throw new DirectoryNotFoundException("Goose/Data/Illutia not found");
        }
    }
}
