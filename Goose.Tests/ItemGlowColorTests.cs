using Goose;
using Xunit;

namespace Goose.Tests;

public class ItemGlowColorTests
{
    private static Item MakeItem(ItemModifier? title, ItemModifier? surname)
    {
        var item = new Item();
        if (title is not null)
            item.SetModifierRef(ItemProperty.TitleId, title);
        if (surname is not null)
            item.SetModifierRef(ItemProperty.SurnameId, surname);
        return item;
    }

    private static ItemModifier Modifier(int id, double chance, string color) =>
        new() { Id = id, Name = "m" + id, Chance = chance, Color = color };

    [Fact]
    public void Rarer_surname_beats_more_common_title()
    {
        var item = MakeItem(Modifier(1, 5, "4AA3FF"), Modifier(2, 0.5, "FFA21A"));

        Assert.Equal("FFA21A", item.GlowColor);
    }

    [Fact]
    public void Rarer_title_beats_more_common_surname()
    {
        var item = MakeItem(Modifier(1, 0.5, "FFA21A"), Modifier(2, 5, "6FD36F"));

        Assert.Equal("FFA21A", item.GlowColor);
    }

    [Fact]
    public void Equal_chances_use_the_title()
    {
        var item = MakeItem(Modifier(1, 2, "B57BFF"), Modifier(2, 2, "4AA3FF"));

        Assert.Equal("B57BFF", item.GlowColor);
    }

    [Fact]
    public void Uncoloured_rarer_title_falls_back_to_surname_colour()
    {
        var item = MakeItem(Modifier(1, 0.1, ""), Modifier(2, 5, "6FD36F"));

        Assert.Equal("6FD36F", item.GlowColor);
    }

    [Fact]
    public void Uncoloured_rarer_surname_falls_back_to_title_colour()
    {
        var item = MakeItem(Modifier(1, 5, "6FD36F"), Modifier(2, 0.1, ""));

        Assert.Equal("6FD36F", item.GlowColor);
    }

    [Fact]
    public void Single_part_uses_its_colour()
    {
        Assert.Equal("4AA3FF", MakeItem(Modifier(1, 5, "4AA3FF"), null).GlowColor);
        Assert.Equal("FFA21A", MakeItem(null, Modifier(2, 5, "FFA21A")).GlowColor);
    }

    [Fact]
    public void No_modifiers_has_no_glow()
    {
        Assert.Equal("", MakeItem(null, null).GlowColor);
    }
}
