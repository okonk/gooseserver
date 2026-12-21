#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class GreatWhiteParams : BossSettings
{
    public double WaveSeconds { get; set; } = 15;
    public double WaveWindupSeconds { get; set; } = 3;
    public int WaveLength { get; set; } = 6;
    public double WavePercent { get; set; } = 0.7;
    public int WaveAnimation { get; set; } = 900001;
    public int WaveAnimationFile { get; set; } = 30022;
}

public class GreatWhite : BaseNPCScript
{
    private const string WaveAtTag = "greatWhiteNextWave";
    private const string WaveLoopTag = "greatWhiteWaveLoop";
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static GreatWhiteParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<GreatWhiteParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        ChristmasBoss.Rescale(npc, Params(npc), world, reset: true);
        npc.Properties[WaveAtTag] = 0L;
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world)
    {
        var p = Params(npc);
        long now = world.TimeNow;
        if (ChristmasBoss.Tick(npc, p, world))
        {
            npc.Properties[WaveAtTag] = 0L;
            npc.Properties[WaveLoopTag] = npc.Properties.GetProperty(WaveLoopTag, 0) + 1;
            return;
        }
        if (p.WaveSeconds <= 0 || npc.AggroTarget is not Player target || ChristmasBoss.PlayersNear(npc, p.Range) == 0) return;

        long next = npc.Properties.GetProperty(WaveAtTag, 0L);
        if (next == 0)
        {
            npc.Properties[WaveAtTag] = now + (long)(p.WaveSeconds * world.TimerFrequency);
            return;
        }
        if (now < next) return;
        npc.Properties[WaveAtTag] = now + (long)(p.WaveSeconds * world.TimerFrequency);
        TidalWave(npc, p, target, world);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Params(npc), damage);

    public override void OnAttackEvent(NPC npc, GameWorld world) =>
        ChristmasBoss.Attack(npc, Params(npc).HitPercent, world);

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world) =>
        BossDrops.Boost(npc, world);

    public static Direction Toward(NPC npc, Player target)
    {
        int dx = target.MapX - npc.MapX, dy = target.MapY - npc.MapY;
        if (Math.Abs(dx) >= Math.Abs(dy) && dx != 0) return dx > 0 ? Direction.Right : Direction.Left;
        return dy < 0 ? Direction.Up : Direction.Down;
    }

    public static List<(int X, int Y)> WaveTiles(NPC npc, Direction facing, int length)
    {
        var (fx, fy) = facing switch
        {
            Direction.Up => (0, -1),
            Direction.Down => (0, 1),
            Direction.Left => (-1, 0),
            _ => (1, 0),
        };
        var tiles = new List<(int X, int Y)>();
        for (int forward = 1; forward <= length; forward++)
            for (int side = -forward / 2; side <= forward / 2; side++)
            {
                int x = npc.MapX + fx * forward - fy * side, y = npc.MapY + fy * forward + fx * side;
                if (x >= 1 && y >= 1 && x <= npc.Map.Width && y <= npc.Map.Height && !npc.Map.IsTileStaticBlocked(x, y))
                    tiles.Add((x, y));
            }
        return tiles;
    }

    private static void TidalWave(NPC npc, GreatWhiteParams p, Player target, GameWorld world)
    {
        var facing = Toward(npc, target);
        npc.FaceTo(facing, world);
        var tiles = WaveTiles(npc, facing, p.WaveLength);
        if (tiles.Count == 0) return;

        int loop = npc.Properties.GetProperty(WaveLoopTag, 0) + 1;
        npc.Properties[WaveLoopTag] = loop;
        world.SendToMap(npc.Map, P.Cast(npc));
        world.SendToMap(npc.Map, P.Notice(NoticeType.Info, "The Great White rears back... a tidal wave is coming! Get out of its path!"));
        ShowTargets(npc, tiles, p, world);
        for (int second = 1; second < p.WaveWindupSeconds; second++)
            ScriptTimerEvent.Create(() =>
            {
                if (Current(npc, loop)) ShowTargets(npc, tiles, p, world);
            }, TimeSpan.FromSeconds(second), world);
        ScriptTimerEvent.Create(() => Crash(npc, tiles, p.WavePercent, world, loop), TimeSpan.FromSeconds(p.WaveWindupSeconds), world);
    }

    private static bool Current(NPC npc, int loop) =>
        npc.State == NPC.States.Alive && npc.Properties.GetProperty(WaveLoopTag, 0) == loop;

    private static void ShowTargets(NPC npc, List<(int X, int Y)> tiles, GreatWhiteParams p, GameWorld world) =>
        world.SendToMap(npc.Map, string.Join("\x1", tiles.Select(t => P.SpellTile(t.X, t.Y, p.WaveAnimation, p.WaveAnimationFile))));

    private static void Crash(NPC npc, List<(int X, int Y)> tiles, double percent, GameWorld world, int loop)
    {
        if (!Current(npc, loop)) return;
        var struck = tiles.ToHashSet();
        foreach (var player in npc.Map.Players.Where(pl => !pl.IsDead && pl.State == Player.States.Ready && !pl.IsGM &&
                     struck.Contains((pl.MapX, pl.MapY))).ToList())
            player.Attacked(npc, Math.Max(1, (long)Math.Round(player.MaxHP * percent)), world);
    }
}

return typeof(GreatWhite);
