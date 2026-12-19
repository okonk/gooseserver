#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
using Goose;
using Goose.CommunityGoals;
using Goose.Scripting;

public class ChristmasTreeGoal : BaseCommunityGoalScript
{
    public override void OnContributed(CommunityGoal goal, CommunityGoalRun run, Player? player, string key, long amount, GameWorld world)
    {
        var cfg = ChristmasConfig.Get(world).Goal;
        TreeGoal.Apply(world, cfg, run.Totals.TryGetValue(cfg.Key, out var total) ? total : 0, announce: true);
    }

    public override string GetSummaryText(CommunityGoal goal, CommunityGoalRun run, GameWorld world)
    {
        var cfg = ChristmasConfig.Get(world).Goal;
        return base.GetSummaryText(goal, run, world) + ". " + TreeGoal.NextTierText(cfg, run.Totals.TryGetValue(cfg.Key, out var total) ? total : 0);
    }
}

return typeof(ChristmasTreeGoal);
