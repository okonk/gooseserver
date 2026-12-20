#load "../Global/Christmas/TownShelter.csx"
using System;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class TownspersonParams
{
    public double WalkSpeed { get; set; } = 0.5;
    public double RunSpeed { get; set; } = 0.3;
    public double IdleSeconds { get; set; } = 1;
    public int HopRange { get; set; } = 4;
    public int[] HopAnimation { get; set; } = [];
}

public class Townsperson : BaseNPCScript
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static TownspersonParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<TownspersonParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        npc.MoveSpeed = Math.Max(0.1, Params(npc).IdleSeconds);
        npc.AddMoveEvent(world);
    }

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        bool shelter = TownShelter.Sheltering(npc, out int gx, out int gy);
        if (!shelter) (gx, gy) = (npc.SpawnX, npc.SpawnY);

        if (npc.MapX == gx && npc.MapY == gy)
        {
            if (!shelter && npc.Facing != npc.NPCTemplate.Facing) npc.FaceTo(npc.NPCTemplate.Facing, world);
            npc.MoveSpeed = Math.Max(0.1, p.IdleSeconds);
        }
        else
        {
            npc.MoveSpeed = Math.Max(0.1, shelter ? p.RunSpeed : p.WalkSpeed);
            Travel(npc, p, gx, gy, world);
        }
        npc.AddMoveEvent(world);
    }

    private static void Travel(NPC npc, TownspersonParams p, int gx, int gy, GameWorld world)
    {
        var step = Around(npc, gx, gy, world);
        if (step is not null)
        {
            npc.StepTo(step.Value, world);
            return;
        }

        if (Math.Max(Math.Abs(npc.MapX - gx), Math.Abs(npc.MapY - gy)) <= p.HopRange && npc.Map.GetCharacterAt(gx, gy) is null)
        {
            TownShelter.Hop(npc, gx, gy, p.HopAnimation, world);
            return;
        }

        var entry = Entry(npc, p, gx, gy);
        if (entry is not null)
        {
            var toEntry = Around(npc, entry.Value.X, entry.Value.Y, world);
            if (toEntry is not null) npc.StepTo(toEntry.Value, world);
            else npc.Properties.Remove(TownShelter.EntryTag);
            return;
        }

        var exit = Nearest(npc, npc.MapX, npc.MapY, p.HopRange, (x, y) => npc.Map.FindPath(x, y, gx, gy) is not null);
        if (exit is not null) TownShelter.Hop(npc, exit.Value.X, exit.Value.Y, p.HopAnimation, world);
    }

    private static Direction? Around(NPC npc, int x, int y, GameWorld world) =>
        npc.PathStepTo(x, y, world, (bx, by) => npc.Map.GetCharacterAt(bx, by) is not null) ?? npc.PathStepTo(x, y, world);

    private static (int X, int Y)? Entry(NPC npc, TownspersonParams p, int gx, int gy)
    {
        if (npc.Properties.TryGetProperty<string>(TownShelter.EntryTag, out var saved) && saved.Split(',') is [var sx, var sy]
            && int.TryParse(sx, out int ex) && int.TryParse(sy, out int ey))
            return (ex, ey);

        var entry = Nearest(npc, gx, gy, p.HopRange, (x, y) => npc.Map.FindPath(npc.MapX, npc.MapY, x, y) is not null);
        if (entry is not null) npc.Properties[TownShelter.EntryTag] = entry.Value.X + "," + entry.Value.Y;
        return entry;
    }

    private static (int X, int Y)? Nearest(NPC npc, int cx, int cy, int range, Func<int, int, bool> usable)
    {
        var map = npc.Map;
        var tiles = Enumerable.Range(-range, range * 2 + 1)
            .SelectMany(dy => Enumerable.Range(-range, range * 2 + 1).Select(dx => (X: cx + dx, Y: cy + dy)))
            .Where(t => (t.X != npc.MapX || t.Y != npc.MapY) && !map.IsTileStaticBlocked(t.X, t.Y) && map.GetCharacterAt(t.X, t.Y) is null)
            .OrderBy(t => Math.Max(Math.Abs(t.X - cx), Math.Abs(t.Y - cy)))
            .ThenBy(t => Math.Abs(t.X - cx) + Math.Abs(t.Y - cy));
        foreach (var t in tiles)
            if (usable(t.X, t.Y)) return t;
        return null;
    }
}

return typeof(Townsperson);
