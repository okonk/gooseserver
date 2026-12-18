using System.Text;
using Goose.Lighting;

namespace Goose.Tests;

public class MapLightGroupTests
{
    internal static byte[] Lights(params string[] groups)
    {
        var payload = new MemoryStream();
        var w = new BinaryWriter(payload);
        w.Write((short)1);
        w.Write((byte)groups.Length);
        foreach (string g in groups)
        {
            w.Write((byte)g.Length);
            w.Write(Encoding.ASCII.GetBytes(g));
        }
        w.Write(0);
        return Section("LGHT", payload.ToArray());
    }

    internal static byte[] Section(string tag, byte[] payload)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        w.Write(Encoding.ASCII.GetBytes(tag));
        w.Write(payload.Length);
        w.Write(payload);
        return s.ToArray();
    }

    internal static byte[] Trailer(params byte[][] sections)
        => Encoding.ASCII.GetBytes("GSEC").Concat(sections.SelectMany(x => x)).ToArray();

    [Fact]
    public void ReadsGroupNamesAfterOtherSections()
    {
        byte[] trailer = Trailer(Section("ZZZZ", new byte[] { 1, 2, 3 }), Lights("camp", "house1"));

        Assert.Equal(new[] { "camp", "house1" }, MapSectionReader.ReadLightGroups(trailer));
    }

    [Fact]
    public void NoMagic_MeansNoGroups()
    {
        Assert.Empty(MapSectionReader.ReadLightGroups(new byte[404]));
        Assert.Empty(MapSectionReader.ReadLightGroups([]));
    }

    [Fact]
    public void NewerLightsVersion_IsIgnored()
    {
        byte[] trailer = Trailer(Section("LGHT", new byte[] { 2, 0, 1, 1, (byte)'a' }));

        Assert.Empty(MapSectionReader.ReadLightGroups(trailer));
    }

    [Fact]
    public void TruncatedSection_Throws()
    {
        byte[] trailer = Trailer(Lights("camp"));

        Assert.Throws<InvalidDataException>(() => MapSectionReader.ReadLightGroups(trailer[..^3]));
        Assert.Throws<InvalidDataException>(() => MapSectionReader.ReadLightGroups(Trailer(Section("LGHT", new byte[] { 1, 0, 1, 9, (byte)'a' }))));
    }

    private static byte[] MapFile(int width, int height, byte[] trailer)
    {
        var s = new MemoryStream();
        var w = new BinaryWriter(s);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(width);
        w.Write(height);
        w.Write(new byte[34 * width * height]);
        w.Write(trailer);
        return s.ToArray();
    }

    private static Map Load(byte[] file)
    {
        var map = new Map { ID = 1, Name = "Test" };
        using var reader = new BinaryReader(new MemoryStream(file));
        Map.IllutiaMapLoader(reader, map, null!);
        return map;
    }

    [Fact]
    public void Loader_ReadsGroupsFromTheMapFile()
    {
        Map map = Load(MapFile(3, 2, Trailer(Lights("camp"))));

        Assert.Equal((3, 2), (map.Width, map.Height));
        Assert.Equal(new[] { "camp" }, map.LightGroups);
    }

    [Fact]
    public void Loader_KeepsLoadingMapsWithTheLegacyTrailerOrBadSections()
    {
        Assert.Empty(Load(MapFile(2, 2, new byte[404])).LightGroups);
        Assert.Empty(Load(MapFile(2, 2, Trailer(Lights("camp"))[..^3])).LightGroups);
        Assert.Empty(Load(MapFile(2, 2, [])).LightGroups);
    }

    [Fact]
    public void Clone_CopiesGroupNamesButNotSwitchedState()
    {
        var map = new Map { ID = 1, Name = "Test", Width = 2, Height = 2, LightGroups = ["camp"] };
        map.characters = new ICharacter[9];
        map.tiles = new ITile[9];
        var world = new GameWorld(new GooseSettings { DataPath = Path.GetTempPath() });
        map.SetLightGroup("camp", false, world);

        Map clone = map.CloneAs(2, "Copy");

        Assert.Equal(new[] { "camp" }, clone.LightGroups);
        Assert.Empty(clone.LightGroupStates);
        Assert.False(map.LightGroupStates["camp"]);
    }
}
