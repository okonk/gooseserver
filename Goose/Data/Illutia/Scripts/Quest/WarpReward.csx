using System.Text.Json;
using Goose;
using Goose.Quests;
using Goose.Scripting;

public sealed class WarpRewardParams
{
    public int Map { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public string Message { get; set; } = "";
}

public class WarpReward : BaseQuestScript
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static WarpRewardParams? Params(QuestReward reward)
    {
        if (string.IsNullOrWhiteSpace(reward.ScriptParams)) return null;
        try
        {
            return JsonSerializer.Deserialize<WarpRewardParams>(reward.ScriptParams, Options);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Map? Target(WarpRewardParams? p, GameWorld world) =>
        p is not null && world.MapHandler.Maps.TryGetValue(p.Map, out var map) ? map : null;

    public override string? CanComplete(QuestReward reward, Player player, GameWorld world) =>
        Target(Params(reward), world) is null ? "The way is blocked." : null;

    public override void GiveReward(QuestReward reward, NPC npc, Player player, GameWorld world)
    {
        var p = Params(reward);
        var map = Target(p, world);
        if (p is null || map is null) return;
        player.WarpTo(world, map, p.X, p.Y);
        if (p.Message.Length > 0)
            world.Send(player, P.Notice(NoticeType.Info, p.Message));
    }
}

return typeof(WarpReward);
