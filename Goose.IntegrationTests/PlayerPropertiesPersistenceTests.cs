using Goose.Testing;
using System.Data.SQLite;
using System.Globalization;

namespace Goose.IntegrationTests;

/// <summary>Exercises the real INSERT/UPDATE strings in Player.cs. The parse-helper tests
/// above cannot catch an unbound @playerProperties parameter or a missing comma.</summary>
public class PlayerPropertiesPersistenceTests : IDisposable
{
    private readonly string dbPath =
        Path.Combine(Path.GetTempPath(), "player-props-" + Guid.NewGuid().ToString("N") + ".db");

    private SQLiteConnection OpenWithPlayersTable()
    {
        var conn = new SQLiteConnection("Data Source=" + dbPath + "; Version=3;");
        conn.Open();
        using var cmd = conn.CreateCommand();
        // The shipped schema, so a column added to players.sql without being added to the
        // INSERT column list fails here rather than in production.
        cmd.CommandText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", "players.sql"));
        cmd.ExecuteNonQuery();
        return conn;
    }

    [Fact]
    public void A_new_player_row_persists_and_reloads_its_properties()
    {
        using var conn = OpenWithPlayersTable();

        var player = MakeMinimalPlayer(playerId: 1);
        player.Properties["dimension.max"] = 3;
        RunInsert(player, conn);

        Assert.Equal(3, ReloadProperties(conn, 1).GetProperty<int>("dimension.max"));
    }

    [Fact]
    public void An_existing_player_row_persists_a_changed_property()
    {
        using var conn = OpenWithPlayersTable();

        var player = MakeMinimalPlayer(playerId: 1);
        player.Properties["dimension.max"] = 3;
        RunInsert(player, conn);

        player.Properties["dimension.max"] = 5;
        RunUpdate(player, conn);

        Assert.Equal(5, ReloadProperties(conn, 1).GetProperty<int>("dimension.max"));
    }

    [Fact]
    public void An_unlocked_title_round_trips_through_the_real_save_path()
    {
        using var conn = OpenWithPlayersTable();
        using var fixture = new TestWorldFixture();

        var player = MakeMinimalPlayer(playerId: 1);
        player.GrantTitle("Lord of the Vast", fixture.World);
        RunInsert(player, conn);

        var reloaded = ReloadProperties(conn, 1);
        Assert.Equal(new List<string> { "Lord of the Vast" }, reloaded.GetProperty<List<string>>("titles"));

        var again = MakeMinimalPlayer(playerId: 1);
        again.LoadPropertiesFromColumn(JsonHelper.Serialize(reloaded));
        again.GrantTitle("Duke", fixture.World);
        RunUpdate(again, conn);

        Assert.Equal(new List<string> { "Lord of the Vast", "Duke" },
            ReloadProperties(conn, 1).GetProperty<List<string>>("titles"));
    }

    [Fact]
    public void A_pet_slots_bonus_round_trips_through_the_real_save_path()
    {
        using var conn = OpenWithPlayersTable();

        var player = MakeMinimalPlayer(playerId: 1);
        player.PetSlotsBonus = 4;
        RunInsert(player, conn);

        Assert.Equal(4, ReloadProperties(conn, 1).GetProperty<int>(Player.PetSlotsBonusKey));

        player.PetSlotsBonus = 7;
        RunUpdate(player, conn);

        Assert.Equal(7, ReloadProperties(conn, 1).GetProperty<int>(Player.PetSlotsBonusKey));
    }

    [Fact]
    public void Permanent_combat_stats_round_trip_through_the_real_save_path()
    {
        using var conn = OpenWithPlayersTable();

        var player = MakeMinimalPlayer(playerId: 1);
        player.BaseStats.SpellDamage = 0.01;
        RunInsert(player, conn);

        Assert.Equal((0.01, 0.0, 0.0), ReloadCombatStats(conn, 1));

        player.BaseStats.SpellCrit = 0.02;
        player.BaseStats.DamageReduction = 0.03;
        RunUpdate(player, conn);

        Assert.Equal((0.01, 0.02, 0.03), ReloadCombatStats(conn, 1));
    }

