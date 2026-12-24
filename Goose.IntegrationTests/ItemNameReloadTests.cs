using System.Data.SQLite;
using Goose;

namespace Goose.IntegrationTests;

public class ItemNameReloadTests : PlayerFirstSaveTestBase
{
    private const int TemplateId = 77;
    private const int TitleId = 10;

    public ItemNameReloadTests() : base(["players"], ["item_templates", "item_titles"]) { }

    private void Sql(string sql) => world.Database.Execute(conn =>
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    });

    private void Insert(string sql, (string name, object value)? arg = null)
    {
        world.Database.Execute(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = sql;
            if (arg is not null)
                cmd.Parameters.Add(new SQLiteParameter(arg.Value.name, arg.Value.value));
            cmd.ExecuteNonQuery();
        });
    }

    private static string InventoryArray(int slotIndex, Item item)
    {
        // InventorySize is 30 in PlayerFirstSaveTestBase; the array is size+1.
        var entries = new string[31];
        entries[slotIndex] = JsonHelper.Serialize(new ItemSlot { Item = item, Stack = 1 });
        return "[" + string.Join(",", entries.Select(e => e ?? "null")) + "]";
    }

    [Fact]
    public void LoadTitles_updates_the_name_and_colour_of_live_items_in_place()
    {
        world.ItemHandler.AddTemplate(new ItemTemplate
        {
            ID = TemplateId, Name = "Sword", Description = "A Sword",
            UseType = ItemTemplate.UseTypes.Weapon,
            Slot = ItemTemplate.ItemSlots.OneHanded,
            BaseStats = new AttributeSet(),
            StackSize = 1, ScriptParams = "",
        });
        Sql($"INSERT INTO item_titles (id, name, chance, color) VALUES ({TitleId}, 'Ancient', 0, '')");
        world.ItemHandler.LoadTitles(world);

        var seed = new Item();
        seed.LoadFromTemplate(world.ItemHandler.GetTemplate(TemplateId)!);
        seed.SetModifierRef(ItemProperty.TitleId, world.ItemHandler.GetTitle(TitleId)!);

        var player = MakePlayer();
        Insert("INSERT INTO inventory (player_id, serialized_data) VALUES (1, @d)",
            ("@d", InventoryArray(1, seed)));

        player.Inventory.Load(world);
        var item = player.Inventory.GetSlot(1)!.Item;
        var titleRef = item.Title;

        Assert.Same(world.ItemHandler.GetTitle(TitleId), titleRef);
        Assert.Equal("Ancient", titleRef!.Name);
        Assert.Equal("", titleRef.Color);
        Assert.Equal("Sword", item.BaseName);
        Assert.Equal("Ancient Sword", item.Name);

        Sql($"UPDATE item_titles SET name = 'Legendary', color = '#FFA21A' WHERE id = {TitleId}");
        world.ItemHandler.LoadTitles(world);

        Assert.Same(item, player.Inventory.GetSlot(1)!.Item);
        Assert.Same(titleRef, item.Title);
        Assert.Equal("Legendary", item.Title!.Name);
        Assert.Equal("FFA21A", item.Title.Color);
        Assert.Equal("Legendary Sword", item.Name);

        Sql($"DELETE FROM item_titles WHERE id = {TitleId}");
        world.ItemHandler.LoadTitles(world);

        Assert.Same(titleRef, item.Title);
        Assert.Same(titleRef, world.ItemHandler.GetTitle(TitleId));
        Assert.Equal("Legendary Sword", item.Name);
        Assert.Equal("FFA21A", item.Title.Color);
    }
}
