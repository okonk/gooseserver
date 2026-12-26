#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
using System;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class SpawnerParams : BossSettings
{
    public int Minion { get; set; }
    public int Burst { get; set; } = 8;
    public double IntervalSeconds { get; set; } = 4;
    public int MaxAlive { get; set; } = 16;
    public int[] ExitDirection { get; set; } = [0, 1];
}

public class GoblinSpawner : BaseNPCScript
{
    private const string SpawnerTag = "krampusSpawner";
    private const string MinionTag = "krampusMinion";
    private const string BurstTag = "spawnerBurstLeft";
    private const string NextTag = "spawnerNextAt";
    private const string ExitXTag = "spawnerExitX";
    private const string ExitYTag = "spawnerExitY";
    private static readonly TimeSpan Period = TimeSpan.FromMilliseconds(250);
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static SpawnerParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<SpawnerParams>(npc.ScriptParams, Options) ?? new();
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
        npc.Properties[BurstTag] = p.Burst;
        npc.Properties[NextTag] = 0L;
        int dx = p.ExitDirection is [var ex0, _] ? Math.Sign(ex0) : 0, dy = p.ExitDirection is [_, var ey0] ? Math.Sign(ey0) : 1;
        var exits = RaidTiles.TilesWithin(npc.Map, npc.MapX, npc.MapY, 1)
            .OrderBy(t => RaidTiles.Chebyshev(t.X, t.Y, npc.MapX + dx, npc.MapY + dy))
            .ToList();
        if (exits.Count > 0)
        {
            npc.Properties[ExitXTag] = exits[0].X;
            npc.Properties[ExitYTag] = exits[0].Y;
        }
        ChristmasBoss.StartTimer(npc, world, Period, "SpawnerTick");
    }

    public void SpawnerTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        int near = ChristmasBoss.PlayersNear(npc, p.Range);
        if (near > ChristmasBoss.Peak(npc)) ChristmasBoss.Rescale(npc, p, world, reset: false);

        if (!npc.Properties.TryGetProperty<int>(ExitXTag, out var ex) || !npc.Properties.TryGetProperty<int>(ExitYTag, out var ey)) return;
        if (npc.Map.GetCharacterAt(ex, ey) is NPC waiting && IsMinionOf(npc, waiting)) return;

        int burst = npc.Properties.TryGetProperty<int>(BurstTag, out var left) ? left : 0;
        long now = world.TimeNow;
        if (burst > 0)
        {
            if (SpawnMinion(npc, p, ex, ey, world)) npc.Properties[BurstTag] = burst - 1;
            if (burst - 1 <= 0) npc.Properties[NextTag] = now + (long)(p.IntervalSeconds * world.TimerFrequency);
            return;
        }

        long next = npc.Properties.TryGetProperty<long>(NextTag, out var at) ? at : 0;
        if (now < next || Minions(npc) >= p.MaxAlive) return;
        if (SpawnMinion(npc, p, ex, ey, world))
            npc.Properties[NextTag] = now + (long)(p.IntervalSeconds * world.TimerFrequency);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Params(npc), damage);

    public override void OnAttackEvent(NPC npc, GameWorld world) { }

    public override void OnMoveEvent(NPC npc, GameWorld world) { }

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world) =>
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, "The Goblin Spawner shatters! Krampus can be hurt again."));

    private static int Owner(NPC npc) => npc.Properties.TryGetProperty<int>(SpawnerTag, out var owner) ? owner : 0;

    private static bool IsMinionOf(NPC spawner, NPC n) =>
        n.State == NPC.States.Alive && n.Properties.TryGetProperty<int>(MinionTag, out var o) && o == Owner(spawner);

    private static int Minions(NPC npc) => npc.Map.NPCs.Count(n => IsMinionOf(npc, n));

    // A blocked exit still spawns: NPC.Spawn runs Map.PlaceCharacter, which moves the goblin to the nearest free tile.
    private static bool SpawnMinion(NPC npc, SpawnerParams p, int x, int y, GameWorld world)
    {
        if (world.NPCHandler.GetNPCTemplate(p.Minion) is not { } template) return false;
        var minion = world.NPCHandler.SpawnNPC(world, npc.Map.ID, x, y, template, shouldRespawn: false,
            new PropertiesDictionary { [MinionTag] = Owner(npc), ["chargeDx"] = x - npc.MapX, ["chargeDy"] = y - npc.MapY });
        return minion is not null;
    }
}

return typeof(GoblinSpawner);
