using System.Data.SQLite;
using Goose;
using Goose.Testing;
using Xunit;
using static Goose.Inventory;

namespace Goose.Tests;

[Collection("NLog")]
public class ItemNameTests
{
    private const int TemplateId = 77;
    private const int TitleId = 10;
    private const int SurnameId = 20;
    private const int UnknownTitleId = 999999;

    // Captured from the pre-BaseName build: Item.LoadFromTemplate plus the real
    // ItemHandler.SetModifier flow (title 10 "Ancient", surname 20 "of the Bear") and
    // seven Enchanting.Resolve successes (earth 3, water 2, fire 2), serialized with the
    // project's JsonHelper options. It is the old wire shape: one "Name" field, no
    // "BaseName".
    private const string CapturedOldJson =
        "{\"id\":0,\"tid\":77,\"Name\":\"Ancient Sword of the Bear \\u002B7\",\"desc\":\"A Sword\",\"ge\":0,\"gt\":0,\"gf\":0,\"r\":255,\"g\":255,\"b\":255,\"a\":100,\"wdmg\":0,\"BodyState\":0,\"stats\":{\"HP\":0,\"MP\":0,\"SP\":0,\"HPPercentRegen\":0,\"HPStaticRegen\":0,\"MPPercentRegen\":0,\"MPStaticRegen\":0,\"SPPercentRegen\":0,\"SPStaticRegen\":0,\"Strength\":0,\"Stamina\":0,\"Intelligence\":0,\"Dexterity\":0,\"FireResist\":0,\"SpiritResist\":0,\"WaterResist\":0,\"AirResist\":0,\"EarthResist\":0,\"AC\":0,\"Haste\":0,\"SpellDamage\":0,\"SpellCrit\":0,\"MeleeDamage\":0,\"MeleeCrit\":0,\"DamageReduction\":0,\"MoveSpeed\":0},\"StatMultiplier\":1,\"Value\":0,\"IsBound\":true,\"props\":{\"SurnameId\":20,\"TitleId\":10,\"EnchantEarth\":3,\"EnchantWater\":2,\"EnchantFire\":2},\"ScriptParams\":\"\"}";

    private sealed class LegacyItem
    {
        public int id { get; set; }
        public int tid { get; set; }
        public string? Name { get; set; }
        public Dictionary<ItemProperty, object>? props { get; set; }
    }

    private sealed class LegacySlot
    {
        public LegacyItem? Item { get; set; }
        public long Stack { get; set; } = 1;
    }

    private static void AddModifiers(TestWorldFixture fixture)
    {
        fixture.World.ItemHandler.AddTitle(new ItemModifier { Id = TitleId, Name = "Ancient" });
        fixture.World.ItemHandler.AddSurname(new ItemModifier { Id = SurnameId, Name = "of the Bear" });
    }

    private static ItemTemplate AddTemplate(TestWorldFixture fixture)
    {
        return fixture.AddBaseItemTemplate(TemplateId, "Sword", ItemTemplate.UseTypes.Weapon);
    }

    private static string OldItemJson(string name, int? titleId = null, int? surnameId = null, int enchantEarth = 0)
    {
        var props = new Dictionary<ItemProperty, object>();
        if (titleId is int title) props[ItemProperty.TitleId] = title;
        if (surnameId is int surname) props[ItemProperty.SurnameId] = surname;
        if (enchantEarth > 0) props[ItemProperty.EnchantEarth] = enchantEarth;

        return JsonHelper.Serialize(new LegacyItem
        {
            id = 0,
            tid = TemplateId,
            Name = name,
            props = props,
        });
    }

    private static string OldSlotsJson(int size, params (int Index, string Name, int? TitleId, int? SurnameId, int Enchant)[] slots)
    {
        var array = new LegacySlot[size];
        foreach (var (index, name, titleId, surnameId, enchant) in slots)
            array[index] = new LegacySlot { Item = MakeLegacyItem(name, titleId, surnameId, enchant) };
        return JsonHelper.Serialize(array);
    }

    private static LegacyItem MakeLegacyItem(string name, int? titleId, int? surnameId, int enchant)
    {
        var props = new Dictionary<ItemProperty, object>();
        if (titleId is int title) props[ItemProperty.TitleId] = title;
        if (surnameId is int surname) props[ItemProperty.SurnameId] = surname;
        if (enchant > 0) props[ItemProperty.EnchantEarth] = enchant;

        return new LegacyItem { id = 0, tid = TemplateId, Name = name, props = props };
    }

