using System.Text.Json;
using Goose.CommunityGoals;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ModifierRollsTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly Map christmasMap;
    private readonly Map otherMap;
    private readonly NPCTemplate template;
    private readonly IGlobalScript script;

    public ModifierRollsTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        foreach (var file in new[] { "Global/ChristmasTree.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/ModifierRolls.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        File.WriteAllText(Path.Combine(scripts, "Global", "Christmas", "christmas.json"), JsonSerializer.Serialize(new
        {
            goal = new
            {
                goal = 3, key = "presents", template = 0,
                tiers = new[]
                {
                    new { at = 100, modifierRollChance = 0.0, message = "One" },
                    new { at = 200, modifierRollChance = 1.0, message = "Two" },
                    new { at = 300, modifierRollChance = 0.0, message = "Three" },
                },
                modifierRollMaps = new[] { 66 },
            },
        }));

        fixture.World.Settings.ItemTitleChancePercent = 0.5;
        fixture.World.Settings.ItemSurnameChancePercent = 0.4;
        christmasMap = fixture.AddBaseMap(66, "Frostfang Pass", 20, 20);
        otherMap = fixture.AddBaseMap(1, "Town", 20, 20);
        template = fixture.AddNpcTemplate(98546, "Frostfang Wolf", t => t.AggroRange = 0);
        script = fixture.World.ScriptHandler.GetScript<IGlobalScript>("Scripts/Global/ChristmasTree.csx").Object;
    }

    public void Dispose() => fixture.Dispose();

    private (double Title, double Surname) Chances =>
        (fixture.World.Settings.ItemTitleChancePercent, fixture.World.Settings.ItemSurnameChancePercent);

    private void Presents(long total)
    {
        const string props = "{\"requirements\":[{\"key\":\"presents\",\"type\":\"Item\",\"item\":952,\"label\":\"Stolen Presents\"}]}";
        var goal = new CommunityGoal { Id = 3, Name = "The Christmas Tree", PropertiesJson = props, Definition = CommunityGoalDefinitionParser.Parse(props) };
        var run = new CommunityGoalRun { GoalId = 3, Run = 1, StartedAt = DateTime.UtcNow };
        run.Totals["presents"] = total;
        fixture.World.CommunityGoals.LoadDefinitionRows(new[] { goal }, fixture.World);
        fixture.World.CommunityGoals.LoadStateRows(new[] { run }, Array.Empty<(int, int, Contribution)>(), Array.Empty<WorldFlag>());
    }

    private void KillOn(Map map, int x = 10)
    {
        var npc = fixture.SpawnNpc(map, x, 10, template);
        script.OnNPCKilled(npc, npc, Array.Empty<Player>(), fixture.World);
    }

    [Fact]
    public void Chances_stay_normal_before_the_tier()
    {
        Presents(150);
        KillOn(christmasMap);
        Assert.Equal((0.5, 0.4), Chances);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(350)]
    public void Reached_tier_raises_both_chances_until_the_next_tick(long total)
    {
        Presents(total);
        KillOn(christmasMap);
        Assert.Equal((1.0, 1.0), Chances);

        fixture.World.EventHandler.Update(fixture.World);
        Assert.Equal((0.5, 0.4), Chances);
    }

    [Fact]
    public void Several_kills_in_one_tick_still_restore_the_normal_chances()
    {
        Presents(200);
        KillOn(christmasMap, 10);
        KillOn(christmasMap, 11);
        KillOn(christmasMap, 12);
        Assert.Equal((1.0, 1.0), Chances);

        fixture.World.EventHandler.Update(fixture.World);
        Assert.Equal((0.5, 0.4), Chances);
    }

    [Fact]
    public void Kill_on_another_map_in_the_same_tick_rolls_at_the_normal_chances()
    {
        Presents(200);
        KillOn(christmasMap);
        KillOn(otherMap);
        Assert.Equal((0.5, 0.4), Chances);
    }

    [Fact]
    public void Shipped_config_raises_the_chance_on_a_tier_and_lists_the_christmas_maps()
    {
        var path = Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", "Global", "Christmas", "christmas.json");
        using var json = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var goal = json.RootElement.GetProperty("goal");

        Assert.Equal(new[] { 65, 66, 67, 68 }, goal.GetProperty("modifierRollMaps").EnumerateArray().Select(m => m.GetInt32()));
        Assert.Contains(goal.GetProperty("tiers").EnumerateArray(), t => t.TryGetProperty("modifierRollChance", out var c) && c.GetDouble() == 1);
    }
}
