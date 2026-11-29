using Goose.Testing;

namespace Goose.Tests;

public sealed class SpellCastGateTests
{
    private sealed class Kit : IDisposable
    {
        public TestWorldFixture Fixture { get; } = new(s => s.SpellbookSize = 10);
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }
        public Spell Spell { get; }

        public Kit()
        {
            Map = Fixture.AddBaseMap(1, "Test");
            Map.CanCast = true;
            Player = Fixture.CommandPlayerOn(Map, 1, 1);
            Player.Spellbook = new Spellbook(Player, Fixture.Settings);
            Player.BaseStats = new AttributeSet { HP = 100, MP = 100 };
            Player.MaxStats = Player.BaseStats + new AttributeSet();
            Player.CurrentHP = 100;
            Player.CurrentMP = 100;
            Spell = new Spell
            {
                ID = 7,
                Name = "Zap",
                Target = Spell.SpellTargets.Self,
                MPStaticCost = 10,
                SpellEffect = new SpellEffect { ID = 7, Name = "Zap" },
            };
            Player.Spellbook.AddSpell(Spell, Fixture.World);
        }

        public void Cast()
        {
            Player.Sent.Clear();
            Player.CastSpell(1, Player, Fixture.World);
        }

        public void Dispose() => Fixture.Dispose();
    }

    [Fact]
    public void A_map_script_refusal_stops_the_cast_before_any_cost()
    {
        using var kit = new Kit();
        kit.Map.Script = kit.Fixture.CompileMapScript("""
            using Goose;
            using Goose.Scripting;
            public class NoZap : BaseMapScript
            {
                public override string? CanPlayerCastSpell(Map map, Player player, Spell spell, GameWorld world) => "Not here.";
            }
            return typeof(NoZap);
            """, "NoZap.csx");

        kit.Cast();

        Assert.Equal(100, kit.Player.CurrentMP);
        Assert.Contains(kit.Player.Sent, p => p.Contains("Not here."));
    }

    [Fact]
    public void A_spell_script_refusal_stops_the_cast_before_any_cost()
    {
        using var kit = new Kit();
        kit.Spell.SpellEffect.EffectType = SpellEffect.EffectTypes.Script;
        kit.Spell.SpellEffect.Script = kit.Fixture.CompileSpellEffectScript("""
            using Goose;
            using Goose.Scripting;
            public class Picky : BaseSpellEffectScript
            {
                public override string? CanCast(SpellEffect thisEffect, Player caster, ICharacter target, GameWorld world) => "Not now.";
            }
            return typeof(Picky);
            """, "Picky.csx");

        kit.Cast();

        Assert.Equal(100, kit.Player.CurrentMP);
        Assert.Contains(kit.Player.Sent, p => p.Contains("Not now."));
    }

    [Fact]
    public void A_broken_gate_refuses_the_cast()
    {
        using var kit = new Kit();
        kit.Map.Script = kit.Fixture.CompileMapScript("""
            using System;
            using Goose;
            using Goose.Scripting;
            public class Broken : BaseMapScript
            {
                public override string? CanPlayerCastSpell(Map map, Player player, Spell spell, GameWorld world) => throw new InvalidOperationException();
            }
            return typeof(Broken);
            """, "Broken.csx");

        kit.Cast();

        Assert.Equal(100, kit.Player.CurrentMP);
    }

    [Fact]
    public void Without_a_refusal_the_cast_goes_ahead()
    {
        using var kit = new Kit();

        kit.Cast();

        Assert.Equal(90, kit.Player.CurrentMP);
    }
}
