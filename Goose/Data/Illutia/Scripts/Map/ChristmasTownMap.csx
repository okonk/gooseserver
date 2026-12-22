#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/HallDoors.csx"
#load "../Global/Christmas/ChristmasItemSweep.csx"
using Goose;
using Goose.Scripting;

public class ChristmasTownMap : BaseMapScript
{
    private static RaidShelterConfig Shelter(GameWorld world) => ChristmasConfig.Get(world).Raid.Shelter;

    private RaidShelterConfig loading = new();

    public override void OnLoad(Map map, GameWorld world)
    {
        map.ScriptStore = new MapScriptData();
        loading = Shelter(world);
        ChristmasItemSweep.Start(map, world);
    }

    public override void OnLoadTile(Map map, int x, int y, int layerNumber, int graphic, short sheet, int flags, GameWorld world)
    {
        HallDoors.Capture(map, loading, x, y, graphic, sheet, flags);
    }

    public override void OnPlayerEntered(Map map, Player player, GameWorld world)
    {
        HallDoors.SendState(map, Shelter(world), player, world);
    }
}

return typeof(ChristmasTownMap);
