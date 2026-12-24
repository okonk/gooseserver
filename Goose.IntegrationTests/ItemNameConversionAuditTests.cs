using System.Data.SQLite;
using System.Text.Json;
using Goose.IntegrationTests.Fixtures;

namespace Goose.IntegrationTests;

public class ItemNameConversionAuditTests
{
    [Fact]
    public void Every_saved_item_name_survives_the_legacy_conversion()
    {
        string? dbPath = Environment.GetEnvironmentVariable("GOOSE_AUDIT_DB");
        if (dbPath is null)
        {
            // xunit v2 has no runtime skip, so an unset GOOSE_AUDIT_DB no-ops the audit instead.
            Console.WriteLine("GOOSE_AUDIT_DB is not set; item name audit not run");
            return;
        }

        using var fixture = new GlobalScriptFixture();
        fixture.AddBaseMap(1, "Town", width: 100, height: 100);
        fixture.AddBaseItemTemplate(50, "Sword", ItemTemplate.UseTypes.Weapon, t => t.MinLevel = 50);
        fixture.CompileShipped().Object.OnLoaded(fixture.World);

        using var audit = new SQLiteConnection("Data Source=" + dbPath + ";Read Only=True;");
        audit.Open();

        // LoadTitles/LoadSurnames read world.Database (the fixture's scratch DB), not the audit DB.
        RegisterAuditModifiers(audit, fixture.World);

        var stats = new AuditStats();
        // A "null" JSON literal deserializes to null rather than throwing; treat it as an
        // empty blob, the way LoadSlots treats missing data.
        ItemSlot?[] LegacyBlob(string raw) => JsonHelper.Deserialize<ItemSlot?[]>(raw) ?? [];
        ItemSlot?[] NonNullableBlob(string raw) => JsonHelper.Deserialize<ItemSlot[]>(raw) ?? [];

        AuditSlots(audit, "inventory", "SELECT serialized_data FROM inventory", LegacyBlob, fixture.World, stats);
        AuditSlots(audit, "equipped", "SELECT serialized_data FROM equipped", LegacyBlob, fixture.World, stats);
        AuditSlots(audit, "combinebag", "SELECT serialized_data FROM combinebag", LegacyBlob, fixture.World, stats);
        AuditSlots(audit, "bank_items", "SELECT serialized_data FROM bank_items", NonNullableBlob, fixture.World, stats);
        AuditSlots(audit, "players.backpack", "SELECT backpack FROM players", LegacyBlob, fixture.World, stats);
        AuditSlots(audit, "world_state", "SELECT value FROM world_state WHERE key LIKE 'chest:%'", NonNullableBlob, fixture.World, stats);

        Console.WriteLine($"item name audit: {stats.Items} items, {stats.Converted} converted, "
            + $"{stats.Hidden} hidden, {stats.UnknownIds} unknown modifier ids, {stats.Unreadable.Count} unreadable blobs");
        if (stats.Unreadable.Count > 0)
            Console.WriteLine("unreadable blobs: " + string.Join(", ", stats.Unreadable.Distinct()));

        foreach (string hidden in stats.HiddenItems)
            Console.WriteLine("hidden: " + hidden);

        if (stats.Mismatches.Count > 0)
        {
            // Item text only: never a player name or id.
            string listing = string.Join(Environment.NewLine, stats.Mismatches.Select(
                m => $"{m.Source} slot {m.Slot}: template {m.TemplateId}: saved \"{m.Saved}\", converted \"{m.Converted}\""));
            Assert.Fail($"{stats.Mismatches.Count} item(s) changed name on conversion:" + Environment.NewLine + listing);
        }
    }

    private static void RegisterAuditModifiers(SQLiteConnection conn, GameWorld world)
    {
        using var titles = conn.CreateCommand();
        titles.CommandText = "SELECT id, name FROM item_titles";
        using (var reader = titles.ExecuteReader())
            while (reader.Read())
                world.ItemHandler.AddTitle(new ItemModifier { Id = reader.GetInt32(0), Name = reader.GetString(1) });

        using var surnames = conn.CreateCommand();
        surnames.CommandText = "SELECT id, name FROM item_surnames";
        using (var reader = surnames.ExecuteReader())
            while (reader.Read())
                world.ItemHandler.AddSurname(new ItemModifier { Id = reader.GetInt32(0), Name = reader.GetString(1) });
    }

    private static void AuditSlots(SQLiteConnection conn, string source, string query,
        Func<string, ItemSlot?[]> deserialize, GameWorld world, AuditStats stats)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = query;
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string? raw = reader.IsDBNull(0) ? null : reader.GetString(0);
            if (string.IsNullOrEmpty(raw))
                continue;

            ItemSlot?[] slots;
            try
            {
                slots = deserialize(raw);
            }
            catch (JsonException)
            {
                stats.Unreadable.Add(source);
                continue;
            }

            for (int i = 0; i < slots.Length; i++)
            {
                Item? item = slots[i]?.Item;
                if (item is null)
                    continue;

                stats.Items++;

                // ConvertLegacyName keys off the resolved modifier refs, so resolve them the
                // way AttachLoadedItem does (ItemHandler.cs:303) before converting.
                if (item.HasProperty(ItemProperty.TitleId))
                {
                    ItemModifier? title = world.ItemHandler.GetTitle(item.GetProperty<int>(ItemProperty.TitleId));
                    if (title is not null)
                        item.SetModifierRef(ItemProperty.TitleId, title);
                }
                if (item.HasProperty(ItemProperty.SurnameId))
                {
                    ItemModifier? surname = world.ItemHandler.GetSurname(item.GetProperty<int>(ItemProperty.SurnameId));
                    if (surname is not null)
                        item.SetModifierRef(ItemProperty.SurnameId, surname);
                }

                // Captured after ref resolution: for a converted (BaseName-set) item, Name
                // composes the title/surname text only from the resolved refs.
                string saved = item.Name;

                // The loaders convert only unconverted (BaseName-null) items (ItemHandler.cs:329);
                // re-parsing a converted name could split off text the player sees.
                if (item.BaseName is null)
                {
                    world.ItemHandler.ConvertLegacyName(item);
                    stats.Converted++;
                }

                if (item.HideModifierNames)
                {
                    stats.Hidden++;
                    stats.HiddenItems.Add($"{source}: template {item.TemplateID}: \"{item.Name}\" hides title \"{item.Title?.Name}\", surname \"{item.Surname?.Name}\"");
                }
                if (item.HasProperty(ItemProperty.TitleId) && item.Title is null)
                    stats.UnknownIds++;
                if (item.HasProperty(ItemProperty.SurnameId) && item.Surname is null)
                    stats.UnknownIds++;

                if (item.Name != saved)
                    stats.Mismatches.Add((source, i, item.TemplateID, saved, item.Name));
            }
        }
    }

    private sealed class AuditStats
    {
        public int Items;
        public int Converted;
        public int Hidden;
        public int UnknownIds;
        public List<string> Unreadable { get; } = [];
        public List<string> HiddenItems { get; } = [];
        public List<(string Source, int Slot, int TemplateId, string Saved, string Converted)> Mismatches { get; } = [];
    }
}
