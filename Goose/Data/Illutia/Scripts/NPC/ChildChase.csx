using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class ChaseParams
{
    public string Role { get; set; } = "runner";
    public int Partner { get; set; }
    public int[] Area { get; set; } = [];
    public double Speed { get; set; } = 0.4;
    public double ChaseSeconds { get; set; } = 20;
    public double IdleSeconds { get; set; } = 15;
    public double IdleCheckSeconds { get; set; } = 1;
    public double TagPauseSeconds { get; set; } = 3;
    public double ItSpeedMultiplier { get; set; } = 0.8;
}

public class ChildChase : BaseNPCScript
{
    public const string GoalXTag = "chaseGoalX";
    public const string GoalYTag = "chaseGoalY";
    public const string DodgeTag = "chaseDodging";
    public const string RestTag = "chaseRestUntil";
    public const string ItTag = "chaseIsIt";
    private const int FleeWhenWithin = 2;
    private const int EdgeMargin = 2;
    private const int DodgeDistance = 4;
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static ChaseParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<ChaseParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static bool Chasing(ChaseParams p, double seconds)
    {
        if (p.ChaseSeconds <= 0) return false;
        if (p.IdleSeconds <= 0) return true;
        return seconds % (p.ChaseSeconds + p.IdleSeconds) < p.ChaseSeconds;
    }

