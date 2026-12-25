using System.Diagnostics;
using Goose.Testing;

namespace Goose.Tests.Particles;

public class CharacterParticlesTests
{
    private int effectId;

    private (TestWorldFixture Fixture, Player Player) NewPlayer()
    {
        var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town");
        var player = fixture.CommandPlayerOn(map, 2, 2);
        player.LoginID = 7;
        return (fixture, player);
    }

    private static Buff NewBuff(ICharacter target, SpellEffect effect, long timeCast)
        => new() { Caster = target, Target = target, SpellEffect = effect, TimeCast = timeCast };

    private SpellEffect Effect(TestWorldFixture fixture, string? particle, long duration)
        => fixture.AddBaseSpellEffect(++effectId, "Fx", e =>
        {
            e.Duration = duration;
            if (particle is not null)
                e.Properties = new PropertiesDictionary { [ParticleName.PropertyKey] = particle };
        });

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

    [Fact]
    public void Active_two_buffs_with_one_name_longest_expiry_wins()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(NewBuff(player, Effect(fixture, "ember", 60), now));
        player.Buffs.Add(NewBuff(player, Effect(fixture, "ember", 120), now));

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = now + 120 * Stopwatch.Frequency }, active);
    }

    [Fact]
    public void Active_equipment_beats_a_timed_buff_with_the_same_name()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(NewBuff(player, Effect(fixture, "ember", 60), now));
        EquipParticleItem(fixture, player, "ember", 300);

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void Active_item_buff_with_a_duration_is_persistent()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        var buff = NewBuff(player, Effect(fixture, "ember", 120), now);
        buff.ItemBuff = true;
        player.Buffs.Add(buff);

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void Active_zone_buff_with_a_duration_is_persistent()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        var effect = Effect(fixture, "ember", 120);
        var zone = new GroundZone
        {
            Id = 1,
            Effect = effect,
            Caster = player,
            Map = fixture.AddBaseMap(2, "Zone"),
        };
        var buff = NewBuff(player, effect, now);
        buff.SourceZone = zone;
        player.Buffs.Add(buff);

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void Active_expired_buff_still_in_buffs_is_not_active()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(NewBuff(player, Effect(fixture, "ember", 60), now - 120 * Stopwatch.Frequency));

        var active = player.Particles.Active(now);

        Assert.Empty(active);
        Assert.Single(player.Buffs);
    }

    [Fact]
    public void Active_buff_without_a_spell_effect_contributes_nothing()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(new Buff { Caster = player, Target = player, TimeCast = now });

        Assert.Empty(player.Particles.Active(now));
    }

    [Fact]
    public void Active_effect_without_a_valid_particle_property_contributes_nothing()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(NewBuff(player, Effect(fixture, null, 120), now));

        Assert.Empty(player.Particles.Active(now));
    }

    [Fact]
    public void Active_null_buffs_are_treated_as_empty()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs = null!;

        Assert.Empty(player.Particles.Active(now));
    }

    [Fact]
    public void Active_equipped_item_with_a_particle_property_is_persistent()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        EquipParticleItem(fixture, player, "ember", 300);

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void Active_equipped_item_without_a_particle_property_contributes_nothing()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        var template = fixture.AddBaseItemTemplate(300, "Rune", ItemTemplate.UseTypes.Weapon, t => t.Slot = ItemTemplate.ItemSlots.OneHanded);
        var item = new Item();
        item.LoadFromTemplate(template);
        fixture.World.ItemHandler.AddAndAssignId(item, fixture.World);
        Assert.True(player.Inventory.AddItem(item, 1, fixture.World));
        Assert.True(player.Inventory.Equip(item, fixture.World));

        Assert.Empty(player.Particles.Active(now));
    }

    [Fact]
    public void Active_a_player_without_an_inventory_contributes_no_equipment()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Buffs.Add(NewBuff(player, Effect(fixture, "ember", 60), now));
        player.Inventory = null!;

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = now + 60 * Stopwatch.Frequency }, active);
    }

    [Fact]
    public void Set_adds_a_scripted_entry_and_Active_prunes_it_when_expired()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Particles.Set("ember", now + 60 * Stopwatch.Frequency);

        Assert.Equal(
            new Dictionary<string, long> { ["ember"] = now + 60 * Stopwatch.Frequency },
            player.Particles.Active(now));

        Assert.Empty(player.Particles.Active(now + 61 * Stopwatch.Frequency));
        Assert.Empty(player.Particles.Active(now + 62 * Stopwatch.Frequency));
    }

    [Fact]
    public void Set_a_scripted_expiry_loses_to_a_persistent_buff_of_the_same_name()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Particles.Set("ember", now + 90 * Stopwatch.Frequency);
        var buff = NewBuff(player, Effect(fixture, "ember", 120), now);
        buff.ItemBuff = true;
        player.Buffs.Add(buff);

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void Remove_deletes_only_the_named_scripted_entry()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Particles.Set("ember", CharacterParticles.NoExpiry);
        player.Particles.Set("ash", CharacterParticles.NoExpiry);

        Assert.True(player.Particles.Remove("ember"));
        Assert.False(player.Particles.Remove("ember"));

        var active = player.Particles.Active(now);

        Assert.Equal(new Dictionary<string, long> { ["ash"] = CharacterParticles.NoExpiry }, active);
    }

    [Fact]
    public void ClearScripted_drops_every_scripted_entry()
    {
        var (fixture, player) = NewPlayer();
        long now = fixture.World.TimeNow;
        player.Particles.Set("ember", CharacterParticles.NoExpiry);
        player.Particles.Set("ash", CharacterParticles.NoExpiry);

        player.Particles.ClearScripted();

        Assert.Empty(player.Particles.Active(now));
    }
}