    private static Item Convert(string json, TestWorldFixture fixture, ItemTemplate template)
    {
        var item = JsonHelper.Deserialize<Item>(json)!;
        fixture.World.ItemHandler.AttachLoadedItem(item, template, fixture.World);
        return item;
    }

    [Theory]
    [InlineData("Sword", -1, -1, 0)]
    [InlineData("Ancient Sword", 10, -1, 0)]
    [InlineData("Sword of the Bear", -1, 20, 0)]
    [InlineData("Ancient Sword of the Bear", 10, 20, 0)]
    [InlineData("Sword +7", -1, -1, 7)]
    [InlineData("Ancient Sword +7", 10, -1, 7)]
    [InlineData("Sword of the Bear +7", -1, 20, 7)]
    [InlineData("Ancient Sword of the Bear +7", 10, 20, 7)]
    public void Conversion_keeps_the_full_name(string expectedName, int titleId, int surnameId, int enchant)
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        var item = new Item();
        item.LoadFromTemplate(template);
        if (titleId != -1) item.SetModifierRef(ItemProperty.TitleId, fixture.World.ItemHandler.GetTitle(titleId));
        if (surnameId != -1) item.SetModifierRef(ItemProperty.SurnameId, fixture.World.ItemHandler.GetSurname(surnameId));
        if (enchant > 0) item.ItemProperties[ItemProperty.EnchantEarth] = enchant;
        Assert.Equal(expectedName, item.Name);

