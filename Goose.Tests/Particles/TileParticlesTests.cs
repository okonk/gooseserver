using Goose.Testing;

namespace Goose.Tests.Particles;

public class TileParticlesTests
{
    private sealed class Kit : IDisposable
    {
        public Kit()
        {
            this.Fixture = new TestWorldFixture();
            this.World = this.Fixture.World;
            this.Map = this.Fixture.AddBaseMap(1, "Town");
            this.Player = this.Fixture.CommandPlayerOn(this.Map, 2, 2);
            this.Player.LoginID = 7;
            this.Map.Players.Add(this.Player);
        }

        public TestWorldFixture Fixture { get; }
        public GameWorld World { get; }
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }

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

    private static long Ms(string amp)
        => long.Parse(amp.Split(',')[3]);

    [Fact]
    public void Set_sends_amp_to_everyone_on_the_map()
    {
        using var kit = new Kit();
        var joiner = kit.Joiner();

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 5));

        Assert.InRange(Ms(Amps(kit.Player).Last()), 4_900, 5_000);
        Assert.InRange(Ms(Amps(joiner).Last()), 4_900, 5_000);
    }

    [Fact]
    public void Set_validates_name_seconds_and_bounds()
    {
        using var kit = new Kit();

        Assert.False(kit.Map.TileParticles.Set(2, 2, "bad name", kit.World));
        Assert.False(kit.Map.TileParticles.Set(2, 2, "", kit.World));
        Assert.False(kit.Map.TileParticles.Set(2, 2, null!, kit.World));
        Assert.False(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 0));
        Assert.False(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, -5));
        Assert.False(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, double.NaN));
        Assert.False(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, double.PositiveInfinity));
        Assert.Empty(Amps(kit.Player));
        Assert.Empty(Rmps(kit.Player));

        Assert.False(kit.Map.TileParticles.Set(0, 1, "ember", kit.World));
        Assert.False(kit.Map.TileParticles.Set(-1, 1, "ember", kit.World));
        Assert.False(kit.Map.TileParticles.Set(kit.Map.Width + 1, 1, "ember", kit.World));
        Assert.False(kit.Map.TileParticles.Set(1, 0, "ember", kit.World));
        Assert.False(kit.Map.TileParticles.Set(1, -1, "ember", kit.World));
        Assert.False(kit.Map.TileParticles.Set(1, kit.Map.Height + 1, "ember", kit.World));
        Assert.Empty(Amps(kit.Player));
        Assert.Empty(Rmps(kit.Player));
    }

    [Fact]
    public void Edge_tiles_are_accepted()
    {
        using var fixture = new TestWorldFixture();
        var world = fixture.World;
        var map = fixture.AddBaseMap(1, "Narrow", 3, 4);
        var player = fixture.CommandPlayerOn(map, 1, 1);
        map.Players.Add(player);

        Assert.True(map.TileParticles.Set(3, 4, "ember", world));
        Assert.True(map.TileParticles.Set(1, 1, "ash", world));
        Assert.True(map.TileParticles.Set(3, 1, "spark", world));
        Assert.True(map.TileParticles.Set(1, 4, "mote", world));

        Assert.Equal(["APM1,1,ash,-1", "APM1,4,mote,-1", "APM3,1,spark,-1", "APM3,4,ember,-1"],
            Amps(player).OrderBy(s => s, StringComparer.Ordinal).ToList());
    }

    [Fact]
    public void Replace_resets_the_expiry_clients_see()
    {
        using var kit = new Kit();

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 60));
        Assert.InRange(Ms(Amps(kit.Player).Last()), 59_900, 60_000);
        kit.Player.Sent.Clear();

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 5));
        Assert.InRange(Ms(Amps(kit.Player).Last()), 4_900, 5_000);
    }

    [Fact]
    public void Persistent_effect_is_sent_as_minus_one()
    {
        using var kit = new Kit();

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World));

        Assert.Equal("APM2,2,ember,-1", Amps(kit.Player).Last());
        Assert.Equal("APM2,2,ember,-1", Amps(kit.Joiner()).Last());
    }

    [Fact]
    public void Joining_player_gets_remaining_time_not_the_original()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 5));
        kit.Player.Sent.Clear();

        Thread.Sleep(2_100);

        var joiner = kit.Joiner();

        var amps = Amps(joiner);
        Assert.Single(amps);
        Assert.StartsWith("APM2,2,ember,", amps[0]);
        Assert.InRange(Ms(amps[0]), 2_500, 4_500);
        Assert.Empty(Rmps(joiner));
    }

    [Fact]
    public void Expired_entries_are_never_sent()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 1));
        kit.Player.Sent.Clear();

        Thread.Sleep(1_100);

        var joiner = kit.Joiner();

        Assert.Empty(Amps(joiner));
        Assert.Empty(Rmps(joiner));
    }

    [Fact]
    public void Joining_prunes_expired_tiles_and_sends_only_the_live_ones()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(1, 1, "ember", kit.World, 1));
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ash", kit.World, 1));
        Assert.True(kit.Map.TileParticles.Set(3, 3, "spark", kit.World, 60));
        kit.Player.Sent.Clear();

        Thread.Sleep(1_100);

        var joiner = kit.Joiner();

        Assert.Single(Amps(joiner));
        Assert.StartsWith("APM3,3,spark,", Amps(joiner)[0]);
        Assert.InRange(Ms(Amps(joiner)[0]), 58_000, 59_900);
        Assert.Empty(Rmps(joiner));
    }

    [Fact]
    public void Remove_sends_rpm_and_a_later_joiner_gets_nothing()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 60));
        kit.Player.Sent.Clear();

        Assert.True(kit.Map.TileParticles.Remove(2, 2, "ember", kit.World));
        Assert.Equal("RPM2,2,ember", Rmps(kit.Player).Last());

        var joiner = kit.Joiner();
        Assert.Empty(Amps(joiner));
        Assert.Empty(Rmps(joiner));

        Assert.False(kit.Map.TileParticles.Remove(2, 2, "ember", kit.World));
        Assert.Empty(Rmps(kit.Player).Skip(1).ToList());
    }

    [Fact]
    public void Remove_of_an_expired_entry_is_silent()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 1));
        kit.Player.Sent.Clear();

        Thread.Sleep(1_100);

        Assert.False(kit.Map.TileParticles.Remove(2, 2, "ember", kit.World));
        Assert.Empty(Amps(kit.Player));
        Assert.Empty(Rmps(kit.Player));

        var joiner = kit.Joiner();
        Assert.Empty(Amps(joiner));
    }

    [Fact]
    public void Two_names_coexist_on_one_tile()
    {
        using var kit = new Kit();
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 60));
        Assert.True(kit.Map.TileParticles.Set(2, 2, "ash", kit.World, 30));
        kit.Player.Sent.Clear();

        var joiner = kit.Joiner();
        Assert.Equal(2, Amps(joiner).Count);
        Assert.StartsWith("APM2,2,ember,", Amps(joiner)[0]);
        Assert.StartsWith("APM2,2,ash,", Amps(joiner)[1]);

        kit.Player.Sent.Clear();
        Assert.True(kit.Map.TileParticles.Remove(2, 2, "ember", kit.World));
        Assert.Equal("RPM2,2,ember", Rmps(kit.Player).Last());

        var secondJoiner = kit.Joiner();
        var amps = Amps(secondJoiner);
        Assert.Single(amps);
        Assert.StartsWith("APM2,2,ash,", amps[0]);
    }

    [Fact]
    public void Two_maps_do_not_share_effects()
    {
        using var kit = new Kit();
        var other = kit.Fixture.AddBaseMap(2, "Dun");
        var otherPlayer = kit.Fixture.CommandPlayerOn(other, 2, 2, "Dunner");
        other.Players.Add(otherPlayer);

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ember", kit.World, 60));

        Assert.Single(Amps(kit.Player));
        Assert.Empty(Amps(otherPlayer));

        var otherJoiner = kit.Fixture.CommandPlayerOn(other, 4, 4, "Dunner2");
        other.AddPlayer(otherJoiner, kit.World);
        Assert.Empty(Amps(otherJoiner));

        kit.Player.Sent.Clear();
        Assert.True(other.TileParticles.Set(2, 2, "ash", kit.World, 60));
        Assert.Single(Amps(otherPlayer));
        Assert.StartsWith("APM2,2,ash,", Amps(otherPlayer)[0]);
        Assert.Empty(Amps(kit.Player));
    }

    [Fact]
    public void Cloned_map_has_its_own_effects()
    {
        using var kit = new Kit();
        var clone = kit.Map.CloneAs(100001, "Town (1)");

        Assert.NotSame(kit.Map.TileParticles, clone.TileParticles);

        Assert.True(clone.TileParticles.Set(2, 2, "ember", kit.World, 60));
        Assert.Empty(Amps(kit.Player));

        Assert.True(kit.Map.TileParticles.Set(2, 2, "ash", kit.World, 60));
        Assert.StartsWith("APM2,2,ash,", Amps(kit.Player).Last());

        var clonePlayer = kit.Fixture.CommandPlayerOn(clone, 3, 3, "Cloner");
        clone.AddPlayer(clonePlayer, kit.World);
        Assert.Single(Amps(clonePlayer));
        Assert.StartsWith("APM2,2,ember,", Amps(clonePlayer)[0]);
    }
}
