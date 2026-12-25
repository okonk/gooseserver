using System.Diagnostics;
using Goose.Lighting;
using Goose.Testing;

namespace Goose.Tests.Particles;

public class ParticlePacketTests
{
    [Fact]
    public void ToWireMs_persistent_is_minus_one()
        => Assert.Equal(-1, CharacterParticles.ToWireMs(CharacterParticles.NoExpiry, 42));

    [Fact]
    public void ToWireMs_an_expired_timed_effect_is_zero_never_minus_one()
    {
        long now = 10 * Stopwatch.Frequency;

        Assert.Equal(0, CharacterParticles.ToWireMs(now - Stopwatch.Frequency, now));
    }

    [Fact]
    public void ToWireMs_a_running_timed_effect_is_remaining_ms()
    {
        long now = 5 * Stopwatch.Frequency;

        Assert.Equal(10_000, CharacterParticles.ToWireMs(now + 10 * Stopwatch.Frequency, now));
    }

    [Fact]
    public void ToWireMs_a_remaining_duration_near_long_max_value_stays_positive()
    {
        long now = long.MaxValue - 10_000_001L * Stopwatch.Frequency;
        long expiresAt = long.MaxValue - Stopwatch.Frequency;

        Assert.Equal(10_000_000_000, CharacterParticles.ToWireMs(expiresAt, now));
    }

    [Fact]
    public void AddCharacterParticle_is_an_apc()
        => Assert.Equal("APC7,ember,-1", P.AddCharacterParticle(7, "ember", -1));

    [Fact]
    public void RemoveCharacterParticle_is_an_rpc()
        => Assert.Equal("RPC7,ember", P.RemoveCharacterParticle(7, "ember"));

    [Fact]
    public void AddTileParticle_is_an_apm()
        => Assert.Equal("APM3,4,ember,-1", P.AddTileParticle(3, 4, "ember", -1));

    [Fact]
    public void RemoveTileParticle_is_an_rpm()
        => Assert.Equal("RPM3,4,ember", P.RemoveTileParticle(3, 4, "ember"));

    [Fact]
    public void MakeCharacter_without_a_light_or_effects_is_unchanged()
    {
        var (fixture, player) = NewPlayer(7);

        string packet = P.MakeCharacter(player);

        Assert.StartsWith("MKC7,", packet);
        Assert.DoesNotContain('\x1', packet);
    }

    [Fact]
    public void MakeCharacter_carries_effects_after_mkC_and_lgt()
    {
        var (fixture, player) = NewPlayer(7);
        player.Lights.Set(new LightSourceKey(LightSourceType.Script, 0), new LightState(96, 0.8, 0xFFC070FFu, 2));
        EquipParticleItem(fixture, player, "ember", 300);

        string[] packets = P.MakeCharacter(player).Split('\x1');

        Assert.Equal(3, packets.Length);
        Assert.StartsWith("MKC7,", packets[0]);
        Assert.Equal("LGT7,96,800,4290801919,0", packets[1]);
        Assert.Equal("APC7,ember,-1", packets[2]);
    }

    [Fact]
    public void MakeCharacter_carries_effects_without_a_light()
    {
        var (fixture, player) = NewPlayer(7);
        EquipParticleItem(fixture, player, "ember", 300);

        string[] packets = P.MakeCharacter(player).Split('\x1');

        Assert.Equal(2, packets.Length);
        Assert.StartsWith("MKC7,", packets[0]);
        Assert.Equal("APC7,ember,-1", packets[1]);
    }

    [Fact]
    public void MakeCharacter_carries_multiple_effects_in_name_sorted_order()
    {
        var (fixture, player) = NewPlayer(7);
        EquipParticleItem(fixture, player, "ember", 300);
        player.Buffs.Add(EffectBuff(player, "ash"));

        string[] packets = P.MakeCharacter(player).Split('\x1');

        Assert.Equal(3, packets.Length);
        Assert.StartsWith("MKC7,", packets[0]);
        Assert.Equal("APC7,ash,-1", packets[1]);
        Assert.Equal("APC7,ember,-1", packets[2]);
    }

    [Fact]
    public void MakePetCharacter_carries_effects_after_mkC_and_lgt()
    {
        var pet = NewPet(9);
        pet.Buffs.Add(EffectBuff(pet));

        pet.Lights.Set(new LightSourceKey(LightSourceType.Script, 0), new LightState(96, 0.8, 0xFFC070FFu, 2));

        string[] packets = P.MakePetCharacter(pet).Split('\x1');

        Assert.Equal(3, packets.Length);
        Assert.StartsWith("MKC9,", packets[0]);
        Assert.Equal("LGT9,96,800,4290801919,0", packets[1]);
        Assert.Equal("APC9,ember,-1", packets[2]);
    }

    [Fact]
    public void MakeNPCCharacter_carries_effects_after_mkC_and_lgt()
    {
        var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town");
        var npc = fixture.SpawnNpc(map, 2, 2, fixture.AddNpcTemplate(1, "Slime"));
        npc.LoginID = 5;
        npc.Buffs.Add(EffectBuff(npc));

        npc.Lights.Set(new LightSourceKey(LightSourceType.Script, 0), new LightState(96, 0.8, 0xFFC070FFu, 2));

        string[] packets = P.MakeNPCCharacter(npc).Split('\x1');

        Assert.Equal(3, packets.Length);
        Assert.StartsWith("MKC5,", packets[0]);
        Assert.Equal("LGT5,96,800,4290801919,0", packets[1]);
        Assert.Equal("APC5,ember,-1", packets[2]);
    }

    private (TestWorldFixture Fixture, Player Player) NewPlayer(int loginId)
    {
        var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town");
        var player = fixture.CommandPlayerOn(map, 2, 2);
        player.LoginID = loginId;
        player.MaxStats = new AttributeSet { HP = 100 };
        player.CurrentHP = 50;
        return (fixture, player);
    }

    private Buff EffectBuff(ICharacter target, string name = "ember")
    {
        var effect = new SpellEffect
        {
            Duration = 0,
            Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = name },
        };
        return new Buff { Caster = target, Target = target, SpellEffect = effect, TimeCast = 0 };
    }

    private void EquipParticleItem(TestWorldFixture fixture, Player player, string particle, int id)
    {
        var template = fixture.AddBaseItemTemplate(id, "Rune" + id, ItemTemplate.UseTypes.Weapon, t =>
        {
            t.Slot = ItemTemplate.ItemSlots.OneHanded;
            t.Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = particle };
        });
        var item = new Item();
        item.LoadFromTemplate(template);
        fixture.World.ItemHandler.AddAndAssignId(item, fixture.World);
        Assert.True(player.Inventory.AddItem(item, 1, fixture.World));
        Assert.True(player.Inventory.Equip(item, fixture.World));
    }

    private static Pet NewPet(int loginId)
    {
        var pet = new Pet
        {
            LoginID = loginId,
            Name = "Pet",
            Title = "T",
            Surname = "S",
            MapX = 5,
            MapY = 6,
            Facing = Direction.Left,
            MaxStats = new AttributeSet { HP = 40 },
            CurrentBodyID = 10100,
            BodyR = 10,
            BodyG = 20,
            BodyB = 30,
            BodyA = 40,
            BodyState = 6,
            HairID = 12,
            EquippedItems = "9,*",
            HairR = 5,
            HairG = 6,
            HairB = 7,
            HairA = 8,
            InvisibleBuffCount = 1,
            FaceID = 72,
        };
        pet.CurrentHP = 20;
        return pet;
    }
}
