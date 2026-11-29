using Goose.Testing;

namespace Goose.Tests;

public class PermanentSpellEffectTests
{
    [Fact]
    public void Permanent_combat_stats_apply_immediately_and_are_kept_in_base_stats()
    {
        using var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "m");
        map.CanCast = true;
        var player = fixture.CommandPlayerOn(map, 1, 1);
        var effect = fixture.AddBaseSpellEffect(1, "feast", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Permanent;
            e.Effected = SpellEffect.SpellEffected.Self;
            e.Stats = new AttributeSet { SpellDamage = 0.01, SpellCrit = 0.02, DamageReduction = 0.03 };
        });

        Assert.True(effect.CastSpell(player, player, fixture.World));

        Assert.Equal(0.01, player.MaxStats.SpellDamage, 6);
        Assert.Equal(0.02, player.MaxStats.SpellCrit, 6);
        Assert.Equal(0.03, player.MaxStats.DamageReduction, 6);
        Assert.Equal(0.01, player.BaseStats.SpellDamage, 6);
        Assert.Equal(0.02, player.BaseStats.SpellCrit, 6);
        Assert.Equal(0.03, player.BaseStats.DamageReduction, 6);
    }

    [Fact]
    public void A_second_permanent_cast_stacks_without_double_counting_earlier_ones()
    {
        using var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "m");
        map.CanCast = true;
        var player = fixture.CommandPlayerOn(map, 1, 1);
        var effect = fixture.AddBaseSpellEffect(1, "feast", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Permanent;
            e.Effected = SpellEffect.SpellEffected.Self;
            e.Stats = new AttributeSet { SpellDamage = 0.01 };
        });

        Assert.True(effect.CastSpell(player, player, fixture.World));
        Assert.True(effect.CastSpell(player, player, fixture.World));

        Assert.Equal(0.02, player.MaxStats.SpellDamage, 6);
        Assert.Equal(0.02, player.BaseStats.SpellDamage, 6);
    }
}
