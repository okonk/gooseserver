using System.Reflection;
using Goose.Events;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChristmasItemSweepTests
{
    private const int Wreath = 965;
    private const int Totem = 955;
    private const int Sword = 50;

    private sealed class Kit : IDisposable
    {
        public TestWorldFixture Fixture { get; } = new();
        public GameWorld World => Fixture.World;
        public Map Map { get; }

        public Kit()
        {
            var scripts = Path.Combine(Fixture.DataDirectory, "Scripts");
            Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
            Directory.CreateDirectory(Path.Combine(scripts, "Map"));
            foreach (var file in new[] { "Global/Christmas/ChristmasItemSweep.csx", "Map/ChristmasMap.csx" })
                File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);

            Fixture.AddBaseItemTemplate(Wreath, "Hollyguard Wreath", ItemTemplate.UseTypes.Armor, t => t.Slot = ItemTemplate.ItemSlots.Shield);
            Fixture.AddBaseItemTemplate(Totem, "Goblin War Totem", ItemTemplate.UseTypes.NoUse, t => t.Slot = ItemTemplate.ItemSlots.Misc);
            Fixture.AddBaseItemTemplate(Sword, "Sword", ItemTemplate.UseTypes.Weapon);

            Map = Fixture.AddBaseMap(66, "Frostfang Pass", 20, 20);
            Map.Script = World.ScriptHandler.GetScript<IMapScript>("Scripts/Map/ChristmasMap.csx");
            Map.Script.Object.OnLoad(Map, World);
        }

        public ItemTile Drop(int templateId, int x, double minutesAgo, Action<Item>? configure = null)
        {
            var item = new Item();
            item.LoadFromTemplate(World.ItemHandler.GetTemplate(templateId)!);
            configure?.Invoke(item);
            var tile = new ItemTile { X = x, Y = 5, ItemSlot = new ItemSlot { Item = item, Stack = 1 } };
            Map.AddItem(tile, World);
            tile.DroppedTime = World.TimeNow - (long)(minutesAgo * 60 * World.TimerFrequency);
            return tile;
        }

        public void RunSweep()
        {
            var queue = (PriorityQueue<Event, long>)typeof(Goose.EventHandler)
                .GetField("events", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(World.EventHandler)!;
            var pending = new List<Event>();
            while (queue.TryDequeue(out Event? ev, out _)) pending.Add(ev!);
            Assert.Single(pending.OfType<ScriptTimerEvent>()).Ready(World);
        }

        public void Dispose() => Fixture.Dispose();
    }

    [Fact]
    public void Plain_wreath_on_the_ground_for_five_minutes_is_cleared()
    {
        using var kit = new Kit();
        var old = kit.Drop(Wreath, 1, minutesAgo: 5.1);
        var fresh = kit.Drop(Wreath, 2, minutesAgo: 4);

        kit.RunSweep();

        Assert.DoesNotContain(old, kit.Map.Items);
        Assert.Contains(fresh, kit.Map.Items);
    }

    [Fact]
    public void Totem_on_the_ground_for_five_minutes_is_cleared()
    {
        using var kit = new Kit();
        var old = kit.Drop(Totem, 1, minutesAgo: 5.1);
        var fresh = kit.Drop(Totem, 2, minutesAgo: 4);

        kit.RunSweep();

        Assert.DoesNotContain(old, kit.Map.Items);
        Assert.Contains(fresh, kit.Map.Items);
    }

    [Fact]
    public void Wreaths_with_a_title_or_surname_and_other_items_are_left_alone()
    {
        using var kit = new Kit();
        var titled = kit.Drop(Wreath, 1, 10, i => i.ItemProperties[ItemProperty.TitleId] = 3);
        var surnamed = kit.Drop(Wreath, 2, 10, i => i.ItemProperties[ItemProperty.SurnameId] = 4);
        var sword = kit.Drop(Sword, 3, 10);

        kit.RunSweep();

        Assert.Contains(titled, kit.Map.Items);
        Assert.Contains(surnamed, kit.Map.Items);
        Assert.Contains(sword, kit.Map.Items);
    }

    [Fact]
    public void Sweep_keeps_running_after_each_pass()
    {
        using var kit = new Kit();
        kit.RunSweep();
        var later = kit.Drop(Wreath, 1, 6);

        kit.RunSweep();

        Assert.DoesNotContain(later, kit.Map.Items);
    }
}
