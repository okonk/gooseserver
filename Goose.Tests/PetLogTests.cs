using Goose.Events;
using Goose.Testing;

namespace Goose.Tests;

public sealed class PetLogTests : IDisposable
{
    private readonly TestWorldFixture fixture = new(s =>
    {
        s.PetIdleTimeout = 300;
        s.ActivePetLimit = 3;
        s.PetCountLimit = 5;
    });
    private readonly Map map;
    private readonly TestWorldFixture.CapturingPlayer owner;
    private readonly Pet pet;

    public PetLogTests()
    {
        this.World.Database.Start(Path.Combine(this.fixture.DataDirectory, "test.db"));
        this.World.Database.Execute(conn =>
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", "pets.sql"));
            cmd.ExecuteNonQuery();
        });
        this.map = this.fixture.AddBaseMap(56, "Test");
        this.map.CanSpawnPets = true;
        this.owner = this.fixture.CommandPlayerOn(this.map, 3, 4, "Wourldd");
        this.owner.PlayerID = 109;
        this.pet = new Pet
        {
            PetID = 31,
            Name = "Rex",
            Owner = this.owner,
            Level = 1,
            BaseStats = new AttributeSet { HP = 10 },
            MaxStats = new AttributeSet { HP = 10 },
            Class = this.fixture.World.ClassHandler.GetClass(0)!,
        };
        this.owner.Pets.Add(this.pet);
    }

    public void Dispose() => this.fixture.Dispose();

    private GameWorld World => this.fixture.World;

    private Log Only(Log.Types type) => Assert.Single(this.World.LogHandler.Pending, l => l.Type == type);

    private void Spawn() => Assert.True(PetOperations.TrySpawn(this.owner, this.pet, PetSpawnSource.Command, this.World).Ok);

    [Fact]
    public void A_command_spawn_is_logged_with_owner_place_and_idle_time()
    {
        this.owner.LastActive = this.World.TimeNow - 40 * this.World.TimerFrequency;

        this.fixture.RunCommand(this.owner, "/petspawn 31");

        var log = this.Only(Log.Types.PetSpawn);
        Assert.Equal((109, 56, 3, 4), (log.PlayerID, log.MapID, this.pet.MapX, this.pet.MapY));
        Assert.Equal((this.pet.MapX, this.pet.MapY), (log.MapX, log.MapY));
        Assert.Matches(@"^pet 31 \(Rex\): via=Command idle=4\d\.\d{3}s$", log.Text);
    }

    [Fact]
    public void Refused_attempts_are_counted_on_the_next_spawn_only()
    {
        this.pet.NextRespawnTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 100;
        for (int i = 0; i < 5; i++) this.fixture.RunCommand(this.owner, "/petspawn 31");
        Assert.Empty(this.World.LogHandler.Pending);

        this.pet.NextRespawnTime = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 7;
        this.Spawn();
        Assert.Matches(@" ready=[78]\.\d{3}s refused=5 over=\d+\.\d{3}s$", this.Only(Log.Types.PetSpawn).Text);

        this.pet.Destroy(this.World, PetDespawnReason.Menu);
        this.Spawn();
        Assert.DoesNotContain("refused", this.World.LogHandler.Pending.Last().Text);
    }

    [Theory]
    [InlineData(false, "Idle")]
    [InlineData(true, "MapChange")]
    public void Automatic_despawns_log_why(bool ownerMoved, string reason)
    {
        this.Spawn();
        if (ownerMoved) this.owner.Map = this.fixture.AddBaseMap(57, "Other");
        else this.owner.LastActive = this.World.TimeNow - 301 * this.World.TimerFrequency;

        new PetMoveEvent { Player = this.pet }.Ready(this.World);

        var log = this.Only(Log.Types.PetDespawn);
        Assert.Equal((109, 56), (log.PlayerID, log.MapID));
        Assert.Matches($@"^pet 31 \(Rex\): reason={reason} alive=\d+\.\d{{3}}s$", log.Text);
        Assert.False(this.pet.IsAlive);
    }

    [Fact]
    public void Idle_despawn_while_attacking_is_logged()
    {
        this.Spawn();
        this.pet.Mode = Pet.Modes.Attack;
        this.pet.Target = this.owner;
        this.owner.LastActive = this.World.TimeNow - 301 * this.World.TimerFrequency;

        new PetAttackEvent { Player = this.pet }.Ready(this.World);

        Assert.Contains("reason=Idle", this.Only(Log.Types.PetDespawn).Text);
    }

    [Fact]
    public void A_killed_pet_logs_its_killer()
    {
        this.Spawn();
        var npc = this.fixture.SpawnNpc(this.map, 5, 5, this.fixture.AddNpcTemplate(1, "Ghast"));

        this.pet.Attacked(npc, 1000, this.World);

        Assert.EndsWith(" by=Ghast", this.Only(Log.Types.PetDespawn).Text);
        Assert.Contains("reason=Killed", this.Only(Log.Types.PetDespawn).Text);
    }

    [Fact]
    public void Dismissing_by_spell_is_logged_once()
    {
        this.Spawn();

        Assert.True(new SpellEffect().CastPetDestroySpell(this.owner, this.pet, this.World));
        new SpellEffect().CastPetDestroySpell(this.owner, this.pet, this.World);

        Assert.Contains("reason=Spell", this.Only(Log.Types.PetDespawn).Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Releasing_is_logged_whether_or_not_the_pet_is_out(bool spawned)
    {
        if (spawned) this.Spawn();

        PetOperations.Release(this.owner, this.pet, this.World);

        Assert.StartsWith("pet 31 (Rex): level=1 exp=0", this.Only(Log.Types.PetRelease).Text);
        Assert.Equal(spawned ? 1 : 0, this.World.LogHandler.Pending.Count(l => l.Type == Log.Types.PetDespawn));
    }

    [Fact]
    public void Taming_is_logged_with_the_new_pets_id()
    {
        this.owner.BaseStats.HP = 1000;
        var npc = this.fixture.SpawnNpc(this.map, 5, 5, this.fixture.AddNpcTemplate(1, "Ghast", t => t.MoveSpeed = 1));

        Assert.True(new SpellEffect().CastTameSpell(this.owner, npc, this.World));

        var tamed = this.owner.Pets.Last();
        Assert.NotEqual(0, tamed.PetID);
        Assert.Equal($"pet {tamed.PetID} (Ghast)", this.Only(Log.Types.PetTame).Text);
    }
}
