using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Scripting;

public static class HallDoors
{
    private static bool Solid(RaidShelterConfig cfg, int x, int y) => cfg.Doors.Any(d => d[0] == x && d[1] == y);

    private static bool Drawn(RaidShelterConfig cfg, int x, int y) => cfg.DoorTiles.Any(d => d.Tile[0] == x && d.Tile[1] == y);

    private static IEnumerable<(int X, int Y)> Tiles(RaidShelterConfig cfg) =>
        cfg.Doors.Select(d => (d[0], d[1])).Concat(cfg.DoorTiles.Select(d => (d.Tile[0], d.Tile[1]))).Distinct();

    public static void Capture(Map map, RaidShelterConfig cfg, int x, int y, int graphic, short sheet, int flags)
    {
        if (!Solid(cfg, x, y) && !Drawn(cfg, x, y)) return;
        if (map.ScriptStore is not MapScriptData data) map.ScriptStore = data = new MapScriptData();
        var tile = data.GetDynamicTile(x, y, map.Width);
        if (tile is null)
        {
            tile = new DynamicTile(x, y, flags);
            data.SetDynamicTile(x, y, map.Width, tile);
        }
        tile.LayerInfo.Add(graphic);
        tile.LayerInfo.Add(sheet);
    }

    public static bool IsClosed(Map map, RaidShelterConfig cfg) =>
        cfg.Doors.Length > 0 && cfg.Doors.All(d => map.GetTile(d[0], d[1]) is BlockedTile);

    public static void SetClosed(Map map, RaidShelterConfig cfg, bool closed, GameWorld world)
    {
        if (cfg.Doors.Length == 0 || IsClosed(map, cfg) == closed) return;
        foreach (var door in cfg.Doors)
        {
            if (closed) map.SetTile(door[0], door[1], new BlockedTile());
            else if (map.GetTile(door[0], door[1]) is BlockedTile) map.SetTile(door[0], door[1], null!);
        }
        foreach (var packet in Packets(map, cfg, closed))
            world.SendToMap(map, packet);
    }

    public static bool InHall(RaidShelterConfig cfg, int x, int y) =>
        cfg.Hall is [var x1, var y1, var x2, var y2] && x >= x1 && x <= x2 && y >= y1 && y <= y2;

    public static void MoveOut(Map map, RaidShelterConfig cfg, Player player, GameWorld world)
    {
        if (!InHall(cfg, player.MapX, player.MapY) || cfg.Outside is not [var ox, var oy]) return;
        var tile = RaidTiles.FreeTileNear(map, ox, oy, 4, ox, oy) ?? (ox, oy);
        player.WarpTo(world, map, tile.X, tile.Y);
    }

    public static void SendState(Map map, RaidShelterConfig cfg, Player player, GameWorld world)
    {
        if (!IsClosed(map, cfg)) return;
        foreach (var packet in Packets(map, cfg, true))
            world.Send(player, packet);
    }

    private static IEnumerable<string> Packets(Map map, RaidShelterConfig cfg, bool closed)
    {
        if (map.ScriptStore is not MapScriptData data) yield break;
        foreach (var (x, y) in Tiles(cfg))
        {
            var open = data.GetDynamicTile(x, y, map.Width);
            if (open is null || open.LayerInfo.Count != 10) continue;
            var shown = new DynamicTile(x, y, open.Blocked || (closed && Solid(cfg, x, y)) ? 2 : 0) { LayerInfo = open.LayerInfo.ToList() };
            if (closed)
            {
                foreach (var drawn in cfg.DoorTiles.Where(d => d.Tile[0] == x && d.Tile[1] == y))
                {
                    shown.LayerInfo[drawn.Layer * 2] = drawn.Graphic[0];
                    shown.LayerInfo[drawn.Layer * 2 + 1] = drawn.Graphic[1];
                }
            }
            yield return shown.GetTUPPacket();
        }
    }
}
