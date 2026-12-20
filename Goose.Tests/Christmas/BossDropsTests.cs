using System.Text.Json;
using Goose.CommunityGoals;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class BossDropsTests : IDisposable
{
    private const int HornsId = 98968, GoldId = 98001;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPCTemplate template;

    public BossDropsTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/ChristmasBoss.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "NPC/ChristmasBoss.csx", "NPC/ChristmasRaidMob.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        File.WriteAllText(Path.Combine(scripts, "Global", "Christmas", "christmas.json"), JsonSerializer.Serialize(new
        {
            goal = new
            {
                goal = 3, key = "presents", template = 0,
                stageBodies = Array.Empty<int>(),
                tiers = new[]
                {
                    new { at = 100, xpBonus = 0.0, dropBonus = 0.0, message = "One" },
                    new { at = 200, xpBonus = 0.0, dropBonus = 10.0, message = "Two" },
                },
                bonusDropItems = new[] { HornsId },
            },
        }));

        map = fixture.AddBaseMap(67, "Krampus Lair", 30, 30);
        var horns = fixture.AddBaseItemTemplate(HornsId, "Krampus Horns", ItemTemplate.UseTypes.Armor);
        var gold = fixture.AddBaseItemTemplate(GoldId, "Gold", ItemTemplate.UseTypes.NoUse);
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/ChristmasBoss.csx");
        template = fixture.AddNpcTemplate(98565, "Krampus", t =>
        {
            t.Script = script;
            t.AggroRange = 0;
            t.Drops = [
                new NPCDropInfo { ItemTemplate = horns, DropRate = 5, Stack = 1 },
                new NPCDropInfo { ItemTemplate = gold, DropRate = 20, Stack = 5000, MaxStack = 100000 },
            ];
        });
    }

    public void Dispose() => fixture.Dispose();

    private void Presents(long total)
    {
        const string props = "{\"requirements\":[{\"key\":\"presents\",\"type\":\"Item\",\"item\":952,\"label\":\"Stolen Presents\"}]}";
        var goal = new CommunityGoal { Id = 3, Name = "The Christmas Tree", PropertiesJson = props, Definition = CommunityGoalDefinitionParser.Parse(props) };
        var run = new CommunityGoalRun { GoalId = 3, Run = 1, StartedAt = DateTime.UtcNow };
        run.Totals["presents"] = total;
        fixture.World.CommunityGoals.LoadDefinitionRows(new[] { goal }, fixture.World);
        fixture.World.CommunityGoals.LoadStateRows(new[] { run }, Array.Empty<(int, int, Contribution)>(), Array.Empty<WorldFlag>());
    }

    private (double Horns, double Gold) Killed() => KilledAs("Scripts/NPC/ChristmasBoss.csx");

    private (double Horns, double Gold) KilledAs(string script)
    {
        template.Script = fixture.World.ScriptHandler.GetScript<INPCScript>(script);
        var boss = fixture.SpawnNpc(map, 10, 10, template);
        boss.Script!.Object.OnKilledEvent(boss, boss, fixture.World);
        return (template.Drops![0].DropRate, template.Drops[1].DropRate);
    }

    [Fact]
    public void Trophy_keeps_its_base_rate_before_the_bonus_tier()
    {
        Presents(150);

        Assert.Equal((5, 20), Killed());
    }

    [Fact]
    public void Bonus_tier_raises_only_the_trophy_for_that_kill()
    {
        Presents(250);

        Assert.Equal((15, 20), Killed());

        fixture.World.EventHandler.Update(fixture.World);

        Assert.Equal(5, template.Drops![0].DropRate);
    }

    [Fact]
    public void Raid_captain_gets_the_bonus_too()
    {
        Presents(250);

        Assert.Equal((15, 20), KilledAs("Scripts/NPC/ChristmasRaidMob.csx"));
    }
}
