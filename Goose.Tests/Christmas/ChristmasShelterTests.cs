using System.Text.Json.Nodes;
using Goose.Scripting;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChristmasShelterTests
{
    private const int CookId = 95201;
    private static readonly (int X, int Y) Spot = (6, 34);

    private static ChristmasRaidKit Kit() => new(raid => raid["shelter"] = JsonNode.Parse("""
        {
          "townspeople": [ { "npc": 95201, "spot": [6, 34] } ],
          "hall": [2, 30, 12, 38],
          "outside": [6, 26],
          "doors": [[6, 29], [7, 29]],
          "doorTiles": [
            { "tile": [6, 28], "layer": 3, "graphic": [1, 30049] },
            { "tile": [6, 29], "layer": 2, "graphic": [423621, 2307] },
            { "tile": [7, 29], "layer": 2, "graphic": [423621, 2307] }
          ],
          "closeAfterSeconds": 30,
          "closedMessage": "The doors are barred.",
          "openedMessage": "The doors open."
        }
        """));

    private static NPC Cook(ChristmasRaidKit kit, int x, int y)
    {
        var script = kit.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/Townsperson.csx");
        var template = kit.Fixture.AddNpcTemplate(CookId, "Tilly", t =>
        {
            t.Script = script;
            t.CanMove = false;
        });
        return kit.Fixture.SpawnNpc(kit.Map, x, y, template);
    }

    private static void Wall(ChristmasRaidKit kit, int x, int y) => kit.Map.SetTile(x, y, new BlockedTile());

    private static bool DoorsShut(ChristmasRaidKit kit) =>
        kit.Map.GetTile(6, 29) is BlockedTile && kit.Map.GetTile(7, 29) is BlockedTile;

    private static void Walk(ChristmasRaidKit kit, NPC npc, int steps)
    {
        for (int i = 0; i < steps; i++) npc.OnMoveEvent(kit.World);
    }

    [Fact]
    public void Townspeople_run_to_the_hall_at_nightfall_and_the_doors_shut_once_everyone_is_in()
    {
        using var kit = Kit();
        var cook = Cook(kit, 20, 10);
        var watcher = kit.PlayerAt(30, 5, "Watcher");

        kit.SetHour(21);
        kit.Tick();
        Walk(kit, cook, 60);

        Assert.Equal(Spot, (cook.MapX, cook.MapY));
        Assert.False(DoorsShut(kit));

        kit.Tick();

        Assert.True(DoorsShut(kit));
        Assert.Contains(watcher.Sent, s => s.Contains("The doors are barred."));
    }

    [Fact]
    public void Stragglers_are_moved_inside_when_the_doors_shut_on_time()
    {
        using var kit = Kit();
        var cook = Cook(kit, 20, 10);

        kit.SetHour(21);
        kit.Tick();
        kit.Tick(31);

        Assert.True(DoorsShut(kit));
        Assert.Equal(Spot, (cook.MapX, cook.MapY));
    }

    [Fact]
    public void Players_inside_the_hall_are_put_outside_when_the_doors_shut_and_after_logging_in()
    {
        using var kit = Kit();
        Cook(kit, 20, 10);
        var inside = kit.PlayerAt(10, 36, "Inside");

        kit.SetHour(21);
        kit.Tick();
        kit.Tick(31);

        Assert.False(HallContains(inside));
        Assert.InRange(inside.MapY, 22, 30);

        var late = kit.PlayerAt(4, 32, "Late");
        kit.Tick();

        Assert.False(HallContains(late));
    }

    [Fact]
    public void Closed_doors_show_the_door_graphic_to_players()
    {
        using var kit = Kit();
        Cook(kit, 20, 10);
        var data = new MapScriptData();
        foreach (var (x, y) in new[] { (6, 28), (6, 29), (7, 29) })
        {
            var tile = new DynamicTile(x, y, 0);
            tile.LayerInfo.AddRange([421900, 2290, 0, 0, 0, 0, 0, 0, 0, 0]);
            data.SetDynamicTile(x, y, kit.Map.Width, tile);
        }
        kit.Map.ScriptStore = data;
        var watcher = kit.PlayerAt(30, 5, "Watcher");

        kit.SetHour(21);
        kit.Tick();
        kit.Tick(31);

        Assert.Contains(watcher.Sent, s => s.Contains("TUP6,29,421900,2290,0,0,423621,2307,0,0,0,0,2"));
        Assert.Contains(watcher.Sent, s => s.Contains("TUP7,29,421900,2290,0,0,423621,2307,0,0,0,0,2"));
        Assert.Contains(watcher.Sent, s => s.Contains("TUP6,28,421900,2290,0,0,0,0,1,30049,0,0,0"));

        kit.SetHour(6);

        Assert.Contains(watcher.Sent, s => s.Contains("TUP6,29,421900,2290,0,0,0,0,0,0,0,0,0"));
    }

    [Fact]
    public void At_dawn_the_doors_open_and_townspeople_walk_home()
    {
        using var kit = Kit();
        var cook = Cook(kit, 20, 10);
        var watcher = kit.PlayerAt(30, 5, "Watcher");
        kit.SetHour(21);
        kit.Tick();
        kit.Tick(31);

        kit.SetHour(6);
        Walk(kit, cook, 60);

        Assert.False(DoorsShut(kit));
        Assert.Equal((20, 10), (cook.MapX, cook.MapY));
        Assert.Contains(watcher.Sent, s => s.Contains("The doors open."));
    }

    [Fact]
    public void A_stall_keeper_hops_over_the_counter_both_ways()
    {
        using var kit = Kit();
        for (int x = 19; x <= 21; x++)
        {
            Wall(kit, x, 9);
            Wall(kit, x, 11);
        }
        Wall(kit, 19, 10);
        Wall(kit, 21, 10);
        var cook = Cook(kit, 20, 10);

        kit.SetHour(21);
        kit.Tick();
        Walk(kit, cook, 60);

        Assert.Equal(Spot, (cook.MapX, cook.MapY));

        kit.Tick();
        kit.SetHour(6);
        Walk(kit, cook, 60);

        Assert.Equal((20, 10), (cook.MapX, cook.MapY));
    }

    [Fact]
    public void Town_map_script_remembers_the_doorway_and_shows_late_joiners_the_shut_doors()
    {
        using var kit = Kit();
        var scripts = Path.Combine(kit.Fixture.DataDirectory, "Scripts", "Map");
        Directory.CreateDirectory(scripts);
        File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", "Map", "ChristmasTownMap.csx"),
            Path.Combine(scripts, "ChristmasTownMap.csx"), overwrite: true);
        var script = kit.World.ScriptHandler.GetScript<IMapScript>("Scripts/Map/ChristmasTownMap.csx")!.Object;
        script.OnLoad(kit.Map, kit.World);
        foreach (var x in new[] { 6, 7, 8 })
            for (int layer = 0; layer < 5; layer++)
                script.OnLoadTile(kit.Map, x, 29, layer, layer == 0 ? 421900 : 0, (short)(layer == 0 ? 2290 : 0), 0, kit.World);
        Cook(kit, 20, 10);
        kit.SetHour(21);
        kit.Tick();
        kit.Tick(31);

        var late = kit.Fixture.CommandPlayerOn(kit.Map, 30, 5, "Late");
        script.OnPlayerEntered(kit.Map, late, kit.World);

        Assert.Contains(late.Sent, s => s.Contains("TUP6,29,421900,2290,0,0,423621,2307,0,0,0,0,2"));
        Assert.Contains(late.Sent, s => s.Contains("TUP7,29,"));
        Assert.DoesNotContain(late.Sent, s => s.Contains("TUP8,29,"));
    }

    private static bool HallContains(Player p) => p.MapX >= 2 && p.MapX <= 12 && p.MapY >= 30 && p.MapY <= 38;
}
