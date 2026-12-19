#load "../Global/Christmas/ChristmasConfig.csx"
using System;
using System.Text.Json;
using Goose;
using Goose.Quests;
using Goose.Scripting;

public class ChristmasTreeGiven : BaseQuestScript
{
    public override bool IsMet(QuestRequirement requirement, Player player, GameWorld world) =>
        Given(player, world) >= Count(requirement);

    public override string GetProgressText(QuestRequirement requirement, Player player, GameWorld world)
    {
        long count = Count(requirement);
        return $"Presents given to a Christmas tree ({Math.Min(Given(player, world), count)}/{count})";
    }

    private static long Given(Player player, GameWorld world)
    {
        var cfg = ChristmasConfig.Get(world).Goal;
        if (cfg.Goal <= 0 || world.CommunityGoals.CurrentRun(cfg.Goal) is not { } run ||
            !run.Contributions.TryGetValue(player.PlayerID, out var contribution))
            return 0;
        return contribution.Amounts.TryGetValue(cfg.Key, out var amount) ? amount : 0;
    }

    private static long Count(QuestRequirement requirement)
    {
        if (string.IsNullOrWhiteSpace(requirement.ScriptParams)) return 1;
        try
        {
            using var document = JsonDocument.Parse(requirement.ScriptParams);
            return document.RootElement.TryGetProperty("count", out var count) && count.TryGetInt64(out var n) && n > 0 ? n : 1;
        }
        catch (JsonException)
        {
            return 1;
        }
    }
}

return typeof(ChristmasTreeGiven);
