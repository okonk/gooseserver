using System.Diagnostics;

namespace Goose;

public sealed class TileParticles
{
    private readonly Map map;
    private readonly Dictionary<(int X, int Y), Dictionary<string, long>> entries = new();

    public TileParticles(Map map)
        => this.map = map;

    public bool Set(int x, int y, string name, GameWorld world, double? seconds = null)
    {
        if (!ParticleName.IsValid(name)) return false;
        if (seconds is not null && (!double.IsFinite(seconds.Value) || seconds.Value <= 0)) return false;
        if (x < 1 || x > this.map.Width || y < 1 || y > this.map.Height) return false;

        long now = world.TimeNow;
        long expiresAt = seconds is null
            ? CharacterParticles.NoExpiry
            : now + (long)(seconds.Value * Stopwatch.Frequency);

        if (!this.entries.TryGetValue((x, y), out var tiles))
            this.entries[(x, y)] = tiles = [];
        tiles[name] = expiresAt;
        world.SendToMap(this.map, P.AddTileParticle(x, y, name, CharacterParticles.ToWireMs(expiresAt, now)));
        return true;
    }

    public bool Remove(int x, int y, string name, GameWorld world)
    {
        if (!this.entries.TryGetValue((x, y), out var tiles)) return false;
        if (!tiles.TryGetValue(name, out long expiresAt)) return false;

        bool live = expiresAt > world.TimeNow;
        this.RemoveEntry(x, y, name);

        if (!live) return false;

        world.SendToMap(this.map, P.RemoveTileParticle(x, y, name));
        return true;
    }

    public void SendAll(Player player, GameWorld world)
    {
        long now = world.TimeNow;
        this.Prune(now);

        foreach (var ((x, y), tiles) in this.entries)
            foreach (var (name, expiresAt) in tiles)
                world.Send(player, P.AddTileParticle(x, y, name, CharacterParticles.ToWireMs(expiresAt, now)));
    }

    private void Prune(long now)
    {
        var expired = new List<((int X, int Y), string)>();
        foreach (var ((x, y), tiles) in this.entries)
            foreach (var (name, expiresAt) in tiles)
                if (expiresAt <= now)
                    expired.Add(((x, y), name));

        foreach (var ((x, y), name) in expired)
            this.RemoveEntry(x, y, name);
    }

    private void RemoveEntry(int x, int y, string name)
    {
        var tiles = this.entries[(x, y)];
        tiles.Remove(name);
        if (tiles.Count == 0) this.entries.Remove((x, y));
    }
}
