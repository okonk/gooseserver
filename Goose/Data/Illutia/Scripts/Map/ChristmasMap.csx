#load "../Global/Christmas/ChristmasItemSweep.csx"
using Goose;
using Goose.Scripting;

public class ChristmasMap : BaseMapScript
{
    public override void OnLoad(Map map, GameWorld world)
    {
        ChristmasItemSweep.Start(map, world);
    }
}

return typeof(ChristmasMap);
