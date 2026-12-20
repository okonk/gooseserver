using System;
using System.Linq;
using Goose;

public static class BossDrops
{
    public static double Bonus(GameWorld world, ChristmasGoalConfig cfg) =>
        cfg.Tiers.Take(TreeGoal.TiersReached(cfg, TreeGoal.Total(world, cfg))).Sum(t => t.DropBonus);

    // The engine rolls drops straight after OnKilledEvent (NPC.cs), so the raised rates
    // cover this kill only and are restored on the next event tick.
    public static void Boost(NPC npc, GameWorld world)
    {
        var cfg = ChristmasConfig.Get(world).Goal;
        double bonus = Bonus(world, cfg);
        if (bonus <= 0 || npc.NPCTemplate.Drops is not { Count: > 0 } drops) return;
        var boosted = drops.Where(d => cfg.BonusDropItems.Contains(d.ItemTemplate.ID))
            .Select(d => (Drop: d, Rate: d.DropRate)).ToList();
        if (boosted.Count == 0) return;
        foreach (var (drop, rate) in boosted)
            drop.DropRate = Math.Min(100, rate + bonus);
        ScriptTimerEvent.Create(() =>
        {
            foreach (var (drop, rate) in boosted)
                drop.DropRate = rate;
        }, TimeSpan.Zero, world);
    }
}
