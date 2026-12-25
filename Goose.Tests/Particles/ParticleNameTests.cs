using Xunit;

namespace Goose.Tests.Particles;

public class ParticleNameTests
{
    [Theory]
    [InlineData("ember")]
    [InlineData("fire.burst_1-A")]
    [InlineData("a")]
    [InlineData("_x")]
    [InlineData("9")]
    public void IsValid_accepts_ascii_letters_digits_and_the_separators(string name)
        => Assert.True(ParticleName.IsValid(name));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a,b")]
    [InlineData("a\x1b")]
    [InlineData("a b")]
    [InlineData("a/b")]
    [InlineData("é")]
    [InlineData("aé")]
    public void IsValid_rejects_everything_else(string? name)
        => Assert.False(ParticleName.IsValid(name));

    [Fact]
    public void From_returns_the_value_when_it_is_a_valid_string()
    {
        var properties = new PropertiesDictionary { [ParticleName.PropertyKey] = "ember" };
        Assert.Equal("ember", ParticleName.From(properties));
    }

    [Fact]
    public void From_returns_null_for_a_missing_key()
        => Assert.Null(ParticleName.From(new PropertiesDictionary()));

    [Fact]
    public void From_returns_null_for_a_null_value()
    {
        var properties = new PropertiesDictionary { [ParticleName.PropertyKey] = null };
        Assert.Null(ParticleName.From(properties));
    }

    [Fact]
    public void From_returns_null_for_a_non_string_value()
    {
        var properties = new PropertiesDictionary { [ParticleName.PropertyKey] = 7 };
        Assert.Null(ParticleName.From(properties));
    }

    [Fact]
    public void From_returns_null_for_an_invalid_string()
    {
        var properties = new PropertiesDictionary { [ParticleName.PropertyKey] = "a,b" };
        Assert.Null(ParticleName.From(properties));
    }

    [Fact]
    public void The_property_key_is_particle()
        => Assert.Equal("particle", ParticleName.PropertyKey);
}
