using Goose.Scripting;
using Goose.Testing;

namespace Goose.IntegrationTests;

public class FickleAggroScriptTests
{
    [Fact]
    public void A_successful_roll_drops_all_aggro_and_taunts_another_nearby_player()
    {
        using var kit = new Kit(new ScriptedRandom(nextDouble: 0.1));
        kit.Npc.AddAggro(kit.Tank, 5_000_000, kit.World);
        kit.Attack();
        kit.MakeRollDue();

        kit.Attack();

        Assert.Same(kit.Other, kit.Npc.AggroTarget);
        var (player, aggro) = Assert.Single(kit.Npc.AggroTargetToValue);
        Assert.Same(kit.Other, player);
        Assert.Equal(1_000_000, aggro.Taunt);
        Assert.Equal(0, aggro.Damage);
    }

    [Fact]
    public void A_failed_roll_keeps_the_current_target()
    {
        using var kit = new Kit(new ScriptedRandom(nextDouble: 0.3));
        kit.Npc.AddAggro(kit.Tank, 5_000_000, kit.World);
        kit.Attack();
        kit.MakeRollDue();

        kit.Attack();

        Assert.Same(kit.Tank, kit.Npc.AggroTarget);
        Assert.Same(kit.Tank, Assert.Single(kit.Npc.AggroTargetToValue).Key);
        Assert.True(kit.Npc.AggroTargetToValue[kit.Tank].Damage >= 5_000_000);
    }

    [Fact]
    public void The_first_attack_on_a_target_does_not_roll()
    {
        using var kit = new Kit(new ScriptedRandom(nextDouble: 0));
        kit.Npc.AddAggro(kit.Tank, 5_000_000, kit.World);

        kit.Attack();
        kit.Attack();

        Assert.Same(kit.Tank, kit.Npc.AggroTarget);
    }

    [Fact]
    public void With_nobody_else_nearby_the_target_is_kept()
    {
        using var kit = new Kit(new ScriptedRandom(nextDouble: 0), includeOther: false);
        kit.Npc.AddAggro(kit.Tank, 5_000_000, kit.World);
        kit.Attack();
        kit.MakeRollDue();

        kit.Attack();

        Assert.Same(kit.Tank, kit.Npc.AggroTarget);
        Assert.Same(kit.Tank, Assert.Single(kit.Npc.AggroTargetToValue).Key);
        Assert.True(kit.Npc.AggroTargetToValue[kit.Tank].Damage >= 5_000_000);
    }

    [Fact]
    public void A_GM_nearby_is_never_switched_to()
    {
        using var kit = new Kit(new ScriptedRandom(nextDouble: 0));
        kit.Other!.Access = Player.AccessStatus.GameMaster;
        kit.Npc.AddAggro(kit.Tank, 5_000_000, kit.World);
        kit.Attack();
        kit.MakeRollDue();

        kit.Attack();

        Assert.Same(kit.Tank, kit.Npc.AggroTarget);
        Assert.Same(kit.Tank, Assert.Single(kit.Npc.AggroTargetToValue).Key);
    }

    private sealed class Kit : IDisposable
    {
        private readonly TestWorldFixture fixture;

        public Kit(Random random, bool includeOther = true)
        {
            fixture = new TestWorldFixture(null, random);
            var map = fixture.AddBaseMap(64, "Maroon Volcano", 30, 30);

            Directory.CreateDirectory(Path.Combine(fixture.DataDirectory, "Scripts", "NPC"));
            File.Copy(Path.Combine(AppContext.BaseDirectory, "NpcScripts", "FickleAggro.csx"),
                Path.Combine(fixture.DataDirectory, "Scripts", "NPC", "FickleAggro.csx"));
            var script = World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/FickleAggro.csx");
            var template = fixture.AddNpcTemplate(523, "Molten Persecution", t => t.Script = script);

            Tank = AddPlayer(map, 10, 15, "Tank");
            if (includeOther) Other = AddPlayer(map, 10, 5, "Other");
            Npc = fixture.SpawnNpc(map, 10, 10, template);
        }

        public GameWorld World => fixture.World;
        public NPC Npc { get; }
        public Player Tank { get; }
        public Player? Other { get; }

        public void Attack() => Npc.Script!.Object.OnAttackEvent(Npc, World);

        public void MakeRollDue() =>
            Npc.ScriptStore!.GetType().GetField("NextRoll")!.SetValue(Npc.ScriptStore, 1L);

        private Player AddPlayer(Map map, int x, int y, string name)
        {
            var player = fixture.CommandPlayerOn(map, x, y, name);
            map.SetCharacter(player, x, y);
            map.AddPlayer(player, World);
            return player;
        }

        public void Dispose() => fixture.Dispose();
    }

    private sealed class ScriptedRandom(double nextDouble) : Random
    {
        public override double NextDouble() => nextDouble;
        public override int Next(int maxValue) => 0;
        public override int Next(int minValue, int maxValue) => minValue;
    }
}
