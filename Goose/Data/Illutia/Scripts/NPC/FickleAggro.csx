using System;
using System.Linq;
using Goose;
using Goose.Scripting;

public class FickleAggro : BaseNPCScript
{
    private const double SwitchChance = 0.3;
    private const double RollIntervalSeconds = 10;
    private const long SwitchTaunt = 1_000_000;

    private class FickleState
    {
        public long NextRoll;
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        if (npc.ScriptStore is not FickleState state)
            npc.ScriptStore = state = new FickleState();

        if (npc.AggroTarget is null)
        {
            state.NextRoll = 0;
        }
        else if (state.NextRoll == 0)
        {
            state.NextRoll = NextRollTime(world);
        }
        else if (world.TimeNow >= state.NextRoll)
        {
            state.NextRoll = NextRollTime(world);
            if (world.Random.NextDouble() < SwitchChance)
                SwitchTarget(npc, world);
        }

        npc.HandleAttackEvent(world);
    }

    private static long NextRollTime(GameWorld world) =>
        world.TimeNow + (long)(RollIntervalSeconds * world.TimerFrequency);

    private static void SwitchTarget(NPC npc, GameWorld world)
    {
        var current = npc.AggroTarget;
        var candidates = npc.Map.GetPlayersInRange(npc)
            .Where(p => p is not Pet && p != current && !p.IsDead && p.State == Player.States.Ready)
            .Where(p => !p.IsInvisible || npc.CanSeeInvisible)
            .ToList();
        if (candidates.Count == 0) return;

        var target = candidates[world.Random.Next(candidates.Count)];

        npc.AggroTargetToValue.Clear();
        npc.AggroTarget = null;
        npc.AddAggro(target, SwitchTaunt, true, world);

        string packet = P.NPCAngryEmote(npc);
        foreach (var p in npc.Map.GetPlayersInRange(npc))
            world.Send(p, packet);
    }
}

return typeof(FickleAggro);
