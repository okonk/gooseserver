using System;
using System.Collections.Generic;
using Goose;

public static class RaidTiles
{
    private static readonly (int X, int Y)[] Steps = [(1, 0), (-1, 0), (0, 1), (0, -1)];
    private static readonly (int X, int Y)[] WalkSteps = [(1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    public static int Chebyshev(int ax, int ay, int bx, int by) => Math.Max(Math.Abs(ax - bx), Math.Abs(ay - by));

    public static int Chebyshev(ICharacter a, ICharacter b) => Chebyshev(a.MapX, a.MapY, b.MapX, b.MapY);

    public static int WalkDistance(Map map, int fromX, int fromY, int toX, int toY, int max)
    {
        if (fromX == toX && fromY == toY) return 0;
        if (Chebyshev(fromX, fromY, toX, toY) > max) return int.MaxValue;

        var seen = new HashSet<(int, int)> { (fromX, fromY) };
        var frontier = new List<(int X, int Y)> { (fromX, fromY) };
        for (int step = 1; step <= max && frontier.Count > 0; step++)
        {
            var next = new List<(int X, int Y)>();
            foreach (var (x, y) in frontier)
            {
                foreach (var (dx, dy) in WalkSteps)
                {
                    int nx = x + dx, ny = y + dy;
                    if (dx != 0 && dy != 0 && (map.IsTileStaticBlocked(x + dx, y) || map.IsTileStaticBlocked(x, y + dy))) continue;
                    if (nx == toX && ny == toY) return step;
                    if (!seen.Add((nx, ny)) || map.IsTileStaticBlocked(nx, ny)) continue;
                    next.Add((nx, ny));
                }
            }
            frontier = next;
        }
        return int.MaxValue;
    }

    public static int WalkDistance(ICharacter a, ICharacter b, int max) =>
        a.Map != b.Map ? int.MaxValue : WalkDistance(a.Map, a.MapX, a.MapY, b.MapX, b.MapY, max);

    public static bool IsFree(Map map, int x, int y) =>
        !map.IsTileStaticBlocked(x, y) && map.GetCharacterAt(x, y) is null;

    public static List<(int X, int Y)> TilesWithin(Map map, int fromX, int fromY, int max)
    {
        var result = new List<(int X, int Y)>();
        var seen = new HashSet<(int, int)> { (fromX, fromY) };
        var frontier = new List<(int X, int Y)> { (fromX, fromY) };
        for (int step = 1; step <= max && frontier.Count > 0; step++)
        {
            var next = new List<(int X, int Y)>();
            foreach (var (x, y) in frontier)
            {
                foreach (var (dx, dy) in Steps)
                {
                    int nx = x + dx, ny = y + dy;
                    if (!seen.Add((nx, ny)) || map.IsTileStaticBlocked(nx, ny)) continue;
                    next.Add((nx, ny));
                    result.Add((nx, ny));
                }
            }
            frontier = next;
        }
        return result;
    }

    public static (int X, int Y)? FreeTileNear(Map map, int x, int y, int max, int towardX, int towardY)
    {
        if (IsFree(map, x, y)) return (x, y);

        (int X, int Y)? best = null;
        int bestScore = int.MaxValue;
        foreach (var (tx, ty) in TilesWithin(map, x, y, max))
        {
            if (map.GetCharacterAt(tx, ty) is not null) continue;
            int score = Chebyshev(tx, ty, towardX, towardY);
            if (score < bestScore)
            {
                bestScore = score;
                best = (tx, ty);
            }
        }
        return best;
    }
}
