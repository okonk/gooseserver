using Goose.Events;
using Goose.Quests;
using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class WarpRewardTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly IQuestScript script;

    public WarpRewardTests()
    {
        var dir = Path.Combine(fixture.DataDirectory, "Scripts", "Quest");
        Directory.CreateDirectory(dir);
        File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", "Quest", "WarpReward.csx"), Path.Combine(dir, "WarpReward.csx"), overwrite: true);
        script = fixture.World.ScriptHandler.GetScript<IQuestScript>("Scripts/Quest/WarpReward.csx")!.Object;
    }

    public void Dispose() => fixture.Dispose();

    private static QuestReward Reward(string json) => new() { Id = 1, Type = RewardType.Script, ScriptParams = json };

    [Fact]
    public void Warps_to_the_configured_tile_with_a_message()
    {
        var pass = fixture.AddBaseMap(66, "Frostfang Pass", 40, 40);
        var workshop = fixture.AddBaseMap(67, "Santas Workshop", 60, 60);
        var player = fixture.CommandPlayerOn(pass, 5, 5, "Scout");
        pass.AddPlayer(player, fixture.World);
        var reward = Reward("{\"map\": 67, \"x\": 32, \"y\": 41, \"message\": \"The doors creak open.\"}");

        Assert.Null(script.CanComplete(reward, player, fixture.World));
        script.GiveReward(reward, null!, player, fixture.World);
        fixture.World.EventHandler.AddEvent(new DoneLoadingMapEvent { Player = player, Ticks = fixture.World.TimeNow });
        fixture.World.EventHandler.Update(fixture.World);

        Assert.Equal(workshop, player.Map);
        Assert.Equal((32, 41), (player.MapX, player.MapY));
        Assert.Contains(player.Sent, s => s.Contains("The doors creak open."));
    }

    [Fact]
    public void Refuses_when_the_map_is_missing()
    {
        var pass = fixture.AddBaseMap(66, "Frostfang Pass", 40, 40);
        var player = fixture.CommandPlayerOn(pass, 5, 5, "Scout");

        Assert.Equal("The way is blocked.", script.CanComplete(Reward("{\"map\": 999, \"x\": 1, \"y\": 1}"), player, fixture.World));
    }
}
