using Goose.Testing;

namespace Goose.Tests;

public sealed class PvpArenaScriptTests
{
    private const int RulesId = 350;

    private sealed class Kit : IDisposable
    {
        public TestWorldFixture Fixture { get; } = new(s =>
        {
            s.SpellbookSize = 10;
            s.DamageModifier = 1;
            s.DexterityPerDodgePercent = 1;
            s.MaxDodgeChance = 1;
        });
        public Map Arena { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }
        public SpellEffect Strike { get; }

        public Kit()
        {
            Arena = Fixture.AddBaseMap(4, "Forest Arena");
            Arena.CanCast = true;
            Arena.CanPVP = true;
            Arena.ScriptParams = $"rules={RulesId} spells=172,173";
            Arena.Script = Fixture.CompileMapScript(Shipped("Map", "PvpArenaMap.csx"), "PvpArenaMap.csx");
            Fixture.World.SpellHandler.AddSpellEffect(new SpellEffect
            {
                ID = RulesId,
                Name = "Arena Rules",
                EffectType = SpellEffect.EffectTypes.Buff,
                Effected = SpellEffect.SpellEffected.Self,
                WorksInPVP = true,
                Duration = 86400,
                ScriptParams = "hp=1000000 mp=1000000",
                Script = Fixture.CompileSpellEffectScript(Shipped("Spell", "ArenaMapDebuff.csx"), "ArenaMapDebuff.csx"),
            });
            Strike = new SpellEffect
            {
                ID = 351,
                Name = "Arena Critical Strike",
                EffectType = SpellEffect.EffectTypes.Script,
                Effected = SpellEffect.SpellEffected.NPCPlayer,
                WorksInPVP = true,
                MaximumLevelEffected = 1000,
                HPFormula = "-3000000",
                MPFormula = "0",
                ScriptParams = $"rules={RulesId}",
                Script = Fixture.CompileSpellEffectScript(Shipped("Spell", "ArenaOnlySpell.csx"), "ArenaOnlySpell.csx"),
            };
            Player = Fixture.CommandPlayerOn(Arena, 1, 1);
            Player.BaseStats = new AttributeSet { HP = 5000, MP = 5000, Dexterity = 10 };
            Player.MaxStats = Player.BaseStats + new AttributeSet();
        }

        public void Enter() => Arena.Script!.Object.OnPlayerEntered(Arena, Player, Fixture.World);
        public void Leave() => Arena.Script!.Object.OnPlayerLeft(Arena, Player, Fixture.World);
        public string? CanCast(int spellId) =>
            Arena.Script!.Object.CanPlayerCastSpell(Arena, Player, new Spell { ID = spellId, Name = "S" }, Fixture.World);

        public void Dispose() => Fixture.Dispose();
    }

    [Fact]
    public void Entering_sets_hp_and_mp_from_the_rules_and_dex_to_minus_1000()
    {
        using var kit = new Kit();

        kit.Enter();

        Assert.Equal(1000000, kit.Player.MaxHP);
        Assert.Equal(1000000, kit.Player.MaxMP);
        Assert.Equal(1000000, kit.Player.CurrentHP);
        Assert.Equal(-1000, kit.Player.MaxStats.Dexterity);
    }

    [Fact]
    public void Entering_twice_does_not_stack_the_rules()
    {
        using var kit = new Kit();

        kit.Enter();
        kit.Enter();

        Assert.Single(kit.Player.Buffs, b => b.SpellEffect.ID == RulesId);
    }

    [Fact]
    public void A_player_in_the_arena_cannot_dodge_even_with_huge_dex()
    {
        using var kit = new Kit();
        kit.Player.BaseStats = new AttributeSet { HP = 5000, MP = 5000, Dexterity = 100000 };
        kit.Player.MaxStats = kit.Player.BaseStats + new AttributeSet();
        kit.Enter();
        var attacker = kit.Fixture.CommandPlayerOn(kit.Arena, 2, 1, "Attacker");

        kit.Player.Attacked(attacker, 3000, kit.Fixture.World);

        Assert.Equal(999000, kit.Player.CurrentHP);
    }

    [Fact]
    public void Leaving_restores_the_players_own_stats()
    {
        using var kit = new Kit();
        kit.Enter();

        kit.Leave();

        Assert.Empty(kit.Player.Buffs);
        Assert.Equal(5000, kit.Player.MaxHP);
        Assert.Equal(10, kit.Player.MaxStats.Dexterity);
    }

    [Fact]
    public void Leaving_the_arena_mounted_does_not_keep_the_mount_speed_after_unmounting()
    {
        using var kit = new Kit();
        kit.Player.AddStats(new AttributeSet { MoveSpeed = 320 }, kit.Fixture.World);
        var mount = new Buff
        {
            Caster = kit.Player,
            Target = kit.Player,
            ItemBuff = true,
            SpellEffect = new SpellEffect { ID = 288, Name = "Mount Speed", EffectType = SpellEffect.EffectTypes.Buff, Stats = new AttributeSet { MoveSpeed = 100 } },
        };
        kit.Player.AddBuff(mount, kit.Fixture.World);
        kit.Enter();

        kit.Leave();
        Assert.Equal(100, kit.Player.CalculateMoveSpeed());

        kit.Player.RemoveBuff(mount, kit.Fixture.World);
        Assert.Equal(320, kit.Player.CalculateMoveSpeed());
    }

    [Fact]
    public void Only_the_listed_spells_can_be_cast()
    {
        using var kit = new Kit();

        Assert.Null(kit.CanCast(172));
        Assert.Null(kit.CanCast(173));
        Assert.Equal("Only arena spells can be cast here.", kit.CanCast(92));
    }

    [Fact]
    public void Arena_spells_refuse_outside_the_arena()
    {
        using var kit = new Kit();

        Assert.Equal("This spell only works in the arena.",
            kit.Strike.Script!.Object.CanCast(kit.Strike, kit.Player, kit.Player, kit.Fixture.World));
    }

    [Fact]
    public void Arena_spells_hit_for_a_third_of_the_formula_against_players()
    {
        using var kit = new Kit();
        kit.Enter();
        var target = kit.Fixture.CommandPlayerOn(kit.Arena, 2, 1, "Target");
        target.MaxStats = new AttributeSet { HP = 2000000 };
        target.CurrentHP = 2000000;

        Assert.Null(kit.Strike.Script!.Object.CanCast(kit.Strike, kit.Player, target, kit.Fixture.World));
        Assert.True(kit.Strike.Script.Object.Cast(kit.Strike, kit.Player, target, kit.Fixture.World));

        Assert.Equal(1000000, target.CurrentHP);
    }

    private static string Shipped(string folder, string file) =>
        File.ReadAllText(Path.Combine(FindIllutiaDataDirectory(), "Scripts", folder, file));

    private static string FindIllutiaDataDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            foreach (var candidate in new[]
            {
                Path.Combine(directory.FullName, "Data", "Illutia"),
                Path.Combine(directory.FullName, "Goose", "Data", "Illutia"),
            })
            {
                if (Directory.Exists(candidate)) return candidate;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Could not locate Data/Illutia from " + AppContext.BaseDirectory);
    }
}
