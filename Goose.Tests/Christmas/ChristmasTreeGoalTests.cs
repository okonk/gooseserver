using System.Text.Json;
using Goose.CommunityGoals;
using Goose.Quests;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChristmasTreeGoalTests : IDisposable
{
    private const int TreeId = 94001;
    private readonly TestWorldFixture fixture = new();
    private readonly ICommunityGoalScript script;
    private readonly Map town;
    private readonly Map minita;
    private readonly TestWorldFixture.CapturingPlayer listener;

    public ChristmasTreeGoalTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "CommunityGoal"));
        Directory.CreateDirectory(Path.Combine(scripts, "Quest"));
        foreach (var file in new[] { "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "CommunityGoal/ChristmasTreeGoal.csx", "Quest/ChristmasTreeGiven.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        File.WriteAllText(Path.Combine(scripts, "Global", "Christmas", "christmas.json"), JsonSerializer.Serialize(new
        {
            goal = new
            {
                goal = 3, key = "presents", template = TreeId,
                stageBodies = new[] { 20001, 20002, 20003, 20004, 20005 },
                tiers = new[]
                {
                    new { at = 100, xpBonus = 0.5, message = "Tier one!" },
                    new { at = 200, xpBonus = 0.0, message = "Tier two!" },
                    new { at = 300, xpBonus = 0.25, message = "Tier three!" },
                    new { at = 400, xpBonus = 0.0, message = "Tier four!" },
                },
            },
        }));

        town = fixture.AddBaseMap(65, "XMas town", 60, 60);
        minita = fixture.AddBaseMap(1, "Minita", 60, 60);
        var template = fixture.AddNpcTemplate(TreeId, "Great Christmas Tree", t => { t.BodyID = 20001; t.MoveSpeed = 0; });
        fixture.SpawnNpc(town, 50, 50, template, true);
        fixture.SpawnNpc(minita, 51, 47, template, true);
        listener = fixture.CommandPlayerOn(town, 48, 48);
        town.AddPlayer(listener, fixture.World);
        fixture.AddOnlinePlayer(listener);

        script = fixture.World.ScriptHandler.GetScript<ICommunityGoalScript>("Scripts/CommunityGoal/ChristmasTreeGoal.csx").Object;
    }

    public void Dispose() => fixture.Dispose();

    private static (CommunityGoal Goal, CommunityGoalRun Run) Goal(long total)
    {
        const string props = "{\"requirements\":[{\"key\":\"presents\",\"type\":\"Item\",\"item\":952,\"label\":\"Stolen Presents\"}]}";
        var goal = new CommunityGoal { Id = 3, Name = "The Christmas Tree", PropertiesJson = props, Definition = CommunityGoalDefinitionParser.Parse(props) };
        var run = new CommunityGoalRun { GoalId = 3, Run = 1, StartedAt = DateTime.UtcNow };
        run.Totals["presents"] = total;
        return (goal, run);
    }

    private void Contribute(long total)
    {
        var (goal, run) = Goal(total);
        script.OnContributed(goal, run, null, "presents", total, fixture.World);
    }

    private IEnumerable<NPC> Trees() => new[] { town, minita }.SelectMany(m => m.NPCs).Where(n => n.NPCTemplateID == TreeId);

    [Fact]
    public void First_tier_grows_both_trees_and_adds_half_again_experience()
    {
        Contribute(150);

        Assert.All(Trees(), t => Assert.Equal(20002, t.CurrentBodyID));
        Assert.Equal(1.5, fixture.World.ExperienceModifier);
        Assert.Contains(listener.Sent, s => s.Contains("Tier one!"));
        Assert.Contains(listener.Sent, s => s.StartsWith("CHP"));
    }

    [Fact]
    public void Below_the_first_tier_nothing_changes()
    {
        Contribute(99);

        Assert.All(Trees(), t => Assert.Equal(20001, t.CurrentBodyID));
        Assert.Equal(1.0, fixture.World.ExperienceModifier);
        Assert.DoesNotContain(listener.Sent, s => s.Contains("[Event]"));
    }

    [Fact]
    public void Crossing_several_tiers_at_once_announces_each_and_stacks_bonuses()
    {
        Contribute(350);

        Assert.All(Trees(), t => Assert.Equal(20004, t.CurrentBodyID));
        Assert.Equal(1.75, fixture.World.ExperienceModifier);
        Assert.Contains(listener.Sent, s => s.Contains("Tier two!"));
        Assert.Contains(listener.Sent, s => s.Contains("Tier three!"));
    }

    [Fact]
    public void A_tier_is_only_announced_once()
    {
        Contribute(150);
        listener.Sent.Clear();

        Contribute(160);

        Assert.DoesNotContain(listener.Sent, s => s.Contains("Tier one!"));
    }

    [Fact]
    public void The_last_tier_shows_the_final_tree()
    {
        Contribute(1000);

        Assert.All(Trees(), t => Assert.Equal(20005, t.CurrentBodyID));
        var (goal, run) = Goal(1000);
        Assert.Contains("complete", script.GetSummaryText(goal, run, fixture.World));
    }

    [Fact]
    public void Summary_names_the_next_tier()
    {
        var (goal, run) = Goal(150);

        Assert.Contains("grows again at 200 presents", script.GetSummaryText(goal, run, fixture.World));
    }

    private QuestRequirement GivenRequirement() => new()
    {
        Type = RequirementType.Script,
        ScriptParams = "{\"count\": 10}",
    };

    private void Gave(Player player, long presents)
    {
        var (goal, run) = Goal(presents);
        var contribution = new Contribution { PlayerId = player.PlayerID, LastAt = DateTime.UtcNow };
        contribution.Amounts["presents"] = presents;
        fixture.World.CommunityGoals.LoadDefinitionRows(new[] { goal }, fixture.World);
        fixture.World.CommunityGoals.LoadStateRows(new[] { run }, new[] { (3, 1, contribution) }, Array.Empty<WorldFlag>());
    }

    [Fact]
    public void Tree_quest_counts_presents_the_player_gave()
    {
        var quest = fixture.World.ScriptHandler.GetScript<IQuestScript>("Scripts/Quest/ChristmasTreeGiven.csx").Object;
        Gave(listener, 7);

        Assert.False(quest.IsMet(GivenRequirement(), listener, fixture.World));
        Assert.Equal("Presents given to a Christmas tree (7/10)", quest.GetProgressText(GivenRequirement(), listener, fixture.World));

        Gave(listener, 12);

        Assert.True(quest.IsMet(GivenRequirement(), listener, fixture.World));
    }

    [Fact]
    public void Tree_quest_is_unmet_before_any_presents()
    {
        var quest = fixture.World.ScriptHandler.GetScript<IQuestScript>("Scripts/Quest/ChristmasTreeGiven.csx").Object;

        Assert.False(quest.IsMet(GivenRequirement(), listener, fixture.World));
    }
}
