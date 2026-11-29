using Goose;
using Goose.Testing;
using Xunit;

namespace Goose.IntegrationTests;

public sealed class TameWithBaitScriptTests
{
    private sealed class Kit : IDisposable
    {
        public TestWorldFixture Fixture { get; }
        public TestWorldFixture.CapturingPlayer Player { get; }
        public NPC Npc { get; }
        public SpellEffect Effect { get; }
        private readonly Dictionary<int, ItemTemplate> _baits = new();
        private readonly string _dbPath =
            Path.Combine(Path.GetTempPath(), "tame-with-bait-" + Guid.NewGuid().ToString("N") + ".db");

        public Kit(Random? random = null, Action<GooseSettings>? settings = null, PropertiesDictionary? npcProperties = null)
        {
            Fixture = new TestWorldFixture(s =>
            {
                s.PetCountLimit = 5;
                settings?.Invoke(s);
            }, random);
            var map = Fixture.AddBaseMap(1, "Test");
            Player = Fixture.CommandPlayerOn(map, 1, 1);
            Player.PlayerID = 42;
            Fixture.World.Database.Start(_dbPath);
            Fixture.World.Database.Execute(conn =>
            {
                using var command = conn.CreateCommand();
                command.CommandText = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sql", "pets.sql"));
                command.ExecuteNonQuery();
            });
            Player.BaseStats = new AttributeSet { HP = 1000, MP = 1000 };
            var template = Fixture.AddNpcTemplate(1, "Wolf", t =>
            {
                t.MoveSpeed = 1;
                t.BaseStats = new AttributeSet { HP = 100 };
            });
            Npc = Fixture.SpawnNpc(map, 2, 1, template, properties: npcProperties);
            foreach (var id in new[] { 541, 616 })
                _baits[id] = Fixture.AddBaseItemTemplate(id, "Pet Bait", ItemTemplate.UseTypes.OneTime, t => t.StackSize = 10);
            Effect = new SpellEffect
            {
                ID = 349,
                Name = "Tame With Bait",
                EffectType = SpellEffect.EffectTypes.Script,
                ScriptParams = "541 616",
                Script = Fixture.CompileSpellEffectScript(
                    File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "SpellScripts", "TameWithBait.csx")),
                    "TameWithBait.csx"),
            };
        }

        public void GiveBait(int templateId, long stack)
        {
            var item = new Item();
            item.LoadFromTemplate(_baits[templateId]);
            Player.Inventory.AddItem(item, stack, Fixture.World);
        }

        public bool Cast()
        {
            Player.Sent.Clear();
            return Effect.Script!.Object.Cast(Effect, Player, Npc, Fixture.World);
        }

        public void AddPets(int count)
        {
            for (int i = 1; i <= count; i++)
                Player.Pets.Add(new Pet
                {
                    PetID = i,
                    Name = "Pet" + i,
                    Owner = Player,
                    Level = 1,
                    BaseStats = new AttributeSet(),
                    MaxStats = new AttributeSet(),
                    Class = Fixture.World.ClassHandler.GetClass(0)!,
                });
        }

        public void Dispose()
        {
            Fixture.World.Database.Stop();
            Fixture.Dispose();
            foreach (var suffix in new[] { "", "-wal", "-shm" })
                if (File.Exists(_dbPath + suffix)) File.Delete(_dbPath + suffix);
        }
    }

    [Fact]
    public void Tames_the_target_and_uses_one_bait()
    {
        using var kit = new Kit(new FixedRandom(1));
        kit.GiveBait(541, 3);

        Assert.True(kit.Cast());

        Assert.Single(kit.Player.Pets);
        Assert.Equal(2, kit.Player.Inventory.GetItemCount(541));
        Assert.Contains(kit.Player.Sent, p => p.Contains("Successfully tamed Wolf."));
    }

    [Fact]
    public void A_failed_roll_still_uses_a_bait()
    {
        using var kit = new Kit(new FixedRandom(100));
        kit.Player.BaseStats = new AttributeSet { HP = 1, MP = 1 };
        kit.GiveBait(541, 2);

        Assert.False(kit.Cast());

        Assert.Empty(kit.Player.Pets);
        Assert.Equal(1, kit.Player.Inventory.GetItemCount(541));
        Assert.Contains(kit.Player.Sent, p => p.Contains("Failed to tame Wolf."));
    }

    [Fact]
    public void Any_listed_bait_works()
    {
        using var kit = new Kit(new FixedRandom(1));
        kit.GiveBait(616, 1);

        Assert.True(kit.Cast());

        Assert.Equal(0, kit.Player.Inventory.GetItemCount(616));
    }

    [Fact]
    public void Without_bait_nothing_happens_and_the_player_is_told()
    {
        using var kit = new Kit(new FixedRandom(1));

        Assert.False(kit.Cast());

        Assert.Empty(kit.Player.Pets);
        Assert.Contains(kit.Player.Sent, p => p.Contains("You need a Pet Bait to tame."));
    }

    [Fact]
    public void At_max_pets_the_bait_is_kept()
    {
        using var kit = new Kit(new FixedRandom(1), s => s.PetCountLimit = 1);
        kit.AddPets(1);
        kit.GiveBait(541, 1);

        Assert.False(kit.Cast());

        Assert.Single(kit.Player.Pets);
        Assert.Equal(1, kit.Player.Inventory.GetItemCount(541));
        Assert.Contains(kit.Player.Sent, p => p.Contains("You have reached the maximum amount of pets."));
    }

    [Fact]
    public void An_untameable_target_keeps_the_bait()
    {
        using var kit = new Kit(new FixedRandom(1), npcProperties: new PropertiesDictionary { ["untameable"] = true });
        kit.GiveBait(541, 1);

        Assert.False(kit.Cast());

        Assert.Empty(kit.Player.Pets);
        Assert.Equal(1, kit.Player.Inventory.GetItemCount(541));
        Assert.Contains(kit.Player.Sent, p => p.Contains("Wolf can't be tamed."));
    }

    private sealed class FixedRandom(int value) : Random
    {
        public override int Next(int minValue, int maxValue) => Math.Clamp(value, minValue, maxValue - 1);
    }
}
