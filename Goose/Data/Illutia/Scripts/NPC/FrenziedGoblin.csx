#load "../Global/Christmas/RaidTiles.csx"
#load "../Global/Christmas/ChristmasBoss.csx"
using System;
using System.Linq;
using System.Text.Json;
using Goose;
using Goose.Scripting;

public sealed class FrenziedParams
{
    public double HitPercent { get; set; } = 0.04;
    public int ChargeTiles { get; set; } = 5;
    public double ChargeSpeed { get; set; } = 0.15;
    public long CapPerHit { get; set; }
    public int Hits { get; set; }
    public int[] TargetClasses { get; set; } = [5, 4, 2, 3];
}

public class FrenziedGoblin : BaseNPCScript
{
    public const string DxTag = "chargeDx";
    public const string DyTag = "chargeDy";
    private const string LeftTag = "chargeLeft";
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static FrenziedParams Params(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<FrenziedParams>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    private static bool Charging(NPC npc) => npc.Properties.TryGetProperty<int>(LeftTag, out var left) && left > 0;

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        var settings = Params(npc);
        if (settings.CapPerHit > 0 && settings.Hits > 0)
        {
            npc.TemporaryMaxHP = settings.CapPerHit * settings.Hits;
            npc.CurrentHP = npc.MaxHP;
        }
        if (!npc.Properties.TryGetProperty<int>(DxTag, out var dx) || !npc.Properties.TryGetProperty<int>(DyTag, out var dy) || (dx == 0 && dy == 0))
            return;
        npc.Properties[LeftTag] = settings.ChargeTiles;
        npc.MoveSpeed = settings.ChargeSpeed;
    }

    public override void OnMoveEvent(NPC npc, GameWorld world)
    {
        if (!Charging(npc))
        {
            ChristmasBoss.HoldClassTarget(npc, Params(npc).TargetClasses, Range(npc));
            npc.HandleMoveEvent(world);
            return;
        }

        int dx = npc.Properties.GetProperty(DxTag, 0), dy = npc.Properties.GetProperty(DyTag, 0);
        var direction = dx > 0 ? Direction.Right : dx < 0 ? Direction.Left : dy > 0 ? Direction.Down : Direction.Up;
        int left = npc.Properties.GetProperty(LeftTag, 0);
        left = npc.StepTo(direction, world) ? left - 1 : 0;
        npc.Properties[LeftTag] = left;
        if (left <= 0) EndCharge(npc, world);
        npc.AddMoveEvent(world);
    }

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world)
    {
        var p = Params(npc);
        return p.CapPerHit > 0 ? Math.Min(damage, p.CapPerHit) : damage;
    }

    public override void OnAttackEvent(NPC npc, GameWorld world)
    {
        if (Charging(npc))
        {
            npc.AddAttackEvent(world);
            return;
        }
        var p = Params(npc);
        ChristmasBoss.HoldClassTarget(npc, p.TargetClasses, Range(npc));
        ChristmasBoss.Attack(npc, p.HitPercent, world);
    }

    private static int Range(NPC npc) => Math.Max(1, npc.NPCTemplate.AggroRange);

    private static void EndCharge(NPC npc, GameWorld world)
    {
        npc.MoveSpeed = npc.NPCTemplate.MoveSpeed;
        ChristmasBoss.Lock(npc, null);
        ChristmasBoss.HoldClassTarget(npc, Params(npc).TargetClasses, Range(npc));
    }
}

return typeof(FrenziedGoblin);
