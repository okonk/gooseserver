using Goose;
using Goose.Testing;
using Xunit;

namespace Goose.Tests;

public class ItemNamePacketTests
{
    private const int TemplateId = 77;
    private const int TitleId = 10;
    private const int SurnameId = 20;

    private static (ItemModifier title, ItemModifier surname) AddModifiers(TestWorldFixture fixture)
    {
        var title = new ItemModifier { Id = TitleId, Name = "Ancient", Color = "FFA21A" };
        var surname = new ItemModifier { Id = SurnameId, Name = "of the Bear", Color = "3FD6C6" };
        fixture.World.ItemHandler.AddTitle(title);
        fixture.World.ItemHandler.AddSurname(surname);
        return (title, surname);
    }

    private static ItemTemplate AddTemplate(TestWorldFixture fixture, bool tint)
    {
        return fixture.AddBaseItemTemplate(TemplateId, "Sword", ItemTemplate.UseTypes.Weapon, t =>
        {
            t.GraphicTile = 10;
            t.GraphicFile = 5;
            if (tint)
            {
                t.GraphicR = 10; t.GraphicG = 20; t.GraphicB = 30; t.GraphicA = 40;
            }
            else
            {
                t.GraphicR = 0; t.GraphicG = 0; t.GraphicB = 0; t.GraphicA = 0;
            }
        });
    }

    private static Item MakeItem(TestWorldFixture fixture, bool tint, bool withModifiers, bool custom, int enchant)
    {
        var (title, surname) = AddModifiers(fixture);
        var template = AddTemplate(fixture, tint);
        var item = new Item();
        item.LoadFromTemplate(template);
        if (withModifiers)
        {
            item.SetModifierRef(ItemProperty.TitleId, title);
            item.SetModifierRef(ItemProperty.SurnameId, surname);
        }
        if (custom)
        {
            item.BaseName = "My Sword";
            item.HideModifierNames = true;
        }
        if (enchant > 0)
            item.ItemProperties[ItemProperty.EnchantEarth] = enchant;
        return item;
    }

    private static string DoB(TestWorldFixture fixture, bool tint, bool withModifiers, bool custom, int enchant)
    {
        var item = MakeItem(fixture, tint, withModifiers, custom, enchant);
        var tile = new ItemTile { X = 3, Y = 4, ItemSlot = new ItemSlot { Item = item, Stack = 2 } };
        return P.MakeObject(tile);
    }

    [Fact]
    public void MakeObject_both_modifiers_colours_enchant_star_tint()
    {
        using var fixture = new TestWorldFixture();

        Assert.Equal("DOB10,5,0,0,3,4,Ancient,Sword,of the Bear,2,0,0,0,*,FFA21A,3FD6C6,7,FFA21A",
            DoB(fixture, tint: false, withModifiers: true, custom: false, enchant: 7));
    }

    [Fact]
    public void MakeObject_both_modifiers_colours_enchant_rgba_tint()
    {
        using var fixture = new TestWorldFixture();

        Assert.Equal("DOB10,5,0,0,3,4,Ancient,Sword,of the Bear,2,0,0,0,10,20,30,40,FFA21A,3FD6C6,7,FFA21A",
            DoB(fixture, tint: true, withModifiers: true, custom: false, enchant: 7));
    }

    [Fact]
    public void MakeObject_no_modifiers_tail_is_empty_empty_zero_empty()
    {
        using var fixture = new TestWorldFixture();

        Assert.Equal("DOB10,5,0,0,3,4,,Sword,,2,0,0,0,*,,,0,",
            DoB(fixture, tint: false, withModifiers: false, custom: false, enchant: 0));
    }

    [Fact]
    public void MakeObject_custom_hides_texts_but_sends_colours()
    {
        using var fixture = new TestWorldFixture();

        Assert.Equal("DOB10,5,0,0,3,4,,My Sword,,2,0,0,0,*,FFA21A,3FD6C6,3,FFA21A",
            DoB(fixture, tint: false, withModifiers: true, custom: true, enchant: 3));
    }