    [Theory]
    [InlineData("en-NZ")]
    [InlineData("en-US")]
    [InlineData("")]
    public void Unban_dates_are_saved_as_iso_and_reload_in_any_culture(string culture)
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            using var conn = OpenWithPlayersTable();
            var player = MakeMinimalPlayer(playerId: 1);
            player.UnbanDate = new DateTime(2026, 11, 4, 6, 32, 20, DateTimeKind.Local);
            RunInsert(player, conn);

            Assert.Equal(player.UnbanDate, ReloadUnbanDate(conn));
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT CAST(unban_date AS TEXT) FROM players";
            Assert.StartsWith("2026-11-04T06:32:20", (string)cmd.ExecuteScalar()!);

            player.UnbanDate = new DateTime(2026, 12, 26, 2, 24, 12, DateTimeKind.Local);
            RunUpdate(player, conn);
            Assert.Equal(player.UnbanDate, ReloadUnbanDate(conn));

            player.UnbanDate = null;
            RunUpdate(player, conn);
            Assert.Null(ReloadUnbanDate(conn));

            cmd.CommandText = "UPDATE players SET unban_date='12/26/2026 02:24:12'";
            cmd.ExecuteNonQuery();
            Assert.Equal(new DateTime(2026, 12, 26, 2, 24, 12), ReloadUnbanDate(conn));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static DateTime? ReloadUnbanDate(SQLiteConnection conn)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM players WHERE player_id=1";
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        return Player.ReadUnbanDate(reader);
    }

    private static (double, double, double) ReloadCombatStats(SQLiteConnection conn, int playerId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT spell_damage, spell_crit, damage_reduce FROM players WHERE player_id=" + playerId;
        using var reader = cmd.ExecuteReader();
        Assert.True(reader.Read());
        return (reader.GetDouble(0), reader.GetDouble(1), reader.GetDouble(2));
    }

    private static PropertiesDictionary ReloadProperties(SQLiteConnection conn, int playerId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT player_properties FROM players WHERE player_id=" + playerId;
        var loaded = new Player(0);
        loaded.LoadPropertiesFromColumn(Convert.ToString(cmd.ExecuteScalar())!);
        return loaded.Properties;
    }

    private static Player MakeMinimalPlayer(int playerId)
    {
        // Only what the NOT NULL columns in players.sql need; every other field keeps its
        // default. The save path dereferences BaseStats, so that gets a fresh set.
        var player = new Player(0)
        {
            PlayerID = playerId,
            Name = "Test",
            Title = "",
            Surname = "",
            PasswordHash = "hash",
            PasswordSalt = "salt",
            Facing = Direction.Right,
            BaseStats = new AttributeSet(),
        };
        return player;
    }

    private static void RunInsert(Player player, SQLiteConnection conn)
    {
        // Mirror SaveToDatabase: build the query string on the (game) thread, snapshot the
        // properties, then execute the real INSERT string from Player.cs.
        using var command = player.BuildInsertCommand(
            conn,
            player.BuildInsertQuery(),
            player.GuildID,
            player.Name,
            player.Title,
            player.Surname,
            Player.FormatUnbanDate(player.UnbanDate),
            JsonHelper.Serialize(player.Properties.Clone()));
        command.ExecuteNonQuery();
    }

    private static void RunUpdate(Player player, SQLiteConnection conn)
    {
        // Mirror SaveToDatabase: build the query string on the (game) thread, snapshot the
        // properties, then execute the real UPDATE string from Player.cs.
        using var command = player.BuildUpdateCommand(
            conn,
            player.BuildUpdateQuery(),
            player.GuildID,
            player.Name,
            player.Title,
            player.Surname,
            Player.FormatUnbanDate(player.UnbanDate),
            JsonHelper.Serialize(player.Properties.Clone()));
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SQLiteConnection.ClearAllPools();
        if (File.Exists(dbPath)) File.Delete(dbPath);
    }
}
