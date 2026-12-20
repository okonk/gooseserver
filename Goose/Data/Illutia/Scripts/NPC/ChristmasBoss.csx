#load "../Global/Christmas/ChristmasBoss.csx"
#load "../Global/Christmas/ChristmasConfig.csx"
#load "../Global/Christmas/TreeGoal.csx"
#load "../Global/Christmas/BossDrops.csx"
using System.Text.Json;
using Goose;
using Goose.Scripting;

public class ChristmasBossNPC : BaseNPCScript
{
    private static readonly JsonSerializerOptions Options = new() { PropertyNameCaseInsensitive = true };

    private static BossSettings Settings(NPC npc)
    {
        if (string.IsNullOrWhiteSpace(npc.ScriptParams)) return new();
        try
        {
            return JsonSerializer.Deserialize<BossSettings>(npc.ScriptParams, Options) ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }

    public override void OnSpawnEvent(NPC npc, GameWorld world)
    {
        ChristmasBoss.Rescale(npc, Settings(npc), world, reset: true);
        ChristmasBoss.StartTimer(npc, world);
    }

    public void BossTick(NPC npc, GameWorld world) => ChristmasBoss.Tick(npc, Settings(npc), world);

    public override long InterceptDamageTaken(NPC npc, ICharacter attacker, long damage, GameWorld world) =>
        ChristmasBoss.Cap(Settings(npc), damage);

    public override void OnAttackEvent(NPC npc, GameWorld world) =>
        ChristmasBoss.Attack(npc, Settings(npc).HitPercent, world);

    public override void OnKilledEvent(NPC npc, ICharacter killer, GameWorld world) =>
        BossDrops.Boost(npc, world);
}

return typeof(ChristmasBossNPC);
