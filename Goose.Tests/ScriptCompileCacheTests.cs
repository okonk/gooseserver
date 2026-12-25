using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests;

public class ScriptCompileCacheTests
{
    private const string Counter = """
        #load "Part.csx"
        public class CounterScript : BaseMapScript
        {
            private static int count;
            public override string ToString() => $"{Part.Name}{++count}";
        }
        return typeof(CounterScript);
        """;

    private static Script<IMapScript> Compile(TestWorldFixture fixture, string partName)
    {
        var directory = Path.Combine(fixture.DataDirectory, "Scripts", "Map");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "Part.csx"),
            $"public static class Part {{ public const string Name = \"{partName}\"; }}");
        return fixture.CompileMapScript(Counter, "CacheCounter.csx");
    }

    [Fact]
    public void Identical_scripts_do_not_share_static_state()
    {
        using var a = new TestWorldFixture();
        using var b = new TestWorldFixture();

        Assert.Equal("same1", Compile(a, "same").Object.ToString());
        Assert.Equal("same1", Compile(b, "same").Object.ToString());
    }

    [Fact]
    public void Changing_a_loaded_file_recompiles()
    {
        using var fixture = new TestWorldFixture();
        var script = Compile(fixture, "old");
        Assert.Equal("old1", script.Object.ToString());

        File.WriteAllText(Path.Combine(fixture.DataDirectory, "Scripts", "Map", "Part.csx"),
            "public static class Part { public const string Name = \"new\"; }");
        script.LoadScript();

        Assert.Equal("new1", script.Object.ToString());
    }
}
