using Goose.Tests.Fakes;

namespace Goose.Tests;

public class ItemModifierColorTests
{
    [Theory]
    [InlineData("#FFA21A", "FFA21A")]
    [InlineData("#00bb99", "00BB99")]
    [InlineData("#a21aff", "A21AFF")]
    public void Valid_hex_colors_load_in_the_uppercase_wire_form(string raw, string wire)
        => Assert.Equal(wire, ItemModifier.NormalizeColor(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#FFF")]
    [InlineData("red")]
    [InlineData("#FFA21")]
    [InlineData("#FFA21AA")]
    [InlineData("#FFA21AA1")]
    [InlineData("#GGHHII")]
    [InlineData("FFA21A")]
    [InlineData("#FFA21G")]
    [InlineData("##FFA21A")]
    public void Non_wire_form_values_are_rejected(string? raw)
        => Assert.Equal("", ItemModifier.NormalizeColor(raw));

    private static Dictionary<string, object> Row(string? color = "#a1b2c3")
    {
        var row = new Dictionary<string, object>
        {
            ["id"] = 100000,
            ["name"] = "of Speed",
            ["min_level"] = 0,
            ["max_level"] = 0,
            ["min_experience"] = 0L,
            ["max_experience"] = 0L,
            ["item_usetype"] = 0,
            ["item_slot"] = 20,
            ["chance"] = 0.0,
            ["script_path"] = "",
            ["script_params"] = "",
        };
        if (color is not null)
            row["color"] = color;
        return row;
    }

    private static ItemModifier Load(Dictionary<string, object> row, Dictionary<int, ItemModifier>? modifiers = null)
    {
        modifiers ??= new Dictionary<int, ItemModifier>();
        var modifier = ItemModifier.FromReader(new FakeDbDataReader(row), null!, modifiers);
        modifiers[modifier.Id] = modifier;
        return modifier;
    }

    [Fact]
    public void A_valid_color_loads_as_the_uppercase_wire_form()
        => Assert.Equal("A1B2C3", Load(Row("#a1b2c3")).Color);

    [Fact]
    public void A_blank_color_loads_blank()
        => Assert.Equal("", Load(Row("")).Color);

    [Fact]
    public void A_missing_color_column_loads_blank()
        => Assert.Equal("", Load(Row(null)).Color);

    [Fact]
    public void A_rejected_color_loads_blank()
        => Assert.Equal("", Load(Row("#FFF")).Color);

    [Fact]
    public void A_blank_color_clears_a_previously_loaded_one_in_place()
    {
        var modifiers = new Dictionary<int, ItemModifier>();
        var first = Load(Row("#a1b2c3"), modifiers);
        var second = Load(Row(""), modifiers);

        Assert.Same(first, second);
        Assert.Equal("", second.Color);
    }
}
