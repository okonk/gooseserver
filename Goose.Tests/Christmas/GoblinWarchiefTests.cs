using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class GoblinWarchiefTests : IDisposable
{
    private const int WarriorId = 98001, FirethrowerId = 98002, HexerId = 98003, WarchiefId = 98010, RootId = 98011;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPCTemplate warchiefTemplate;

    public GoblinWarchiefTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/RaidTiles.csx", "Global/Christmas/GoblinMagic.csx", "Global/Christmas/ChristmasBoss.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "NPC/GoblinWarchief.csx", "NPC/ChristmasBoss.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(66, "Frostfang Pass", 40, 40);
        foreach (var (id, name) in new[] { (WarriorId, "Goblin Warrior"), (FirethrowerId, "Goblin Firethrower"), (HexerId, "Goblin Hexer") })
            fixture.AddNpcTemplate(id, name, t => t.AggroRange = 0);
        fixture.AddBaseSpellEffect(RootId, "Warchief Quake Root", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Root;
            e.TargetType = SpellEffect.TargetTypes.Target;
            e.Effected = SpellEffect.SpellEffected.Player;
            e.Duration = 8;
            e.HPFormula = "0";
            e.MPFormula = "0";
            e.SPFormula = "0";
        });
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/GoblinWarchief.csx");
        warchiefTemplate = fixture.AddNpcTemplate(WarchiefId, "Goblin Warchief", t =>
        {
            t.Script = script;
            t.ScriptParams = $"{{\"guards\": [{WarriorId}, {WarriorId}, {FirethrowerId}, {HexerId}], \"reinforcements\": [{WarriorId}, {WarriorId}, {FirethrowerId}], \"enrageAttackSpeed\": 1.0, \"capPerHit\": 200000, \"hitsPerPlayer\": 60, \"range\": 12, \"hitPercent\": 0.08, \"enragedHitPercent\": 0.12, \"resetSeconds\": 30, \"quakeSeconds\": 20, \"quakeSize\": 3, \"quakeDuration\": 3, \"quakePercent\": 0.1, \"quakeRootEffect\": {RootId}, \"bloodlustAt\": 0.15, \"bloodlustHitPercent\": 0.3, \"bloodlustHealPercent\": 0.04, \"bloodlustAnimation\": [815024, 0]}}";
            t.AggroRange = 0;
            t.AttackSpeed = 1.5;
            t.AttackRange = 1;
            t.BaseStats = new AttributeSet { HP = 1000 };
        });
    }

    public void Dispose() => fixture.Dispose();

    private int Goblins() => map.NPCs.Count(n => n.State == NPC.States.Alive && n.NPCTemplateID != WarchiefId);

    private NPC SpawnWarchief() => fixture.SpawnNpc(map, 20, 20, warchiefTemplate);

    private void HitTo(NPC boss, double fraction, Player attacker)
    {
        boss.CurrentHP = (long)(boss.MaxHP * fraction);
        boss.Script!.Object.OnAttackedEvent(boss, attacker, 1, fixture.World);
    }

    [Fact]
    public void Spawns_with_four_guards()
    {
        SpawnWarchief();

        Assert.Equal(4, Goblins());
    }

    [Fact]
    public void Calls_reinforcements_at_half_health_once()
    {
        var boss = SpawnWarchief();
        var player = fixture.CommandPlayerOn(map, 22, 22, "Fighter");
        map.AddPlayer(player, fixture.World);

        HitTo(boss, 0.6, player);
        Assert.Equal(4, Goblins());

        HitTo(boss, 0.5, player);
        Assert.Equal(7, Goblins());

        HitTo(boss, 0.4, player);
        Assert.Equal(7, Goblins());
    }

    [Fact]
    public void Enrages_at_a_quarter_health()
    {
        var boss = SpawnWarchief();
        var player = fixture.CommandPlayerOn(map, 22, 22, "Fighter");
        map.AddPlayer(player, fixture.World);

        HitTo(boss, 0.2, player);

        Assert.Equal(1.0, boss.AttackSpeed);
        Assert.Equal(7, Goblins());
    }

    [Fact]
    public void Respawning_clears_leftover_guards()
    {
        var boss = SpawnWarchief();
        boss.Script!.Object.OnSpawnEvent(boss, fixture.World);

        Assert.Equal(4, Goblins());
        Assert.Equal(1.5, boss.AttackSpeed);
    }

    private TestWorldFixture.CapturingPlayer Fighter(int x, int y, string name)
    {
        var player = fixture.CommandPlayerOn(map, x, y, name);
        player.MaxStats.HP = 100000;
        player.CurrentHP = 100000;
        map.AddPlayer(player, fixture.World);
        map.SetCharacter(player, x, y);
        return player;
    }

    private void Tick(NPC boss) => boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

    private static bool Rooted(Player player) => player.Buffs.Any(b => b.SpellEffect.ID == RootId);

    private void Quake(NPC boss)
    {
        boss.Properties["warchiefNextQuake"] = fixture.World.TimeNow - 1;
        Tick(boss);
    }

    private void RunFor(double seconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < seconds)
        {
            fixture.World.EventHandler.Update(fixture.World);
            Thread.Sleep(5);
        }
    }

    [Fact]
    public void Leaps_beside_a_player_and_roots_everyone_in_the_quake()
    {
        var boss = SpawnWarchief();
        var target = Fighter(30, 30, "Target");
        var beside = Fighter(31, 30, "Beside");
        var far = Fighter(30, 20, "Far");
        far.MapX = 2;
        map.SetCharacter(null, 30, 20);
        map.SetCharacter(far, 2, 20);

        Quake(boss);

        Assert.True(Math.Max(Math.Abs(boss.MapX - target.MapX), Math.Abs(boss.MapY - target.MapY)) <= 3);
        var zone = Assert.Single(map.GroundZones.All);
        Assert.Equal(("earthquake", 49), (zone.Effect.ZoneStyle, zone.Tiles.Count));
        Assert.True(Rooted(target));
        Assert.True(Rooted(beside));
        Assert.False(Rooted(far));
    }

    [Fact]
    public void Quake_hurts_a_tenth_each_second_and_frees_players_when_it_ends()
    {
        var boss = SpawnWarchief();
        var target = Fighter(30, 30, "Target");
        Quake(boss);

        RunFor(2.5);
        Assert.Equal(100000 - 2 * 10000, target.CurrentHP);
        Assert.True(Rooted(target));

        RunFor(1.5);
        Assert.False(Rooted(target));
        Assert.Empty(map.GroundZones.All);
    }

    [Fact]
    public void Bloodlust_hits_for_thirty_percent_and_heals_him_four_percent_on_each_hit()
    {
        var boss = SpawnWarchief();
        var player = Fighter(boss.MapX, boss.MapY - 1, "Tank");
        HitTo(boss, 0.1, player);
        long before = boss.CurrentHP;
        boss.AggroTarget = player;

        boss.AttackEvent = null;
        boss.OnAttackEvent(fixture.World);

        Assert.Equal(100000 - 30000, player.CurrentHP);
        Assert.Equal(before + (long)Math.Ceiling(boss.MaxHP * 0.04), boss.CurrentHP);
        Assert.Equal(1.0, boss.AttackSpeed);
    }

    [Fact]
    public void No_quakes_while_in_bloodlust()
    {
        var boss = SpawnWarchief();
        var player = Fighter(30, 30, "Target");
        HitTo(boss, 0.1, player);
        var start = (boss.MapX, boss.MapY);

        Quake(boss);

        Assert.Empty(map.GroundZones.All);
        Assert.Equal(start, (boss.MapX, boss.MapY));
    }

    [Fact]
    public void Bloodlust_plays_the_berserker_animation_on_him_while_it_lasts()
    {
        var boss = SpawnWarchief();
        var player = Fighter(boss.MapX + 2, boss.MapY, "Watcher");
        string berserk = P.SpellPlayer(boss.LoginID, 815024, 0);

        HitTo(boss, 0.1, player);
        Assert.Contains(player.Sent, m => m.Contains(berserk));

        player.Sent.Clear();
        Tick(boss);
        Assert.Contains(player.Sent, m => m.Contains(berserk));
    }

    [Fact]
    public void Health_is_sixty_capped_hits_per_player_and_grows_keeping_the_percentage()
    {
        Fighter(22, 22, "One");
        var boss = SpawnWarchief();
        Assert.Equal(60 * 200000L, boss.MaxHP);

        boss.CurrentHP = boss.MaxHP / 2;
        Fighter(23, 22, "Two");
        Tick(boss);

        Assert.Equal(2 * 60 * 200000L, boss.MaxHP);
        Assert.Equal(boss.MaxHP / 2, boss.CurrentHP);
    }

    [Fact]
    public void Each_hit_counts_for_at_most_the_cap()
    {
        var boss = SpawnWarchief();

        Assert.Equal(200000, boss.Script!.Object.InterceptDamageTaken(boss, boss, 15_000_000, fixture.World));
    }

    [Fact]
    public void Hits_a_share_of_max_hp_and_harder_when_enraged()
    {
        var boss = SpawnWarchief();
        var player = Fighter(boss.MapX, boss.MapY - 1, "Tank");
        boss.AggroTarget = player;

        boss.OnAttackEvent(fixture.World);
        Assert.Equal(100000 - 8000, player.CurrentHP);

        HitTo(boss, 0.2, player);
        player.CurrentHP = 100000;
        boss.AttackEvent = null;
        boss.OnAttackEvent(fixture.World);
        Assert.Equal(100000 - 12000, player.CurrentHP);
    }

    [Fact]
    public void Left_alone_it_heals_shrinks_and_resets_its_phases()
    {
        var fighter = Fighter(22, 22, "One");
        Fighter(23, 22, "Two");
        var boss = SpawnWarchief();
        HitTo(boss, 0.2, fighter);
        Assert.Equal(7, Goblins());

        foreach (var p in map.Players.ToList()) map.RemovePlayer(p, fixture.World);
        boss.Properties["bossLastSeen"] = fixture.World.TimeNow - 31L * fixture.World.TimerFrequency;
        Tick(boss);

        Assert.Equal(60 * 200000L, boss.MaxHP);
        Assert.Equal(boss.MaxHP, boss.CurrentHP);
        Assert.Equal(1.5, boss.AttackSpeed);
        Assert.Equal(4, Goblins());
    }

    [Fact]
    public void Generic_boss_scales_and_caps_the_same_way()
    {
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/ChristmasBoss.csx");
        var bear = fixture.SpawnNpc(map, 10, 10, fixture.AddNpcTemplate(98020, "The Great White", t =>
        {
            t.Script = script;
            t.ScriptParams = "{\"capPerHit\": 200000, \"hitsPerPlayer\": 40, \"hitPercent\": 0.06}";
            t.AggroRange = 0;
        }));

        Assert.Equal(40 * 200000L, bear.MaxHP);
        Assert.Equal(200000, bear.Script!.Object.InterceptDamageTaken(bear, bear, 20_000_000, fixture.World));
    }
}