    private static (Item item, ItemModifier title, ItemModifier surname) MakeSlotItem(TestWorldFixture fixture)
    {
        var (title, surname) = AddModifiers(fixture);
        var template = AddTemplate(fixture, tint: true);
        var item = new Item();
        item.LoadFromTemplate(template);
        item.SetModifierRef(ItemProperty.TitleId, title);
        item.SetModifierRef(ItemProperty.SurnameId, surname);
        item.ItemProperties[ItemProperty.EnchantEarth] = 7;
        item.IsBound = true;
        return (item, title, surname);
    }

    [Fact]
    public void ItemSlot_first_47_fields_keep_positions_and_tail_follows_bound_ending_in_glow()
    {
        using var fixture = new TestWorldFixture();
        var (item, title, surname) = MakeSlotItem(fixture);

        var fields = P.ItemSlot(item, fixture.World, 1, 1).Split('|');

        Assert.Equal(51, fields.Length);
        Assert.Equal("1", fields[0]);
        Assert.Equal("10", fields[1]);
        Assert.Equal("5", fields[2]);
        Assert.Equal("Ancient", fields[3]);
        Assert.Equal("Sword", fields[4]);
        Assert.Equal("of the Bear", fields[5]);
        Assert.Equal("1", fields[6]);
        Assert.Equal("0", fields[7]);
        Assert.Equal("0", fields[8]);
        Assert.Equal("A Sword", fields[9]);
        Assert.Equal("0", fields[27]);
        Assert.Equal("0", fields[28]);
        Assert.Equal("0", fields[35]);
        Assert.Equal(item.BodyType.ToString(), fields[36]);
        Assert.Equal(((int)item.UseType).ToString(), fields[37]);
        Assert.Equal("10", fields[39]);
        Assert.Equal("20", fields[40]);
        Assert.Equal("30", fields[41]);
        Assert.Equal("40", fields[42]);
        Assert.Equal("gold", fields[43]);
        Assert.Equal("0", fields[45]);
        Assert.Equal("1", fields[46]);
        Assert.Equal("FFA21A", fields[47]);
        Assert.Equal("3FD6C6", fields[48]);
        Assert.Equal("7", fields[49]);
        Assert.Equal("FFA21A", fields[50]);
    }

    private static string[] Tail(string packet, string prefix)
    {
        var fields = packet[prefix.Length..].Split('|');
        return [fields[^4], fields[^3], fields[^2], fields[^1]];
    }

    [Fact]
    public void Slot_packets_carry_the_name_parts_tail()
    {
        using var fixture = new TestWorldFixture();
        var (item, _, _) = MakeSlotItem(fixture);
        var window = new Window { ID = 5 };
        var expected = new[] { "FFA21A", "3FD6C6", "7", "FFA21A" };

        Assert.Equal(expected, Tail(P.InventorySlot(item, fixture.World, 1, 1), "SIS"));
        Assert.Equal(expected, Tail(P.BankSlot(window, item, fixture.World, 1, 1), "SBS"));
        Assert.Equal(expected, Tail(P.CombineSlot(window, item, fixture.World, 1, 1), "SCS"));
        Assert.Equal(expected, Tail(P.GenericWindowSlot(window, item, fixture.World, 1, 1), "GWS5|"));
    }

    [Fact]
    public void VendorItemSlot_payload_is_unchanged()
    {
        using var fixture = new Goose.Tests.Fixtures.VendorFixture();
        var template = new ItemTemplate
        {
            ID = 1, Name = "Sword", Description = "A Sword",
            UseType = ItemTemplate.UseTypes.Weapon,
            Slot = ItemTemplate.ItemSlots.OneHanded,
            BaseStats = new AttributeSet(),
            GraphicR = 255, GraphicG = 255, GraphicB = 255, GraphicA = 100,
            StackSize = 1, ScriptParams = "",
        };
        fixture.World.ItemHandler.AddTemplate(template);

        Assert.Equal(
            "3|0|0||Sword||5|0|0|A Sword|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0|0||0|11|3|0|255|255|255|100|gold||0",
            P.VendorItemSlot(template, fixture.World, fixture.Vendor, 3, 5));
    }
}
