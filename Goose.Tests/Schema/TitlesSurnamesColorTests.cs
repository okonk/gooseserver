using CsvToSql.Core.Schema;

namespace Goose.Tests.Schema;

public class TitlesSurnamesColorTests
{
    [Theory]
    [InlineData("item_titles")]
    [InlineData("item_surnames")]
    public void Color_is_the_last_column_and_defaults_to_blank(string table)
    {
        var t = SchemaRegistry.Tables.Single(x => x.Table == table);
        var last = t.Columns[^1];

        Assert.Equal("color", last.Name);
        Assert.Equal("''", last.Default);
    }

    [Theory]
    [InlineData("item_titles")]
    [InlineData("item_surnames")]
    public void Declares_a_single_column_color_composite(string table)
    {
        var t = SchemaRegistry.Tables.Single(x => x.Table == table);

        Assert.Contains(t.Composites, c => c.Kind == CompositeKind.Color && c.Columns.SequenceEqual(new[] { "color" }));
    }
}
