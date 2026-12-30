using Goose.Testing;

namespace Goose.IntegrationTests;

public class PercentMaxHPDamageScriptTests
{
    [Fact]
    public void Cast_deals_the_configured_share_of_each_npcs_max_hp()
    {
        using var fixture = CreateFixture();
        var (map, effect, caster) = CreateScenario(fixture, "pct=0.5 max=10000000");
        var near = CreateNpc(map, 6, 5, 404, 1000);
        var far = CreateNpc(map, 5, 7, 405, 3000);

        Assert.True(effect.Cast(caster, caster, fixture.World));

        Assert.Equal(500, near.CurrentHP);
        Assert.Equal(1500, far.CurrentHP);
    }

    [Fact]
    public void Cast_caps_damage_at_max()
    {
        using var fixture = CreateFixture();
        var (map, effect, caster) = CreateScenario(fixture, "pct=0.5 max=10000000");
        var boss = CreateNpc(map, 6, 5, 404, 100_000_000);

        effect.Cast(caster, caster, fixture.World);

        Assert.Equal(90_000_000, boss.CurrentHP);
    }

    [Fact]
    public void Cast_leaves_the_caster_and_other_players_untouched()
    {
        using var fixture = CreateFixture();
        var (map, effect, caster) = CreateScenario(fixture, "pct=0.5 max=10000000");
        var bystander = fixture.CommandPlayerOn(map, 6, 5, "Bystander");
        bystander.LoginID = 202;
        bystander.MaxStats.HP = 1000;
        bystander.CurrentHP = 1000;
        map.SetCharacter(bystander, 6, 5);

        effect.Cast(caster, caster, fixture.World);

        Assert.Equal(1000, caster.CurrentHP);
        Assert.Equal(1000, bystander.CurrentHP);
    }

    [Fact]
    public void Cast_skips_npcs_outside_the_area()
    {
        using var fixture = CreateFixture();
        var (map, effect, caster) = CreateScenario(fixture, "pct=0.5 max=10000000");
        var outside = CreateNpc(map, 15, 15, 404, 1000);

        effect.Cast(caster, caster, fixture.World);

        Assert.Equal(1000, outside.CurrentHP);
    }

    private static TestWorldFixture CreateFixture()
    {
        return new TestWorldFixture(settings => settings.DamageModifier = 1.0);
    }

    private static (Map Map, SpellEffect Effect, TestWorldFixture.CapturingPlayer Caster) CreateScenario(
        TestWorldFixture fixture, string scriptParams)
    {
        var map = fixture.AddBaseMap(1, "Test");
        map.CanCast = true;
        var caster = fixture.CommandPlayerOn(map, 5, 5, "Caster");
        caster.LoginID = 101;
        caster.MaxStats.HP = 1000;
        caster.CurrentHP = 1000;
        map.SetCharacter(caster, 5, 5);
        var scriptBody = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SpellScripts", "PercentMaxHPDamage.csx"));
        var effect = fixture.AddBaseSpellEffect(1, "Keg Blast", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Script;
            e.TargetType = SpellEffect.TargetTypes.Area;
            e.TargetSize = 5;
            e.Display = SpellEffect.SpellDisplays.Tile;
            e.Effected = SpellEffect.SpellEffected.NPC;
            e.MinimumLevelEffected = 0;
            e.MaximumLevelEffected = 50;
            e.ScriptParams = scriptParams;
            e.Script = fixture.CompileSpellEffectScript(scriptBody, "PercentMaxHPDamage.csx");
        });
        return (map, effect, caster);
    }

    private static NPC CreateNpc(Map map, int x, int y, int loginId, long maxHp)
    {
        var npc = new NPC
        {
            LoginID = loginId,
            Name = "NPC",
            Map = map,
            MapID = map.ID,
            MapX = x,
            MapY = y,
            Level = 10,
            BaseStats = new AttributeSet(),
            MaxStats = new AttributeSet { HP = maxHp, MP = 100 },
            NPCTemplate = new NPCTemplate(),
            CanBeKilled = true,
            Buffs = [],
            AggroTargetToValue = []
        };
        npc.CurrentHP = maxHp;
        map.SetCharacter(npc, x, y);
        return npc;
    }
}
