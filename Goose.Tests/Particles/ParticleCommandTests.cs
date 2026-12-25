using Goose.Testing;

namespace Goose.Tests.Particles;

public class ParticleCommandTests
{
    private sealed class Kit : IDisposable
    {
        public Kit()
        {
            this.Fixture = new TestWorldFixture();
            this.World = this.Fixture.World;
            this.Map = this.Fixture.AddBaseMap(1, "Town");
            this.Gm = this.Fixture.CommandPlayerOn(this.Map, 5, 5, "Gm");
            this.Gm.LoginID = 7;
            this.Gm.Access = Player.AccessStatus.GameMaster;
            this.Map.AddPlayer(this.Gm, this.World);
        }

        public TestWorldFixture Fixture { get; }
        public GameWorld World { get; }
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Gm { get; }

        public TestWorldFixture.CapturingPlayer Joiner()
        {
            var player = this.Fixture.CommandPlayerOn(this.Map, 3, 3, "Joiner");
            player.LoginID = 8;
            this.Map.AddPlayer(player, this.World);
            return player;
        }

        public void Dispose() => this.Fixture.Dispose();
    }

    private static List<string> Amps(TestWorldFixture.CapturingPlayer player)
        => player.Sent.SelectMany(s => s.Split('\x1')).Where(s => s.StartsWith("APM")).ToList();

    private static List<string> Rmps(TestWorldFixture.CapturingPlayer player)
        => player.Sent.SelectMany(s => s.Split('\x1')).Where(s => s.StartsWith("RPM")).ToList();

    private static List<string> Apcs(TestWorldFixture.CapturingPlayer player)
        => player.Sent.SelectMany(s => s.Split('\x1')).Where(s => s.StartsWith("APC")).ToList();

    private static List<string> Rpcs(TestWorldFixture.CapturingPlayer player)
        => player.Sent.SelectMany(s => s.Split('\x1')).Where(s => s.StartsWith("RPC")).ToList();

    private static List<string> Notices(TestWorldFixture.CapturingPlayer player)
        => player.Sent.Where(s => s.StartsWith("$7")).ToList();

    private static List<string> Usages(TestWorldFixture.CapturingPlayer player)
        => Notices(player).Where(s => s.StartsWith("$7Usage: ")).ToList();

    private static long ApmMs(string apm)
        => long.Parse(apm.Split(',')[3]);

    private static long ApcMs(string apc)
        => long.Parse(apc.Split(',')[2]);

    [Fact]
    public void Character_Set_SendsApcAndReportsSuccess()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember"));

