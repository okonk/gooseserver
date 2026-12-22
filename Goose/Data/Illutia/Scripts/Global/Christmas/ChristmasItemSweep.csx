using System;
using System.Linq;
using Goose;
using Goose.Events;

public static class ChristmasItemSweep
{
    public static readonly int[] Swept = [955, 965, 966, 967];
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);
    public static readonly TimeSpan Period = TimeSpan.FromSeconds(15);

    public static void Start(Map map, GameWorld world)
    {
        ScriptTimerEvent? timer = null;
        timer = ScriptTimerEvent.Create(() =>
        {
            try
            {
                Sweep(map, world);
            }
            finally
            {
                timer!.Reschedule(Period, world);
            }
        }, Period, world);
    }

    public static void Sweep(Map map, GameWorld world)
    {
        long cutoff = world.TimeNow - (long)(Lifetime.TotalSeconds * world.TimerFrequency);
        var expired = map.Items.Where(tile => tile.DroppedTime <= cutoff && IsSweepable(tile.ItemSlot.Item)).ToList();
        foreach (var tile in expired)
            map.RemoveItem(tile, world);
    }

    public static bool IsSweepable(Item item) =>
        Swept.Contains(item.TemplateID)
        && !item.HasProperty(ItemProperty.TitleId)
        && !item.HasProperty(ItemProperty.SurnameId);
}