        var converted = Convert(OldItemJson(expectedName, titleId == -1 ? null : (int?)titleId,
                                               surnameId == -1 ? null : (int?)surnameId, enchant), fixture, template);
        Assert.Equal(expectedName, converted.Name);
        Assert.Equal("Sword", converted.BaseName);
        Assert.False(converted.HideModifierNames);
        if (titleId != -1)
            Assert.Same(fixture.World.ItemHandler.GetTitle(titleId), converted.Title);
        else
            Assert.Null(converted.Title);
        if (surnameId != -1)
            Assert.Same(fixture.World.ItemHandler.GetSurname(surnameId), converted.Surname);
        else
            Assert.Null(converted.Surname);
    }

    [Theory]
    [InlineData("My Blade")]
    [InlineData("My Blade +2")]
    public void Conversion_keeps_a_custom_name_with_hidden_ids(string savedName)
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        var item = Convert(OldItemJson(savedName, TitleId, SurnameId, savedName.EndsWith("+2") ? 2 : 0), fixture, template);

        Assert.Equal(savedName, item.Name);
        Assert.Equal("My Blade", item.BaseName);
        Assert.True(item.HideModifierNames);
        Assert.NotNull(item.Title);
        Assert.NotNull(item.Surname);
    }

    [Fact]
    public void Conversion_keeps_the_old_text_when_the_modifier_was_renamed()
    {
        using var fixture = new TestWorldFixture();
        fixture.World.ItemHandler.AddTitle(new ItemModifier { Id = TitleId, Name = "Mythic" });
        fixture.World.ItemHandler.AddSurname(new ItemModifier { Id = SurnameId, Name = "of the Bear" });
        var template = AddTemplate(fixture);

        var item = Convert(OldItemJson("Ancient Sword of the Bear", TitleId, SurnameId), fixture, template);

        Assert.Equal("Ancient Sword of the Bear", item.Name);
        Assert.Equal("Ancient Sword of the Bear", item.BaseName);
        Assert.True(item.HideModifierNames);
        Assert.NotNull(item.Title);
        Assert.NotNull(item.Surname);
    }

    [Fact]
    public void Conversion_keeps_the_id_and_text_when_the_modifier_was_deleted()
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        using var log = new CapturingLog();
        for (int i = 0; i < 2; i++)
        {
            var item = Convert(OldItemJson("Ancient Sword", UnknownTitleId), fixture, template);

            Assert.Equal("Ancient Sword", item.Name);
            Assert.Equal("Ancient Sword", item.BaseName);
            Assert.True(item.HideModifierNames);
            Assert.True(item.HasProperty(ItemProperty.TitleId));
            Assert.Equal(UnknownTitleId, item.GetProperty<int>(ItemProperty.TitleId));
            Assert.Null(item.Title);
        }

        Assert.Equal(1, log.Messages.Count(m => m.Contains(UnknownTitleId.ToString())));
    }

    [Fact]
    public void A_second_save_and_load_does_not_convert_again()
    {
        using var fixture = new TestWorldFixture();
        fixture.World.ItemHandler.AddTitle(new ItemModifier { Id = TitleId, Name = "Legendary" });
        var template = fixture.AddBaseItemTemplate(TemplateId, "Legendary Sword", ItemTemplate.UseTypes.Weapon);

        var first = Convert(OldItemJson("Legendary Legendary Sword", TitleId), fixture, template);
        Assert.Equal("Legendary Legendary Sword", first.Name);
        Assert.Equal("Legendary Sword", first.BaseName);

        string secondJson = JsonHelper.Serialize(first);
        var second = Convert(secondJson, fixture, template);

        Assert.Equal("Legendary Legendary Sword", second.Name);
        Assert.Equal("Legendary Sword", second.BaseName);
    }

    [Fact]
    public void Conversion_strips_only_the_resolved_suffix_from_a_stacked_name()
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        var item = Convert(OldItemJson("X of Speed of the Bear", surnameId: SurnameId), fixture, template);

        Assert.Equal("X of Speed of the Bear", item.Name);
        Assert.Equal("X of Speed", item.BaseName);
        Assert.False(item.HideModifierNames);
    }

    [Fact]
    public void A_captured_old_json_converts_without_changing_the_name()
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        var loaded = JsonHelper.Deserialize<Item>(CapturedOldJson)!;
        string before = loaded.Name;
        Assert.Equal("Ancient Sword of the Bear +7", before);

        var item = Convert(CapturedOldJson, fixture, template);

        Assert.Equal(before, item.Name);
        Assert.Equal("Sword", item.BaseName);
        Assert.False(item.HideModifierNames);
        Assert.Equal(3, Enchanting.Count(item, EnchantElement.Earth));
        Assert.Equal(2, Enchanting.Count(item, EnchantElement.Water));
        Assert.Equal(2, Enchanting.Count(item, EnchantElement.Fire));
        Assert.Equal(7, item.EnchantLevel);
        Assert.True(item.IsBound);
        Assert.Contains(fixture.World.ItemHandler.GetItems(), i => ReferenceEquals(i, item));
    }

    [Fact]
    public void New_json_still_carries_the_full_name_under_the_old_field()
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        var template = AddTemplate(fixture);

        var item = Convert(CapturedOldJson, fixture, template);
        string full = item.Name;
        string newJson = JsonHelper.Serialize(item);

        var legacy = JsonHelper.Deserialize<LegacyItem>(newJson)!;
        Assert.Equal(full, legacy.Name);

        var reloaded = Convert(JsonHelper.Serialize(legacy), fixture, template);
        Assert.Equal(full, reloaded.Name);
        Assert.Equal("Sword", reloaded.BaseName);
    }

    // ---- the five loaders, through their real load methods ------------------

    private sealed class DbWorld : IDisposable
    {
        public TestWorldFixture Fixture { get; }
        private readonly string dbPath;

        public DbWorld()
        {
            this.Fixture = new TestWorldFixture();
            this.dbPath = Path.Combine(Path.GetTempPath(), "item-name-" + Guid.NewGuid().ToString("N") + ".db");
            this.Fixture.World.Database.Start(this.dbPath);
            this.Fixture.World.Database.Execute(conn => RunSql(conn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", "players.sql"))));
            this.Fixture.World.Database.Execute(conn => RunSql(conn, File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", "banks.sql"))));
        }

        private static void RunSql(SQLiteConnection conn, string sql)
        {
            using var command = conn.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }

        public void Dispose()
        {
            this.Fixture.World.Database.Stop();
            this.Fixture.Dispose();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
            {
                string path = this.dbPath + suffix;
                if (File.Exists(path)) File.Delete(path);
            }
        }
    }

    private static Player MakePlayer(DbWorld w)
    {
        var map = w.Fixture.AddBaseMap(1, "Town");
        var player = new Player(0)
        {
            PlayerID = 1,
            Name = "Test",
            Map = map, MapID = map.ID, MapX = 5, MapY = 5,
            BaseStats = new AttributeSet(),
            MaxStats = new AttributeSet(),
            Class = w.Fixture.World.ClassHandler.GetClass(0)!,
            LastActive = w.Fixture.World.TimeNow,
        };
        player.Inventory = new Inventory(player, w.Fixture.World.Settings);
        return player;
    }

    private static void InsertRow(SQLiteConnection conn, string sql, string data)
    {
        using var command = conn.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("@data", data);
        command.ExecuteNonQuery();
    }

    [Fact]
    public void Inventory_load_converts_an_old_inventory_item()
    {
        using var w = new DbWorld();
        AddModifiers(w.Fixture);
        AddTemplate(w.Fixture);
        string savedName = "Ancient Sword of the Bear";
        w.Fixture.World.Database.Execute(conn => InsertRow(conn,
            "INSERT INTO inventory (player_id, serialized_data) VALUES (1, @data)",
            OldSlotsJson(31, (3, savedName, TitleId, SurnameId, 0))));

        var player = MakePlayer(w);
        player.Inventory.Load(w.Fixture.World);

        var slot = player.Inventory.GetSlot(3);
        Assert.NotNull(slot);
        Assert.Equal(savedName, slot!.Item.Name);
        Assert.Equal("Sword", slot.Item.BaseName);
        Assert.Contains(w.Fixture.World.ItemHandler.GetItems(), i => ReferenceEquals(i, slot.Item));
    }

    [Fact]
    public void Inventory_load_converts_an_old_equipped_item()
    {
        using var w = new DbWorld();
        AddModifiers(w.Fixture);
        AddTemplate(w.Fixture);
        string savedName = "Ancient Sword of the Bear +7";
        w.Fixture.World.Database.Execute(conn => InsertRow(conn,
            "INSERT INTO equipped (player_id, serialized_data) VALUES (1, @data)",
            OldSlotsJson(21, (1, savedName, TitleId, SurnameId, 7))));

        var player = MakePlayer(w);
        player.Inventory.Load(w.Fixture.World);

        var slot = player.Inventory.GetEquippedSlot(EquipSlots.Weapon);
        Assert.NotNull(slot);
        Assert.Equal(savedName, slot!.Item.Name);
        Assert.Equal("Sword", slot.Item.BaseName);
        Assert.Equal(7, slot.Item.EnchantLevel);
    }

    [Fact]
    public void Inventory_load_converts_an_old_combine_bag_item()
    {
        using var w = new DbWorld();
        AddModifiers(w.Fixture);
        AddTemplate(w.Fixture);
        string savedName = "Sword of the Bear";
        w.Fixture.World.Database.Execute(conn => InsertRow(conn,
            "INSERT INTO combinebag (player_id, serialized_data) VALUES (1, @data)",
            OldSlotsJson(11, (1, savedName, null, SurnameId, 0))));

        var player = MakePlayer(w);
        player.Inventory.Load(w.Fixture.World);

        var slot = player.Inventory.GetCombineBagContainer().GetSlot(1);
        Assert.NotNull(slot);
        Assert.Equal(savedName, slot!.Item.Name);
        Assert.Equal("Sword", slot.Item.BaseName);
    }

    [Fact]
    public void PlayerBank_load_converts_an_old_bank_item()
    {
        using var w = new DbWorld();
        AddModifiers(w.Fixture);
        AddTemplate(w.Fixture);
        string savedName = "Ancient Sword of the Bear";
        w.Fixture.World.Database.Execute(conn => InsertRow(conn,
            "INSERT INTO bank_items (npc_id, player_id, serialized_data) VALUES (10, 1, @data)",
            OldSlotsJson(31, (1, savedName, TitleId, SurnameId, 0))));

        var player = MakePlayer(w);
        player.Bank = new PlayerBank();
        player.NumberOfBankPages = 3;
        player.Bank.Load(w.Fixture.World, player);

        var slot = player.Bank.Containers[10].GetSlot(1);
        Assert.NotNull(slot);
        Assert.Equal(savedName, slot!.Item.Name);
        Assert.Equal("Sword", slot.Item.BaseName);
    }

    [Fact]
    public void ChestHandler_load_converts_an_old_chest_item()
    {
        using var fixture = new TestWorldFixture();
        AddModifiers(fixture);
        AddTemplate(fixture);
        string savedName = "Ancient Sword of the Bear +7";

        fixture.World.WorldState.LoadRows(new[]
        {
            new KeyValuePair<string, string>("chest:500", OldSlotsJson(41, (39, savedName, TitleId, SurnameId, 7))),
        });
        fixture.World.ChestHandler.Load(fixture.World);

        var slot = fixture.World.ChestHandler.GetOrCreateContainer(fixture.World, 500).GetSlot(39);
        Assert.NotNull(slot);
        Assert.Equal(savedName, slot!.Item.Name);
        Assert.Equal("Sword", slot.Item.BaseName);
        Assert.Equal(7, slot.Item.EnchantLevel);
    }
}
