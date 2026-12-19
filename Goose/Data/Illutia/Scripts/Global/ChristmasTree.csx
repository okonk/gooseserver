#load "Christmas/ChristmasConfig.csx"
#load "Christmas/TreeGoal.csx"
using System;
using Goose;
using Goose.Scripting;

public class ChristmasTree : BaseGlobalScript
{
    private static readonly TimeSpan StartupDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan RefreshPeriod = TimeSpan.FromSeconds(30);

    public override void OnLoaded(GameWorld world)
    {
        ScriptTimerEvent.Create(() => TreeGoal.Apply(world, announce: false), StartupDelay, world);

        // Trees that respawn come back with their template body, so the stage is re-applied.
        ScriptTimerEvent? timer = null;
        timer = ScriptTimerEvent.Create(() =>
        {
            try
            {
                var cfg = ChristmasConfig.Get(world).Goal;
                TreeGoal.SetStage(world, cfg, TreeGoal.TiersReached(cfg, TreeGoal.Total(world, cfg)));
            }
            finally
            {
                timer!.Reschedule(RefreshPeriod, world);
            }
        }, RefreshPeriod, world);
    }
}

return typeof(ChristmasTree);
