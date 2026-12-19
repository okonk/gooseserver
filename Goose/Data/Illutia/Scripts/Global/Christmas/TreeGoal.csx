using System;
using System.Globalization;
using System.Linq;
using Goose;

public static class TreeGoal
{
    public const string StageFlag = "christmas.treeStage";

    public static long Total(GameWorld world, ChristmasGoalConfig cfg)
    {
        if (cfg.Goal <= 0 || world.CommunityGoals.CurrentRun(cfg.Goal) is not { } run) return 0;
        return run.Totals.TryGetValue(cfg.Key, out var total) ? total : 0;
    }

    public static int TiersReached(ChristmasGoalConfig cfg, long total) => cfg.Tiers.Count(t => total >= t.At);

    public static void Apply(GameWorld world, bool announce)
    {
        var cfg = ChristmasConfig.Get(world).Goal;
        Apply(world, cfg, Total(world, cfg), announce);
    }

    public static void Apply(GameWorld world, ChristmasGoalConfig cfg, long total, bool announce)
    {
        if (cfg.Goal <= 0) return;

        int reached = TiersReached(cfg, total);
        int announced = world.CommunityGoals.GetFlag(StageFlag);
        if (announce)
        {
            for (int i = announced; i < reached; i++)
                world.SendToAll(P.ServerMessage("[Event] " + Format(cfg.Tiers[i].At) + " presents under the tree! " + cfg.Tiers[i].Message));
            if (reached == cfg.Tiers.Length && reached > announced) Fireworks(world, cfg);
        }
        if (reached != announced) world.CommunityGoals.SetFlag(StageFlag, reached, cfg.Goal);

        world.ExperienceModifier = world.Settings.ExperienceModifier + cfg.Tiers.Take(reached).Sum(t => t.XpBonus);
        SetStage(world, cfg, reached);
    }

    public static void SetStage(GameWorld world, ChristmasGoalConfig cfg, int stage)
    {
        if (cfg.Template <= 0 || cfg.StageBodies.Length == 0) return;

        int body = cfg.StageBodies[Math.Min(stage, cfg.StageBodies.Length - 1)];
        foreach (var map in world.MapHandler.Maps.Values)
        {
            if (map is null) continue;
            foreach (var npc in map.NPCs.Where(n => n.NPCTemplateID == cfg.Template && n.State == NPC.States.Alive))
            {
                if (npc.CurrentBodyID == body) continue;
                npc.CurrentBodyID = body;
                string packet = P.UpdateNPC(npc);
                foreach (var player in map.GetPlayersInRange(npc))
                    world.Send(player, packet);
            }
        }
    }

    private static void Fireworks(GameWorld world, ChristmasGoalConfig cfg)
    {
        if (cfg.FireworksAnimation is not [var anim, var file]) return;

        foreach (var map in world.MapHandler.Maps.Values)
        {
            if (map is null) continue;
            foreach (var npc in map.NPCs.Where(n => n.NPCTemplateID == cfg.Template && n.State == NPC.States.Alive))
                foreach (var (dx, dy) in new[] { (0, -3), (-3, -1), (3, -1), (-2, 2), (2, 2) })
                    world.SendToMap(map, P.SpellTile(npc.MapX + dx, npc.MapY + dy, anim, file));
        }
    }

    public static string NextTierText(ChristmasGoalConfig cfg, long total)
    {
        var next = cfg.Tiers.FirstOrDefault(t => total < t.At);
        return next is null ? "The tree is complete!" : "The tree grows again at " + Format(next.At) + " presents";
    }

    private static string Format(long value) => value.ToString("N0", CultureInfo.InvariantCulture);
}
