using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public class AdventCalendar : BaseItemScript
{
    private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

    public override bool OnUseConsumableEvent(Player player, Item item, GameWorld world)
    {
        var cfg = AdventConfig.Load(world);
        if (cfg is null)
        {
            world.Send(player, P.ServerMessage("The calendar's doors are stuck. Please report this to a GM."));
            return false;
        }

        var today = (cfg.NowUtc ?? DateTime.UtcNow).AddHours(cfg.UtcOffsetHours).Date;
        if (today < new DateTime(cfg.Year, 12, 1))
        {
            world.Send(player, P.ServerMessage("The first door opens on the 1st of December."));
            return false;
        }
        if (today.Year != cfg.Year || today.Month != 12 || !cfg.Days.TryGetValue(today.Day, out var gifts) || gifts.Length == 0)
        {
            world.Send(player, P.ServerMessage("Every door has been opened. Merry Christmas!"));
            return false;
        }

        string key = "advent." + cfg.Year;
        if (player.Properties.GetProperty<int>(key, 0) == today.Day)
        {
            world.Send(player, P.ServerMessage("You've already opened today's door. Come back tomorrow!"));
            return false;
        }

        var items = new List<(Item Item, int Count)>();
        foreach (var gift in gifts)
        {
            var template = world.ItemHandler.GetTemplate(gift.Item);
            var gifted = new Item();
            if (template is null || gift.Count <= 0 || !gifted.LoadFromTemplate(template))
            {
                log.Error("Advent calendar day {0} has an invalid gift: item {1} x{2}", today.Day, gift.Item, gift.Count);
                world.Send(player, P.ServerMessage("Today's door is stuck. Please report this to a GM."));
                return false;
            }
            items.Add((gifted, gift.Count));
        }

        int needed = items.Count(g => !StacksIntoInventory(player, g.Item, g.Count));
        if (player.Inventory.GetNumberOfFreeSlots() < needed)
        {
            world.Send(player, P.ServerMessage("You need " + needed + " free inventory slot" + (needed == 1 ? "" : "s") + " to open today's door."));
            return false;
        }

        foreach (var (gifted, count) in items)
        {
            world.ItemHandler.RollTitleAndSurname(gifted, world);
            world.ItemHandler.AddAndAssignId(gifted, world);
            player.Inventory.AddItem(gifted, count, world);
        }

        player.Properties[key] = today.Day;
        item.Description = item.Template.Description + " Last door opened: " + today.Day + ".";
        for (int i = 1; i <= world.Settings.InventorySize; i++)
            if (player.Inventory.GetSlot(i)?.Item == item) player.Inventory.SendSlot(i, world);
        string found = string.Join(" and ", items.Select(g => g.Count > 1 ? g.Count + " " + g.Item.Name : g.Item.Name));
        world.Send(player, P.ServerMessage("You open door " + today.Day + " and find " + found + "!"));
        return false;
    }

    private static bool StacksIntoInventory(Player player, Item item, int count)
    {
        var incoming = new ItemSlot { Item = item, Stack = count };
        return player.Inventory.GetInventorySlots().Any(slot => slot is not null && slot.CanStack(incoming, count));
    }
}

public class AdventConfig
{
    public int Year { get; set; }
    public double UtcOffsetHours { get; set; }
    // Lets a GM test a given day on a test server; leave null in production.
    public DateTime? NowUtc { get; set; }
    public Dictionary<int, AdventGift[]> Days { get; set; } = new();

    private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

    public static AdventConfig? Load(GameWorld world)
    {
        string path = world.Settings.DataPathAbsolute + "/Scripts/Global/Christmas/advent.json";
        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true,
            };
            var cfg = JsonSerializer.Deserialize<AdventConfig>(File.ReadAllText(path), options);
            if (cfg is null || cfg.Year <= 0 || cfg.Days is null) throw new InvalidDataException("missing year or days");
            return cfg;
        }
        catch (Exception e)
        {
            log.Error(e, "Advent calendar config {0} failed to load", path);
            return null;
        }
    }
}

public class AdventGift
{
    public int Item { get; set; }
    public int Count { get; set; } = 1;
}

return typeof(AdventCalendar);