        Assert.Equal("APC7,ember,-1", Apcs(kit.Gm).Last());
        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Particle ember is active."));
        Assert.Equal(
            new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry },
            kit.Gm.Particles.Active(kit.World.TimeNow));
    }

    [Fact]
    public void Character_Set_WithSeconds_SendsTimedApc()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember 5"));

        var apc = Apcs(kit.Gm).Last();
        Assert.StartsWith("APC7,ember,", apc);
        Assert.InRange(ApcMs(apc), 4_900, 5_000);
    }

    [Fact]
    public void Character_Off_RemovesAndReports()
    {
        using var kit = new Kit();
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember"));
        kit.Gm.Sent.Clear();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off ember"));

        Assert.Equal("RPC7,ember", Rpcs(kit.Gm).Last());
        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Removed particle ember."));
        Assert.Empty(kit.Gm.Particles.Active(kit.World.TimeNow));
    }

    [Fact]
    public void Character_Off_NotActive_Reports()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off ember"));

        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Particle ember is not active."));
        Assert.Empty(Rpcs(kit.Gm));
        Assert.Equal(1, Notices(kit.Gm).Count);
    }

    [Fact]
    public void Character_Off_InvalidName_ReportsInvalid()
    {
        using var kit = new Kit();
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember"));
        kit.Gm.Sent.Clear();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off bad/name"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off café"));

        Assert.Equal(2, Notices(kit.Gm).Count(s => s.StartsWith("$7Invalid particle name or tile.")));
        Assert.Empty(Rpcs(kit.Gm));
        Assert.Equal(
            new Dictionary<string, long> { ["ember"] = CharacterParticles.NoExpiry },
            kit.Gm.Particles.Active(kit.World.TimeNow));
    }

    [Fact]
    public void Tile_Set_SendsApmAndReportsSuccess()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember"));

        Assert.Equal("APM2,3,ember,-1", Amps(kit.Gm).Last());
        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Set ember on tile 2,3."));

        var joiner = kit.Joiner();
        Assert.Equal("APM2,3,ember,-1", Amps(joiner).Last());
    }

    [Fact]
    public void Tile_Set_WithSeconds_SendsTimedApm()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember 5"));

        var apm = Amps(kit.Gm).Last();
        Assert.StartsWith("APM2,3,ember,", apm);
        Assert.InRange(ApmMs(apm), 4_900, 5_000);
    }

    [Fact]
    public void Tile_Off_RemovesAndReports()
    {
        using var kit = new Kit();
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember"));
        kit.Gm.Sent.Clear();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 off ember"));

        Assert.Equal("RPM2,3,ember", Rmps(kit.Gm).Last());
        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Removed ember from tile 2,3."));

        var joiner = kit.Joiner();
        Assert.Empty(Amps(joiner));
        Assert.Empty(Rmps(joiner));
    }

    [Fact]
    public void Tile_Off_NotActive_Reports()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 off ember"));

        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Tile 2,3 has no active ember."));
        Assert.Empty(Rmps(kit.Gm));
        Assert.Equal(1, Notices(kit.Gm).Count);
    }

    [Fact]
    public void Tile_Off_OutOfBounds_ReportsInvalid()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 0 5 off ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 5 11 off ember"));

        Assert.Equal(2, Notices(kit.Gm).Count(s => s.StartsWith("$7Invalid particle name or tile.")));
        Assert.Empty(Rmps(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
    }

    [Fact]
    public void Tile_Off_InvalidName_ReportsInvalid_KeepsTheEffect()
    {
        using var kit = new Kit();
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 1 1 ember"));
        kit.Gm.Sent.Clear();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 1 1 off bad/name"));

        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Invalid particle name or tile."));
        Assert.Empty(Rmps(kit.Gm));

        var joiner = kit.Joiner();
        Assert.Equal("APM1,1,ember,-1", Amps(joiner).Last());
    }

    [Fact]
    public void Tile_EdgeTiles_AreAccepted()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 1 1 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 10 10 ash"));

        Assert.Contains(Amps(kit.Gm), s => s.StartsWith("APM1,1,ember,"));
        Assert.Contains(Amps(kit.Gm), s => s.StartsWith("APM10,10,ash,"));
        Assert.Equal(2, Notices(kit.Gm).Count(s => s.StartsWith("$7Set")));
    }

    [Fact]
    public void Tile_OutOfBounds_ReportsInvalid()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 0 5 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 11 5 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 5 0 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 5 11 ember"));

        Assert.Equal(4, Notices(kit.Gm).Count(s => s.StartsWith("$7Invalid particle name or tile.")));
        Assert.Empty(Amps(kit.Gm));
        Assert.Empty(Rmps(kit.Gm));
    }

    [Fact]
    public void InvalidName_ReportsInvalid()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle e/mber"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 e/mber"));

        Assert.Equal(2, Notices(kit.Gm).Count(s => s.StartsWith("$7Invalid particle name or tile.")));
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
    }

    [Fact]
    public void BadNumbers_SendUsage()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember abc"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember 0"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember -5"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember 1,5"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile a 3 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3.5 ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember abc"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 1 1 ember 0"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 1 1 ember -5"));

        Assert.Equal(9, Usages(kit.Gm).Count);
        Assert.Equal(9, Notices(kit.Gm).Count);
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
    }

    [Fact]
    public void MissingArguments_SendUsage()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3"));

        Assert.Equal(5, Usages(kit.Gm).Count);
        Assert.Equal(5, Notices(kit.Gm).Count);
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
    }

    [Fact]
    public void ExtraArguments_SendUsage()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember 5 9"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off ember ash"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember 5 9"));

        Assert.Equal(3, Usages(kit.Gm).Count);
        Assert.Equal(3, Notices(kit.Gm).Count);
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
    }

    [Fact]
    public void ReservedWords_AreCaseInsensitive()
    {
        using var kit = new Kit();

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle off"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 off"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle OFF"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle Tile"));

        Assert.Equal(5, Usages(kit.Gm).Count);
        Assert.Equal(5, Notices(kit.Gm).Count);
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(Amps(kit.Gm));
        Assert.Empty(kit.Gm.Particles.Active(kit.World.TimeNow));

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle OFF ember"));

        Assert.Contains(Notices(kit.Gm), s => s.StartsWith("$7Particle ember is not active."));
        Assert.Empty(Apcs(kit.Gm));
        Assert.Empty(kit.Gm.Particles.Active(kit.World.TimeNow));
    }

    [Fact]
    public void NormalPlayer_Refused()
    {
        using var kit = new Kit();
        kit.Gm.Access = Player.AccessStatus.Normal;

        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle ember"));
        Assert.True(kit.Fixture.RunCommand(kit.Gm, "/particle tile 2 3 ember"));

        Assert.Empty(kit.Gm.Sent);
        Assert.Empty(kit.Gm.Particles.Active(kit.World.TimeNow));
    }
}
