using System;
using System.Linq;
using Goose;
using Goose.Events;

public sealed class ModifierRolls
{
    private (double Title, double Surname)? normal;

    public static double Chance(GameWorld world, ChristmasGoalConfig cfg) =>
        cfg.Tiers.Take(TreeGoal.TiersReached(cfg, TreeGoal.Total(world, cfg)))
            .Select(t => t.ModifierRollChance).DefaultIfEmpty(0).Max();

    // The engine rolls drops straight after OnNPCKilled (NPC.cs), so the raised chance covers
    // this kill only. Restoring first keeps back-to-back kills from saving a raised value.
    public void Apply(NPC npc, GameWorld world)
    {
        Restore(world);
        var cfg = ChristmasConfig.Get(world).Goal;
        if (!cfg.ModifierRollMaps.Contains(npc.Map.ID)) return;
        double chance = Chance(world, cfg);
        if (chance <= 0) return;

        var settings = world.Settings;
        normal = (settings.ItemTitleChancePercent, settings.ItemSurnameChancePercent);
        settings.ItemTitleChancePercent = Math.Max(settings.ItemTitleChancePercent, chance);
        settings.ItemSurnameChancePercent = Math.Max(settings.ItemSurnameChancePercent, chance);
        ScriptTimerEvent.Create(() => Restore(world), TimeSpan.Zero, world);
    }

    private void Restore(GameWorld world)
    {
        if (normal is not { } saved) return;
        normal = null;
        world.Settings.ItemTitleChancePercent = saved.Title;
        world.Settings.ItemSurnameChancePercent = saved.Surname;
    }
}
