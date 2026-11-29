using Goose.Testing;

namespace Goose.IntegrationTests;

public class ExperienceBonusBuffScriptTests
{
    private static (TestWorldFixture Fixture, Player Player, SpellEffect Effect) Setup()
    {
        var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town", width: 100, height: 100);
        var player = fixture.CommandPlayerOn(map, 5, 5);
        map.AddPlayer(player, fixture.World);
        var shipped = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SpellScripts", "ExperienceBonusBuff.csx"));
        var effect = fixture.AddBaseSpellEffect(1, "XP Potion", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Buff;
            e.Duration = 1800;
            e.ScriptParams = "1";
            e.Script = fixture.CompileSpellEffectScript(shipped, "ExperienceBonusBuff.csx");
        });
        return (fixture, player, effect);
    }

    [Fact]
    public void The_bonus_applies_while_the_buff_lasts()
    {
        var (fixture, player, effect) = Setup();
        using var _ = fixture;

        var buff = new Buff { Caster = player, Target = player, SpellEffect = effect };
        player.AddBuff(buff, fixture.World);
        Assert.Equal(1.0, player.AdditionalExperienceModifier, 6);

        player.RemoveBuff(buff, fixture.World);
        Assert.Equal(0.0, player.AdditionalExperienceModifier, 6);
    }

    [Fact]
    public void A_second_potion_renews_the_buff_without_stacking()
    {
        var (fixture, player, effect) = Setup();
        using var _ = fixture;

        player.AddBuff(new Buff { Caster = player, Target = player, SpellEffect = effect }, fixture.World);
        player.AddBuff(new Buff { Caster = player, Target = player, SpellEffect = effect }, fixture.World);

        Assert.Single(player.Buffs);
        Assert.Equal(1.0, player.AdditionalExperienceModifier, 6);
    }
}
