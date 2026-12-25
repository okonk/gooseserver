using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Particles;

public class ParticleBroadcastTests
{
    private sealed class Kit : IDisposable
    {
        public Kit()
        {
            this.Fixture = new TestWorldFixture();
            this.World = this.Fixture.World;
            this.Map = this.Fixture.AddBaseMap(1, "Town");
            this.Player = this.Fixture.CommandPlayerOn(this.Map, 2, 2);
            this.Player.LoginID = 7;
            this.Watcher = this.Fixture.CommandPlayerOn(this.Map, 3, 3);
            this.Watcher.LoginID = 8;
            this.Map.Players.Add(this.Player);
            this.Map.Players.Add(this.Watcher);
        }

        public TestWorldFixture Fixture { get; }
        public GameWorld World { get; }
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }
        public TestWorldFixture.CapturingPlayer Watcher { get; }

        public void Dispose() => this.Fixture.Dispose();
    }

    private static Buff Buff(Kit kit, ICharacter target, SpellEffect effect)
        => new() { Caster = target, Target = target, SpellEffect = effect, TimeCast = kit.World.TimeNow };

    private static Buff Buff(Kit kit, ICharacter target, SpellEffect effect, long timeCast)
        => new() { Caster = target, Target = target, SpellEffect = effect, TimeCast = timeCast };

    private static SpellEffect Effect(Kit kit, int id, string particle, int duration)
        => kit.Fixture.AddBaseSpellEffect(id, "Fx" + id, e =>
        {
            e.Duration = duration;
            e.Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = particle };
        });

    private static Item ParticleItem(Kit kit, int id, string particle)
    {
        var template = kit.Fixture.AddBaseItemTemplate(id, "Rune" + id, ItemTemplate.UseTypes.Weapon, t =>
        {
            t.Slot = ItemTemplate.ItemSlots.OneHanded;
            t.Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = particle };
        });
        var item = new Item();
        item.LoadFromTemplate(template);
        kit.World.ItemHandler.AddAndAssignId(item, kit.World);
        return item;
    }

    private static List<string> Parts(TestWorldFixture.CapturingPlayer player)
        => player.Sent.SelectMany(s => s.Split('\x1')).Where(s => s.Length > 0).ToList();

    private static List<string> Apc(TestWorldFixture.CapturingPlayer player, int loginId)
        => Parts(player).Where(s => s.StartsWith($"APC{loginId},")).ToList();

    private static List<string> Rpc(TestWorldFixture.CapturingPlayer player, int loginId)
        => Parts(player).Where(s => s.StartsWith($"RPC{loginId},")).ToList();

    private static long Ms(string apc)
        => long.Parse(apc.Split(',')[2]);

    [Fact]
    public void Buff_add_and_remove_reach_the_player_and_watchers_once()
    {
        using var kit = new Kit();
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 60));

        kit.Player.AddBuff(buff, kit.World);

        Assert.Single(Apc(kit.Player, 7));
        Assert.Single(Apc(kit.Watcher, 7));
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        kit.Player.RemoveBuff(buff, kit.World);

        Assert.Equal(["RPC7,ember"], Rpc(kit.Player, 7));
        Assert.Equal(["RPC7,ember"], Rpc(kit.Watcher, 7));
    }

    [Fact]
    public void Equipment_add_and_remove_reach_the_player_and_watchers_once()
    {
        using var kit = new Kit();
        var item = ParticleItem(kit, 300, "ember");
        Assert.True(kit.Player.Inventory.AddItem(item, 1, kit.World));

        kit.Player.Inventory.Equip(item, kit.World);

        Assert.Equal(["APC7,ember,-1"], Apc(kit.Player, 7));
        Assert.Equal(["APC7,ember,-1"], Apc(kit.Watcher, 7));

        kit.Player.Inventory.Unequip(Inventory.EquipSlots.Weapon, kit.World);

        Assert.Equal(["RPC7,ember"], Rpc(kit.Player, 7));
        Assert.Equal(["RPC7,ember"], Rpc(kit.Watcher, 7));
    }

    [Fact]
    public void Removing_one_of_two_sources_sends_the_remaining_time_not_rpc()
    {
        using var kit = new Kit();
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 60));
        kit.Player.AddBuff(buff, kit.World);
        var item = ParticleItem(kit, 300, "ember");
        Assert.True(kit.Player.Inventory.AddItem(item, 1, kit.World));
        kit.Player.Inventory.Equip(item, kit.World);

        Assert.Equal("APC7,ember,-1", Apc(kit.Player, 7).Last());
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        kit.Player.Inventory.Unequip(Inventory.EquipSlots.Weapon, kit.World);

        Assert.Empty(Rpc(kit.Player, 7));
        Assert.Empty(Rpc(kit.Watcher, 7));
        long remaining = Ms(Apc(kit.Player, 7).Last());
        Assert.NotEqual(-1, remaining);
        Assert.InRange(remaining, 59_000, 59_999);
        Assert.InRange(Ms(Apc(kit.Watcher, 7).Last()), 59_000, 59_999);
    }

    [Fact]
    public void Recast_renews_sends_the_new_time_to_the_player_and_watchers()
    {
        using var kit = new Kit();
        var effect = Effect(kit, 100, "ember", 60);
        kit.Player.AddBuff(Buff(kit, kit.Player, effect, kit.World.TimeNow - kit.World.TimerFrequency), kit.World);
        long firstMs = Ms(Apc(kit.Player, 7).Last());

        kit.Player.AddBuff(Buff(kit, kit.Player, effect, kit.World.TimeNow), kit.World);
        long secondMs = Ms(Apc(kit.Player, 7).Last());

        Assert.Equal(2, Apc(kit.Player, 7).Count);
        Assert.Equal(2, Apc(kit.Watcher, 7).Count);
        Assert.InRange(firstMs, 58_900, 59_000);
        Assert.InRange(secondMs, 59_900, 60_000);
        Assert.True(secondMs > firstMs);
        Assert.Empty(Rpc(kit.Player, 7));
    }

    [Fact]
    public void Recast_to_a_stacking_spell_swaps_effects()
    {
        using var kit = new Kit();
        var ember = Effect(kit, 100, "ember", 60);
        var ash = kit.Fixture.AddBaseSpellEffect(101, "Fx101", e =>
        {
            e.Duration = 60;
            e.Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = "ash" };
            e.BuffStacksOver.Add(ember);
        });

        kit.Player.AddBuff(Buff(kit, kit.Player, ember), kit.World);
        kit.Player.AddBuff(Buff(kit, kit.Player, ash), kit.World);

        Assert.Single(Rpc(kit.Player, 7));
        Assert.StartsWith("APC7,ash,", Apc(kit.Player, 7).Last());
        Assert.Single(Rpc(kit.Watcher, 7));
        Assert.StartsWith("APC7,ash,", Apc(kit.Watcher, 7).Last());
        Assert.Equal("RPC7,ember", Rpc(kit.Player, 7)[0]);
    }

    [Fact]
    public void A_naturally_expired_effect_sends_no_rpc_on_the_next_refresh()
    {
        using var kit = new Kit();
        kit.Player.AddBuff(Buff(kit, kit.Player, Effect(kit, 100, "ember", 1)), kit.World);
        Assert.Single(Apc(kit.Player, 7));
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        Thread.Sleep(1_100);

        kit.Player.AddBuff(Buff(kit, kit.Player, Effect(kit, 101, "ash", 60)), kit.World);

        Assert.Equal(1, Apc(kit.Player, 7).Count);
        Assert.StartsWith("APC7,ash,", Apc(kit.Player, 7)[0]);
        Assert.Empty(Rpc(kit.Player, 7));
        Assert.Empty(Rpc(kit.Watcher, 7));
        Assert.DoesNotContain("RPC7,ember", string.Join(" ", Parts(kit.Player)));
    }

    [Fact]
    public void Known_updates_while_an_npc_is_hidden()
    {
        using var kit = new Kit();
        var npc = kit.Fixture.SpawnNpc(kit.Map, 4, 4, kit.Fixture.AddNpcTemplate(1, "Slime"));
        var effect = Effect(kit, 100, "ember", 0);
        var buff = Buff(kit, npc, effect);

        npc.AddBuff(buff, kit.World);
        Assert.Equal([($"APC{npc.LoginID},ember,-1")], Apc(kit.Player, npc.LoginID));
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        npc.Hide(kit.World);
        npc.RemoveBuff(buff, kit.World);

        Assert.Empty(Apc(kit.Player, npc.LoginID));
        Assert.Empty(Rpc(kit.Player, npc.LoginID));

        npc.Reveal(kit.World, 4, 4);
        npc.AddBuff(Buff(kit, npc, effect), kit.World);

        Assert.Equal([($"APC{npc.LoginID},ember,-1")], Apc(kit.Player, npc.LoginID));
        Assert.Equal([($"APC{npc.LoginID},ember,-1")], Apc(kit.Watcher, npc.LoginID));
    }

    [Fact]
    public void Respawned_npc_has_no_old_script_effects_and_the_spawn_script_effects_are_in_the_mkc()
    {
        using var kit = new Kit();
        var template = kit.Fixture.AddNpcTemplate(1, "Slime", t => t.Script = ScriptStub.For<INPCScript>(new SpawnSparkScript()));
        var npc = kit.Fixture.SpawnNpc(kit.Map, 4, 4, template);
        int firstId = npc.LoginID;

        Assert.Equal([($"APC{firstId},spark,-1")], Apc(kit.Player, firstId));
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        npc.Particles.Set("ember", CharacterParticles.NoExpiry);
        npc.Attacked(kit.Player, 100_000, kit.World);
        Assert.Equal(NPC.States.Dead, npc.State);

        npc.Spawn(kit.World);
        int secondId = npc.LoginID;

        string[] mkc = kit.Player.Sent.Where(s => s.StartsWith("MKC")).Last().Split('\x1').Where(s => s.Length > 0).ToArray();
        Assert.StartsWith($"MKC{secondId}", mkc[0]);
        Assert.Equal($"APC{secondId},spark,-1", mkc[^1]);
        Assert.DoesNotContain("ember", string.Join(" ", Parts(kit.Player)));
        Assert.DoesNotContain("ember", string.Join(" ", Parts(kit.Watcher)));

        string[] watcherMkc = kit.Watcher.Sent.Where(s => s.StartsWith("MKC")).Last().Split('\x1').Where(s => s.Length > 0).ToArray();
        Assert.Equal($"APC{secondId},spark,-1", watcherMkc[^1]);
        Assert.Single(Apc(kit.Watcher, secondId));
    }

    [Fact]
    public void A_hidden_gm_only_sees_its_own_particle_changes()
    {
        using var kit = new Kit();
        kit.Player.Access = Player.AccessStatus.GameMaster;
        Assert.True(kit.Player.IsGMInvisible);
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 60));

        kit.Player.AddBuff(buff, kit.World);

        Assert.Single(Apc(kit.Player, 7));
        Assert.Empty(Apc(kit.Watcher, 7));

        kit.Player.RemoveBuff(buff, kit.World);

        Assert.Equal(["RPC7,ember"], Rpc(kit.Player, 7));
        Assert.Empty(Apc(kit.Watcher, 7));
        Assert.Empty(Rpc(kit.Watcher, 7));
    }

    [Fact]
    public void A_loading_player_gets_no_apc_but_the_spawn_packet_has_it()
    {
        using var kit = new Kit();
        kit.Player.State = Player.States.LoadingGame;
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 0));

        kit.Player.AddBuff(buff, kit.World);

        Assert.Empty(Apc(kit.Player, 7));
        Assert.Empty(Rpc(kit.Player, 7));
        Assert.Empty(Apc(kit.Watcher, 7));
        Assert.Empty(Rpc(kit.Watcher, 7));
        Assert.Contains("APC7,ember,-1", P.MakeCharacter(kit.Player).Split('\x1'));
    }

    [Fact]
    public void Death_clears_the_particles_of_a_dead_npc()
    {
        using var kit = new Kit();
        var npc = kit.Fixture.SpawnNpc(kit.Map, 4, 4, kit.Fixture.AddNpcTemplate(1, "Slime"));
        var buff = Buff(kit, npc, Effect(kit, 100, "ember", 0));

        npc.AddBuff(buff, kit.World);
        Assert.Single(Apc(kit.Player, npc.LoginID));
        kit.Player.Sent.Clear();

        npc.Attacked(kit.Player, 100_000, kit.World);

        Assert.Contains($"ERC{npc.LoginID}", Parts(kit.Player));
        Assert.Empty(Apc(kit.Player, npc.LoginID));
        Assert.Empty(Rpc(kit.Player, npc.LoginID));

        npc.Spawn(kit.World);

        string[] mkc = kit.Player.Sent.Where(s => s.StartsWith("MKC")).Last().Split('\x1').Where(s => s.Length > 0).ToArray();
        Assert.DoesNotContain(mkc, part => part.StartsWith("APC"));
        Assert.Empty(Apc(kit.Player, npc.LoginID));
    }

    [Fact]
    public void Death_removes_buff_effects_from_a_dead_player()
    {
        using var kit = new Kit();
        var killer = kit.Fixture.SpawnNpc(kit.Map, 4, 4, kit.Fixture.AddNpcTemplate(1, "Wolf"));
        kit.Player.MaxStats = new AttributeSet { HP = 100 };
        kit.Player.CurrentHP = 100;
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 60));

        kit.Player.AddBuff(buff, kit.World);
        Assert.Single(Apc(kit.Player, 7));
        Assert.Single(Apc(kit.Watcher, 7));
        kit.Player.Sent.Clear();
        kit.Watcher.Sent.Clear();

        kit.Player.Attacked(killer, 100_000, kit.World);

        Assert.True(kit.Player.IsDead);
        Assert.Equal(["RPC7,ember"], Rpc(kit.Player, 7));
        Assert.Equal(["RPC7,ember"], Rpc(kit.Watcher, 7));
    }

    [Fact]
    public void SetParticle_validates_the_name_and_duration()
    {
        using var kit = new Kit();

        Assert.False(kit.Player.SetParticle("bad name", kit.World));
        Assert.False(kit.Player.SetParticle("", kit.World));
        Assert.False(kit.Player.SetParticle("ember", kit.World, 0));
        Assert.False(kit.Player.SetParticle("ember", kit.World, -5));
        Assert.False(kit.Player.SetParticle("ember", kit.World, double.NaN));
        Assert.False(kit.Player.SetParticle("ember", kit.World, double.PositiveInfinity));
        Assert.Empty(Parts(kit.Player));

        Assert.True(kit.Player.SetParticle("spark", kit.World, 5));
        Assert.True(kit.Player.SetParticle("ash", kit.World));

        Assert.InRange(Ms(Apc(kit.Player, 7).First()), 4_900, 5_000);
        Assert.Equal("APC7,ash,-1", Apc(kit.Player, 7).Last());
        Assert.Equal("APC7,ash,-1", Apc(kit.Watcher, 7).Last());
    }

    [Fact]
    public void RemoveParticle_removes_only_the_scripted_entry()
    {
        using var kit = new Kit();
        var buff = Buff(kit, kit.Player, Effect(kit, 100, "ember", 0));
        kit.Player.AddBuff(buff, kit.World);
        kit.Player.Sent.Clear();

        Assert.True(kit.Player.SetParticle("ember", kit.World));
        Assert.Empty(Parts(kit.Player));
        Assert.True(kit.Player.RemoveParticle("ember", kit.World));
        Assert.Empty(Parts(kit.Player));
        Assert.False(kit.Player.RemoveParticle("ember", kit.World));

        kit.Player.RemoveBuff(buff, kit.World);

        Assert.Equal(["RPC7,ember"], Rpc(kit.Player, 7));
    }

    private sealed class SpawnSparkScript : BaseNPCScript
    {
        public override void OnSpawnEvent(NPC npc, GameWorld world) => npc.SetParticle("spark", world);
    }
}
