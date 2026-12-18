using Goose.Lighting;

namespace Goose.Tests;

public class LightResolverTests
{
    private static readonly LightSourceKey Equip0 = new(LightSourceType.Equipment, 0);
    private static readonly LightSourceKey Equip1 = new(LightSourceType.Equipment, 1);
    private static readonly LightSourceKey Script = new(LightSourceType.Script, 0);

    private static LightState L(int radius, byte priority = 1) => new(radius, 0.8, 0xFFC070FFu, priority);

    [Fact]
    public void FirstSource_BecomesTheLight()
    {
        var r = new LightResolver();

        Assert.True(r.Set(Equip0, L(96)));
        Assert.Equal(L(96), r.Current);
    }

    [Fact]
    public void HigherPriority_Wins()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(200));

        Assert.True(r.Set(Script, L(50, 2)));
        Assert.Equal(L(50, 2), r.Current);
    }

    [Fact]
    public void SamePriority_LargerRadiusWins()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));

        Assert.False(r.Set(Equip1, L(64)));
        Assert.True(r.Set(Equip1, L(128)));
        Assert.Equal(L(128), r.Current);
    }

    [Fact]
    public void RemovingTheWinner_FallsBackToTheNext()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));
        r.Set(Script, L(50, 2));

        Assert.True(r.Set(Script, null));
        Assert.Equal(L(96), r.Current);
        Assert.True(r.Set(Equip0, null));
        Assert.Null(r.Current);
    }

    [Fact]
    public void RemovingALoserOrAMissingKey_ChangesNothing()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));
        r.Set(Equip1, L(64));

        Assert.False(r.Set(Equip1, null));
        Assert.False(r.Set(Script, null));
        Assert.Equal(L(96), r.Current);
    }

    [Fact]
    public void WeakeningTheWinner_ReResolves()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));
        r.Set(Equip1, L(64));

        Assert.True(r.Set(Equip0, L(32)));
        Assert.Equal(L(64), r.Current);
    }

    [Fact]
    public void OffOverride_HidesLowerPriorityLights()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));

        Assert.True(r.Set(Script, LightState.Off(2)));
        Assert.Null(r.Current);
        Assert.True(r.Set(Script, null));
        Assert.Equal(L(96), r.Current);
    }

    [Fact]
    public void RemoveAll_ClearsOneSourceType()
    {
        var r = new LightResolver();
        r.Set(Equip0, L(96));
        r.Set(Equip1, L(128));

        Assert.True(r.RemoveAll(LightSourceType.Equipment));
        Assert.Null(r.Current);
        Assert.False(r.RemoveAll(LightSourceType.Equipment));
    }

    [Fact]
    public void Parse_ReadsRadiusIntensityAndColour()
    {
        var json = new Dictionary<string, object?> { ["radius"] = 96L, ["intensity"] = 0.8, ["color"] = "#ffc070" };

        Assert.True(LightState.TryParse(json, 1, out var light));
        Assert.Equal(new LightState(96, 0.8, 0xFFC070FFu, 1), light);
    }

    [Fact]
    public void Parse_NullIsOffAndJunkIsRejected()
    {
        Assert.True(LightState.TryParse(null, 2, out var off));
        Assert.True(off.IsOff);
        Assert.False(LightState.TryParse("bright", 1, out _));
        Assert.False(LightState.TryParse(new Dictionary<string, object?> { ["radius"] = 96L }, 1, out _));
        Assert.False(LightState.TryParse(new Dictionary<string, object?> { ["radius"] = 96L, ["intensity"] = 1L, ["color"] = "orange" }, 1, out _));
    }

    [Fact]
    public void Parse_ClampsRadiusAndIntensity()
    {
        var json = new Dictionary<string, object?> { ["radius"] = 5000L, ["intensity"] = 3L };

        Assert.True(LightState.TryParse(json, 1, out var light));
        Assert.Equal((LightState.MaxRadius, 1.0, 0xFFFFFFFFu), (light.Radius, light.Intensity, light.Color));
    }

    [Fact]
    public void Parse_PresetByName()
    {
        Assert.True(LightState.TryParse("torch", 2, out var light));
        Assert.Equal(LightState.Presets["torch"] with { Priority = 2 }, light);
        Assert.True(light.Flicker > 0);
    }

    [Fact]
    public void Parse_PresetWithOverrides()
    {
        var json = new Dictionary<string, object?> { ["preset"] = "torch", ["radius"] = 120L, ["flicker"] = 0L };

        Assert.True(LightState.TryParse(json, 1, out var light));
        Assert.Equal(LightState.Presets["torch"] with { Radius = 120, Flicker = 0, Priority = 1 }, light);
    }

    [Fact]
    public void Parse_UnknownPresetIsRejected()
    {
        Assert.False(LightState.TryParse("torhc", 1, out _));
        Assert.False(LightState.TryParse(new Dictionary<string, object?> { ["preset"] = "torhc" }, 1, out _));
        Assert.False(LightState.TryParse(new Dictionary<string, object?> { ["radius"] = 96L, ["intensity"] = 1L, ["flicker"] = "lots" }, 1, out _));
    }
}
