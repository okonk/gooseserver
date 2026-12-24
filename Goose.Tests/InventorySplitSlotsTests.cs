using Goose;
using Goose.Testing;
using Xunit;

namespace Goose.Tests;

public class InventorySplitSlotsTests
{
    [Fact]
    public void SplitSlots_keeps_the_full_name_and_the_halves_still_stack()
    {
        using var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town");
        var player = fixture.CommandPlayerOn(map, 5, 5, "Tester");

        var title = new ItemModifier { Id = 10, Name = "Ancient" };
        var surname = new ItemModifier { Id = 20, Name = "of the Bear" };
        fixture.World.ItemHandler.AddTitle(title);
        fixture.World.ItemHandler.AddSurname(surname);

        var template = fixture.AddBaseItemTemplate(1, "Sword", ItemTemplate.UseTypes.Weapon, t =>
        {
            t.Slot = ItemTemplate.ItemSlots.OneHanded;
            t.StackSize = 10;
        });
        var item = new Item();
        item.LoadFromTemplate(template);
        item.SetModifierRef(ItemProperty.TitleId, title);
        item.SetModifierRef(ItemProperty.SurnameId, surname);
        item.ItemProperties[ItemProperty.EnchantEarth] = 3;
        fixture.World.ItemHandler.AddAndAssignId(item, fixture.World);
        Assert.Equal("Ancient Sword of the Bear +3", item.Name);

        player.Inventory.SetSlot(1, new ItemSlot { Item = item, Stack = 5 });

        player.Inventory.SplitSlots(1, 2, 3, fixture.World);

        var left = player.Inventory.GetSlot(1)!;
        var right = player.Inventory.GetSlot(2)!;

        Assert.Equal(2, left.Stack);
        Assert.Equal(3, right.Stack);
        Assert.Equal("Ancient Sword of the Bear +3", left.Item.Name);
        Assert.Equal("Ancient Sword of the Bear +3", right.Item.Name);
        Assert.NotEqual(left.Item.ItemID, right.Item.ItemID);
        Assert.Same(title, right.Item.Title);
        Assert.Same(surname, right.Item.Surname);
        Assert.True(left.CanStack(right, right.Stack));
        Assert.True(right.CanStack(left, left.Stack));
    }
}
