#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
using System;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class WarchiefParams : BossSettings
{
    public int[] Guards { get; set; } = [];
    public int[] Reinforcements { get; set; } = [];
    public double ReinforceAt { get; set; } = 0.5;
    public double EnrageAt { get; set; } = 0.25;
    public double EnrageAttackSpeed { get; set; } = 1.0;
    public double EnragedHitPercent { get; set; } = 0.12;
}

public class GoblinWarchief : BaseNPCScript
{
    private const string GuardTag = "warchiefGuard";
    private const string PhaseTag = "warchiefPhase";
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static WarchiefParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<WarchiefParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        ChristmasBoss.Rescale(npc, p, world, reset: true);
        Reset(npc, p, world);
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        if (ChristmasBoss.Tick(npc, p, world))
            Reset(npc, p, world);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Params(npc), damage);

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        bool enraged = npc.Properties.TryGetProperty<int>(PhaseTag, out var phase) && phase >= 2;
        ChristmasBoss.Attack(npc, enraged ? p.EnragedHitPercent : p.HitPercent, world);
    }

    private static void Reset(NPC npc, WarchiefParams p, GameWorld world)
    {
        DespawnGuards(npc, world);
        npc.Properties[PhaseTag] = 0;
        npc.AttackSpeed = npc.NPCTemplate.AttackSpeed;
        Summon(npc, p.Guards, world, aggro: false);
    }

    public override void OnAttackedEvent(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        if (npc.State != NPC.States.Alive || npc.MaxHP <= 0) return;
        var p = Params(npc);
        double fraction = (double)npc.CurrentHP / npc.MaxHP;
        int phase = npc.Properties.TryGetProperty<int>(PhaseTag, out var current) ? current : 0;

        if (phase < 1 && fraction <= p.ReinforceAt)
        {
            npc.Properties[PhaseTag] = phase = 1;
            Say(npc, world, "The Warchief bellows for help! More goblins pour out of the tents!");
            Summon(npc, p.Reinforcements, world, aggro: true);
        }
        if (phase < 2 && fraction <= p.EnrageAt)
        {
            npc.Properties[PhaseTag] = 2;
            npc.AttackSpeed = p.EnrageAttackSpeed;
            Say(npc, world, "The Warchief flies into a rage!");
        }
    }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world)
    {
        Say(npc, world, "The Goblin Warchief has fallen! The camp is in chaos.");
        BossDrops.Boost(npc, world);
    }

    private static void Summon(NPC boss, int[] templates, GameWorld world, bool aggro)
    {
        var map = boss.Map;
        var players = map.Players.Where(pl => !pl.IsDead && RaidTiles.Chebyshev(pl, boss) <= 12).ToList();
        foreach (var id in templates)
        {
            if (world.NPCHandler.GetNPCTemplate(id) is not { } template) continue;
            if (RaidTiles.FreeTileNear(map, boss.MapX, boss.MapY, 6, boss.MapX, boss.MapY + 1) is not { } tile) return;
            var guard = world.NPCHandler.SpawnNPC(world, map.ID, tile.X, tile.Y, template,
                shouldRespawn: false, new PropertiesDictionary { [GuardTag] = boss.LoginID });
            if (guard is not null && aggro && players.Count > 0)
                guard.AddAggro(players[world.Random.Next(players.Count)], 1, wastaunt: true, world);
        }
    }

    private static void DespawnGuards(NPC boss, GameWorld world)
    {
        foreach (var guard in boss.Map.NPCs.ToList())
            if (guard != boss && guard.State == NPC.States.Alive && guard.Properties.TryGetProperty<int>(GuardTag, out _))
                guard.Despawn(world);
    }

    private static void Say(NPC npc, GameWorld world, string text) =>
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, text));
}

return typeof(GoblinWarchief);