    private static bool InArea(ChaseParams p, int x, int y) =>
        p.Area.Length != 4 || (x >= p.Area[0] && x <= p.Area[2] && y >= p.Area[1] && y <= p.Area[3]);

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        npc.MoveSpeed = Math.Max(0.1, Params(npc).Speed);
    }

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        var partner = npc.Map.NPCs.FirstOrDefault(n => n != npc && n.NPCTemplateID == p.Partner && n.State == NPC.States.Alive);

        if (!Chasing(p, (double)world.TimeNow / world.TimerFrequency))
        {
            ClearGoal(npc);
            if (partner is not null) Face(npc, partner.MapX, partner.MapY, world);
            npc.MoveSpeed = Math.Max(0.1, p.IdleCheckSeconds);
            npc.AddMoveEvent(world);
            return;
        }

        bool it = IsIt(npc, p);
        npc.MoveSpeed = Math.Max(0.1, p.Speed * (it ? p.ItSpeedMultiplier : 1));
        if (it)
        {
            if (partner is not null) Chase(npc, p, partner, world);
        }
        else
        {
            Flee(npc, p, partner, world);
        }
        npc.AddMoveEvent(world);
    }

    private static void Chase(NPC npc, ChaseParams p, NPC runner, GameWorld world)
    {
        if (npc.Properties.TryGetProperty<long>(RestTag, out var restUntil) && world.TimeNow < restUntil)
        {
            Face(npc, runner.MapX, runner.MapY, world);
            return;
        }
        if (Math.Max(Math.Abs(npc.MapX - runner.MapX), Math.Abs(npc.MapY - runner.MapY)) > 1)
        {
            Step(npc, p, runner.MapX, runner.MapY, world);
            return;
        }
        Face(npc, runner.MapX, runner.MapY, world);
        npc.Properties[ItTag] = false;
        npc.Properties.Remove(RestTag);
        ClearGoal(npc);
        runner.Properties[ItTag] = true;
        runner.Properties[RestTag] = world.TimeNow + (long)(p.TagPauseSeconds * world.TimerFrequency);
        ClearGoal(runner);
    }

    private static bool IsIt(NPC npc, ChaseParams p) =>
        npc.Properties.TryGetProperty<bool>(ItTag, out var it) ? it : string.Equals(p.Role, "chaser", StringComparison.OrdinalIgnoreCase);

    private static void Flee(NPC npc, ChaseParams p, NPC? chaser, GameWorld world)
    {
        bool hasGoal = npc.Properties.TryGetProperty<int>(GoalXTag, out var gx) & npc.Properties.TryGetProperty<int>(GoalYTag, out var gy);
        bool reached = hasGoal && gx == npc.MapX && gy == npc.MapY;
        bool dodging = npc.Properties.TryGetProperty<bool>(DodgeTag, out var d) && d;
        bool cornered = chaser is not null && hasGoal && !dodging
            && Math.Max(Math.Abs(chaser.MapX - npc.MapX), Math.Abs(chaser.MapY - npc.MapY)) <= FleeWhenWithin
            && Distance(chaser.MapX, chaser.MapY, gx, gy) < Distance(npc.MapX, npc.MapY, gx, gy);

        if (!hasGoal || reached || cornered)
        {
            var goal = PickGoal(npc, p, chaser, world);
            if (goal is null)
            {
                ClearGoal(npc);
                return;
            }
            (gx, gy, dodging) = goal.Value;
            npc.Properties[GoalXTag] = gx;
            npc.Properties[GoalYTag] = gy;
            npc.Properties[DodgeTag] = dodging;
        }

        if (!Step(npc, p, gx, gy, world)) ClearGoal(npc);
    }

    private static (int X, int Y, bool Dodge)? PickGoal(NPC npc, ChaseParams p, NPC? chaser, GameWorld world)
    {
        var tiles = new List<(int X, int Y)>();
        int x0 = p.Area.Length == 4 ? p.Area[0] : npc.SpawnX - 8, y0 = p.Area.Length == 4 ? p.Area[1] : npc.SpawnY - 8;
        int x1 = p.Area.Length == 4 ? p.Area[2] : npc.SpawnX + 8, y1 = p.Area.Length == 4 ? p.Area[3] : npc.SpawnY + 8;
        for (int y = Math.Max(1, y0); y <= Math.Min(npc.Map.Height, y1); y++)
            for (int x = Math.Max(1, x0); x <= Math.Min(npc.Map.Width, x1); x++)
                if (!npc.Map.IsTileStaticBlocked(x, y) && (x != npc.MapX || y != npc.MapY))
                    tiles.Add((x, y));
        if (tiles.Count == 0) return null;
        if (chaser is null)
        {
            var any = tiles[world.Random.Next(tiles.Count)];
            return (any.X, any.Y, false);
        }

        var inner = tiles.Where(t => t.X - x0 >= EdgeMargin && x1 - t.X >= EdgeMargin && t.Y - y0 >= EdgeMargin && y1 - t.Y >= EdgeMargin).ToList();
        if (inner.Count == 0) inner = tiles;

        var safe = inner.Where(t => Distance(t.X, t.Y, npc.MapX, npc.MapY) < Distance(t.X, t.Y, chaser.MapX, chaser.MapY)).ToList();
        if (safe.Count > 0)
        {
            var far = safe.OrderByDescending(t => Distance(t.X, t.Y, chaser.MapX, chaser.MapY))
                .Take(Math.Max(1, safe.Count / 4)).ToList();
            var pick = far[world.Random.Next(far.Count)];
            return (pick.X, pick.Y, false);
        }

        var dodge = inner.Where(t => Distance(t.X, t.Y, chaser.MapX, chaser.MapY) >= DodgeDistance).ToList();
        if (dodge.Count == 0) dodge = inner;
        var escape = dodge[world.Random.Next(dodge.Count)];
        return (escape.X, escape.Y, true);
    }

    private static bool Step(NPC npc, ChaseParams p, int x, int y, GameWorld world)
    {
        var direction = npc.PathStepTo(x, y, world, (bx, by) => !InArea(p, bx, by) || npc.Map.GetCharacterAt(bx, by) is not null);
        return direction is not null && npc.StepTo(direction.Value, world);
    }

    private static void Face(NPC npc, int x, int y, GameWorld world)
    {
        int dx = x - npc.MapX, dy = y - npc.MapY;
        if (dx == 0 && dy == 0) return;
        var direction = Math.Abs(dx) >= Math.Abs(dy)
            ? (dx > 0 ? Direction.Right : Direction.Left)
            : (dy > 0 ? Direction.Down : Direction.Up);
        npc.FaceTo(direction, world);
    }

    private static int Distance(int ax, int ay, int bx, int by) => Math.Abs(ax - bx) + Math.Abs(ay - by);

    private static void ClearGoal(NPC npc)
    {
        npc.Properties.Remove(GoalXTag);
        npc.Properties.Remove(GoalYTag);
        npc.Properties.Remove(DodgeTag);
    }
}

return typeof(ChildChase);
