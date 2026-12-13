using Goose.Testing;
using Xunit;

namespace Goose.Tests;

public class PetKillRewardTests : IDisposable
{
    private readonly TestWorldFixture fixture;
    private readonly Map map;
    private readonly NPCTemplate template;

    public PetKillRewardTests()
    {
        fixture = new TestWorldFixture();
        map = fixture.AddBaseMap(1, "m", 20, 20);
        template = fixture.AddNpcTemplate(1, "Mob", t => t.Experience = 100);
    }

    public void Dispose() => fixture.Dispose();

    private GameWorld World => fixture.World;

    private Pet NewPet(Player owner)
    {
        var klass = new Class { ClassID = 77, ClassName = "PetClass", ACMultiplier = 1.0 };
        klass.AddLevel(new ClassLevel { Level = 1, ClassID = 77, BaseStats = new AttributeSet() });

        return new Pet
        {
            LoginID = 1001,
            Name = "Pet",
            Owner = owner,
            Level = 1,
            Class = klass,
            BaseStats = new AttributeSet { HP = 100 },
            MaxStats = new AttributeSet { HP = 100 },
            Map = map,
            MapID = map.ID,
            MapX = 5,
            MapY = 6,
        };
    }

    private NPC Spawn() => fixture.SpawnNpc(map, 5, 5, template, false);

    [Fact]
    public void Solo_kill_records_last_kill()
    {
        var player = fixture.PlayerOn(map, 5, 6);

        Spawn().Attacked(player, 1000, World);

        Assert.True(player.HasRecentKill(World));
    }

    [Fact]
    public void Player_with_no_kills_has_no_recent_kill()
    {
        var player = fixture.PlayerOn(map, 5, 6);

        Assert.False(player.HasRecentKill(World));
    }

    [Fact]
    public void Pet_kill_without_recent_owner_kill_gives_no_experience()
    {
        var owner = fixture.PlayerOn(map, 5, 6);
        var pet = NewPet(owner);

        Spawn().Attacked(pet, 1000, World);

        Assert.Equal(0, owner.Experience);
        Assert.Equal(0, pet.Experience);
        Assert.False(owner.HasRecentKill(World));
    }

    [Fact]
    public void Pet_kill_after_recent_owner_kill_gives_experience()
    {
        var owner = fixture.PlayerOn(map, 5, 6);
        var pet = NewPet(owner);
        Spawn().Attacked(owner, 1000, World);
        long ownerExp = owner.Experience;

        Spawn().Attacked(pet, 1000, World);

        Assert.Equal(ownerExp + 100, owner.Experience);
        Assert.Equal(100, pet.Experience);
    }

    [Fact]
    public void Pet_kill_after_expired_owner_kill_gives_no_experience()
    {
        var owner = fixture.PlayerOn(map, 5, 6);
        var pet = NewPet(owner);
        owner.LastKill = World.TimeNow - (World.Settings.PetKillRewardWindow * World.TimerFrequency) - 1;

        Spawn().Attacked(pet, 1000, World);

        Assert.Equal(0, owner.Experience);
    }

    [Fact]
    public void Group_kill_does_not_record_last_kill()
    {
        var a = fixture.PlayerOn(map, 5, 6);
        var b = fixture.PlayerOn(map, 6, 5);
        var group = new Group();
        foreach (var p in new[] { a, b })
        {
            p.Group = group;
            group.Players.Add(p);
        }

        Spawn().Attacked(a, 1000, World);

        Assert.False(a.HasRecentKill(World));
        Assert.False(b.HasRecentKill(World));
    }
}
