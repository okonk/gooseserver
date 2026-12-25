using Goose.Testing;
using System.Data.SQLite;

namespace Goose.IntegrationTests;

public class SpellEffectPropertiesLoadTests : IDisposable
{
    private readonly string dbPath =
        Path.Combine(Path.GetTempPath(), "spell-effect-properties-load-" + Guid.NewGuid().ToString("N") + ".db");

    private readonly GameWorld world;

    public SpellEffectPropertiesLoadTests()
    {
        var settings = new GooseSettings
        {
            InventorySize = 30, EquippedSize = 20, CombineBagSize = 10, SpellbookSize = 30,
        };
        world = new GameWorld(settings, new GameServer(settings));
        world.Database.Start(dbPath);
        world.Database.Execute(conn => RunSql(conn, SchemaDdl.ForAll("spell_effects", "spells")));
    }

    private void Insert(string sql) => world.Database.Execute(conn => RunSql(conn, sql));

    private void Load()
    {
        world.SpellHandler.LoadSpellEffects(world);
        world.SpellHandler.LoadSpells(world);
    }

    [Fact]
    public void Loads_the_properties_json()
    {
        Insert("INSERT INTO spell_effects (spell_effect_id, spell_effect_name, spell_effected, effect_type, properties) " +
               "VALUES (1, 'Bolt', 6, 0, '{\"particle\": \"ember\", \"strength\": 5}')");
        Insert("INSERT INTO spells (spell_id, spell_name, spell_target, spellbook_graphic, spell_effect_id) " +
               "VALUES (1, 'Bolt', 0, 1, 1)");

        Load();

        var effect = world.SpellHandler.GetSpellEffect(1)!;
        Assert.Equal("ember", effect.Properties["particle"]);
        Assert.Equal(5L, effect.Properties["strength"]);
    }

    [Fact]
    public void Defaults_to_an_empty_dictionary_when_the_column_is_omitted()
    {
        Insert("INSERT INTO spell_effects (spell_effect_id, spell_effect_name, spell_effected, effect_type) " +
               "VALUES (2, 'Plain', 6, 0)");
        Insert("INSERT INTO spells (spell_id, spell_name, spell_target, spellbook_graphic, spell_effect_id) " +
               "VALUES (2, 'Plain', 0, 1, 2)");

        Load();

        var effect = world.SpellHandler.GetSpellEffect(2)!;
        Assert.Empty(effect.Properties);
        Assert.Null(ParticleName.From(effect.Properties));
    }

    [Fact]
    public void Broken_json_gives_an_empty_dictionary_and_the_spell_still_loads()
    {
        Insert("INSERT INTO spell_effects (spell_effect_id, spell_effect_name, spell_effected, effect_type, properties) " +
               "VALUES (3, 'Bolt', 6, 0, '{\"particle\":')");
        Insert("INSERT INTO spells (spell_id, spell_name, spell_target, spellbook_graphic, spell_effect_id) " +
               "VALUES (3, 'Bolt', 0, 1, 3)");

        Load();

        var effect = world.SpellHandler.GetSpellEffect(3)!;
        Assert.Empty(effect.Properties);
        Assert.NotNull(world.SpellHandler.GetSpell(3));
    }

    private static void RunSql(SQLiteConnection conn, string sql)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        world.Database.Stop();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
        {
            var path = dbPath + suffix;
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
