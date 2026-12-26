using Goose.Scripting;
using Goose.Testing;

namespace Goose.Tests.Christmas;

public class KrampusTests : IDisposable
{
    private const int KrampusId = 98100, SpawnerId = 98101, MinionId = 98102, FrozenId = 98103;
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly NPCTemplate krampusTemplate;
    private readonly NPCTemplate minionTemplate;

    public KrampusTests()
    {
        var scripts = Path.Combine(fixture.DataDirectory, "Scripts");
        Directory.CreateDirectory(Path.Combine(scripts, "Global", "Christmas"));
        Directory.CreateDirectory(Path.Combine(scripts, "NPC"));
        foreach (var file in new[] { "Global/Christmas/RaidTiles.csx", "Global/Christmas/GoblinMagic.csx", "Global/Christmas/ChristmasBoss.csx", "Global/Christmas/ChristmasConfig.csx", "Global/Christmas/TreeGoal.csx", "Global/Christmas/BossDrops.csx", "Global/Christmas/KrampusFrost.csx", "Global/ChristmasThaw.csx", "NPC/Krampus.csx", "NPC/GoblinSpawner.csx", "NPC/FrenziedGoblin.csx" })
            File.Copy(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", file), Path.Combine(scripts, file), overwrite: true);
        map = fixture.AddBaseMap(68, "Throne Room", 40, 40);
        var minionScript = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/FrenziedGoblin.csx");
        minionTemplate = fixture.AddNpcTemplate(MinionId, "Frenzied Goblin", t =>
        {
            t.Script = minionScript;
            t.ScriptParams = "{\"hitPercent\": 0.04, \"chargeTiles\": 5, \"chargeSpeed\": 0.15, \"capPerHit\": 200000, \"hits\": 2}";
            t.AggroRange = 15;
            t.MoveSpeed = 0.5;
            t.AttackRange = 1;
        });
        var spawnerScript = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/GoblinSpawner.csx");
        fixture.AddNpcTemplate(SpawnerId, "Goblin Spawner", t =>
        {
            t.Script = spawnerScript;
            t.ScriptParams = $"{{\"minion\": {MinionId}, \"burst\": 3, \"intervalSeconds\": 4, \"maxAlive\": 5, \"exitDirection\": [0, 1], \"capPerHit\": 200000, \"hitsPerPlayer\": 15, \"range\": 15}}";
            t.AggroRange = 0;
            t.MoveSpeed = 0;
        });
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/Krampus.csx");
        krampusTemplate = fixture.AddNpcTemplate(KrampusId, "Krampus", t =>
        {
            t.Script = script;
            t.ScriptParams = $"{{\"capPerHit\": 200000, \"hitsPerPlayer\": 80, \"range\": 15, \"hitPercent\": 0.1, \"spawnerTemplate\": {SpawnerId}, \"spawnerTiles\": [[10, 10], [10, 10]], \"spawnerAt\": 0.5, \"enrageAt\": 0.33, \"enrageAttackSpeed\": 1.0, \"lashTargets\": 2, \"lashRange\": 6, \"lashPercent\": 0.08, \"pillars\": [[25, 25]], \"coverReduction\": 0.5, \"throneTile\": [20, 15], \"shieldSeconds\": 8, \"reflectPercent\": 0.1, \"shieldAnimation\": [900002, 30023]}}";
            t.AggroRange = 0;
            t.AttackSpeed = 1.5;
            t.AttackRange = 1;
        });
    }

    public void Dispose() => fixture.Dispose();

    private void EnableFreeze(double phaseSeconds = 120)
    {
        fixture.AddBaseSpellEffect(FrozenId, "Krampus Frozen", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Stun;
            e.TargetType = SpellEffect.TargetTypes.Target;
            e.Effected = SpellEffect.SpellEffected.Player;
            e.Duration = 60;
            e.HPFormula = "0";
            e.MPFormula = "0";
            e.SPFormula = "0";
        });
        krampusTemplate.ScriptParams = krampusTemplate.ScriptParams.TrimEnd('}') +
            $", \"frozenEffect\": {FrozenId}, \"freezePhaseSeconds\": {phaseSeconds}, \"freezeCastSeconds\": 15, \"freezeWindupSeconds\": 5, \"freezePercent\": 0.1}}";
        fixture.World.LoadGlobalScripts();
    }

    private NPC FreezingKrampus(Player player)
    {
        var boss = ShieldedKrampus(player);
        boss.Properties["krampusShieldUntil"] = fixture.World.TimeNow - 1;
        Tick(boss);
        return boss;
    }

    private static dynamic FreezeState(NPC boss) => boss.ScriptStore!;

    private List<(int X, int Y)> SquareTiles(NPC boss)
    {
        var tiles = new List<(int X, int Y)>();
        foreach (var square in (System.Collections.IEnumerable)FreezeState(boss).Squares)
        {
            var (x, y) = ((int, int))square;
            tiles.AddRange([(x, y), (x + 1, y), (x, y + 1), (x + 1, y + 1)]);
        }
        return tiles;
    }

    private void StepFreeze(NPC boss) =>
        boss.Script!.Object.GetType().GetMethod("StepFreeze")!.Invoke(null, new object[] { boss, fixture.World });

    private void ResolveNow(NPC boss)
    {
        FreezeState(boss).ResolveAt = fixture.World.TimeNow - 1;
        StepFreeze(boss);
    }

    private void CastNow(NPC boss)
    {
        FreezeState(boss).NextCastAt = fixture.World.TimeNow - 1;
        StepFreeze(boss);
    }

    private static bool Frozen(Player player) => player.Buffs.Any(b => b.SpellEffect.ID == FrozenId);

    private void MoveTo(Player player, int x, int y)
    {
        map.SetCharacter(null, player.MapX, player.MapY);
        player.MapX = x;
        player.MapY = y;
        map.SetCharacter(player, x, y);
    }

    private NPC SpawnKrampus() => fixture.SpawnNpc(map, 20, 20, krampusTemplate);

    private NPC? Spawner() => map.NPCs.FirstOrDefault(n => n.State == NPC.States.Alive && n.NPCTemplateID == SpawnerId);

    private int Minions() => map.NPCs.Count(n => n.State == NPC.States.Alive && n.NPCTemplateID == MinionId);

    private Player Fighter(int x, int y, string name)
    {
        var player = fixture.CommandPlayerOn(map, x, y, name);
        player.LoginID = 900000 + map.Players.Count();
        player.MaxStats.HP = 100000;
        player.CurrentHP = 100000;
        map.AddPlayer(player, fixture.World);
        map.SetCharacter(player, x, y);
        return player;
    }

    private void HitTo(NPC boss, double fraction, Player attacker)
    {
        boss.CurrentHP = (long)(boss.MaxHP * fraction);
        boss.Script!.Object.OnAttackedEvent(boss, attacker, 1, fixture.World);
    }

    private void SpawnerTick(NPC spawner) =>
        spawner.Script!.Object.GetType().GetMethod("SpawnerTick")!.Invoke(spawner.Script.Object, new object[] { spawner, fixture.World });

    [Fact]
    public void At_half_health_heals_to_full_and_summons_the_spawner_once()
    {
        var player = Fighter(21, 21, "One");
        var boss = SpawnKrampus();

        HitTo(boss, 0.6, player);
        Assert.Null(Spawner());

        HitTo(boss, 0.5, player);
        Assert.Equal(boss.MaxHP, boss.CurrentHP);
        var spawner = Spawner();
        Assert.NotNull(spawner);
        Assert.Equal(boss.LoginID, spawner!.Properties.GetProperty("krampusSpawner", 0));

        spawner.Despawn(fixture.World);
        HitTo(boss, 0.4, player);
        Assert.Null(Spawner());
        Assert.True(boss.CurrentHP < boss.MaxHP);
    }

    [Fact]
    public void Takes_no_damage_while_the_spawner_lives()
    {
        var player = Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, player);

        Assert.Equal(0, boss.Script!.Object.InterceptDamageTaken(boss, player, 15_000_000, fixture.World));

        Spawner()!.Despawn(fixture.World);
        Assert.Equal(200000, boss.Script.Object.InterceptDamageTaken(boss, player, 15_000_000, fixture.World));
    }

    private void Tick(NPC boss) =>
        boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

    private NPC ShieldedKrampus(Player player)
    {
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, player);
        Spawner()!.Despawn(fixture.World);
        HitTo(boss, 0.3, player);
        return boss;
    }

    [Fact]
    public void Below_a_third_he_sits_on_his_throne_behind_a_shield_after_the_spawner_phase()
    {
        var player = Fighter(21, 21, "One");
        var boss = SpawnKrampus();

        HitTo(boss, 0.3, player);
        Assert.Equal((20, 20), (boss.MapX, boss.MapY));

        Spawner()!.Despawn(fixture.World);
        HitTo(boss, 0.3, player);

        Assert.Equal((20, 15), (boss.MapX, boss.MapY));
        Assert.Equal(Direction.Down, boss.Facing);
        Assert.Equal(1.5, boss.AttackSpeed);
    }

    [Fact]
    public void Shield_takes_no_damage_and_reflects_a_tenth_of_the_attackers_health()
    {
        var player = Fighter(21, 21, "One");
        var boss = ShieldedKrampus(player);

        Assert.Equal(0, boss.Script!.Object.InterceptDamageTaken(boss, player, 15_000_000, fixture.World));
        Assert.Equal(100000 - 10000, player.CurrentHP);
    }

    [Fact]
    public void Shield_ends_in_a_rage()
    {
        var player = Fighter(21, 21, "One");
        var boss = ShieldedKrampus(player);
        boss.Properties["krampusShieldUntil"] = fixture.World.TimeNow - 1;

        Tick(boss);

        Assert.Equal(1.0, boss.AttackSpeed);
        Assert.Equal(200000, boss.Script!.Object.InterceptDamageTaken(boss, player, 15_000_000, fixture.World));
        Assert.Equal(100000, player.CurrentHP);
    }

    [Fact]
    public void Spawner_sends_goblins_out_one_at_a_time_as_the_exit_clears()
    {
        Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, map.Players.First());
        var spawner = Spawner()!;

        SpawnerTick(spawner);
        Assert.Equal(1, Minions());
        var first = map.NPCs.First(n => n.State == NPC.States.Alive && n.NPCTemplateID == MinionId);
        Assert.Equal(boss.LoginID, first.Properties.GetProperty("krampusMinion", 0));

        SpawnerTick(spawner);
        Assert.Equal(1, Minions());

        first.MoveTo(fixture.World, 30, 30);
        SpawnerTick(spawner);
        Assert.Equal(2, Minions());
    }

    [Fact]
    public void A_player_standing_on_the_exit_does_not_stop_the_spawner()
    {
        Fighter(30, 30, "Far");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, map.Players.First());
        var spawner = Spawner()!;
        var blocker = Fighter(spawner.MapX, spawner.MapY + 1, "Blocker");

        SpawnerTick(spawner);

        var goblin = map.NPCs.Single(n => n.State == NPC.States.Alive && n.NPCTemplateID == MinionId);
        Assert.Same(blocker, map.GetCharacterAt(spawner.MapX, spawner.MapY + 1));
        Assert.Same(goblin, map.GetCharacterAt(goblin.MapX, goblin.MapY));
        Assert.True(Math.Max(Math.Abs(goblin.MapX - blocker.MapX), Math.Abs(goblin.MapY - blocker.MapY)) <= 1);
    }

    [Fact]
    public void After_the_burst_spawns_on_an_interval_up_to_the_cap()
    {
        Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, map.Players.First());
        var spawner = Spawner()!;
        int moved = 0;
        void ClearExit()
        {
            foreach (var m in map.NPCs.Where(n => n.State == NPC.States.Alive && n.NPCTemplateID == MinionId && n.MapX < 25).ToList())
                m.MoveTo(fixture.World, 30 + moved++ % 8, 30 + moved / 8);
        }

        for (int i = 0; i < 3; i++) { SpawnerTick(spawner); ClearExit(); }
        Assert.Equal(3, Minions());

        SpawnerTick(spawner);
        Assert.Equal(3, Minions());

        for (int i = 0; i < 5; i++)
        {
            spawner.Properties["spawnerNextAt"] = 0L;
            SpawnerTick(spawner);
            ClearExit();
        }
        Assert.Equal(5, Minions());
    }

    [Fact]
    public void Lash_hits_some_players_and_pillars_halve_it()
    {
        var boss = SpawnKrampus();
        var open = Fighter(22, 22, "Open");
        var covered = Fighter(24, 24, "Covered");
        Fighter(35, 35, "Far");

        var script = boss.Script!.Object;
        var paramsType = script.GetType().Assembly.GetTypes().First(t => t.Name == "KrampusParams");
        var p = System.Text.Json.JsonSerializer.Deserialize(krampusTemplate.ScriptParams!, paramsType, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        script.GetType().GetMethod("Lash")!.Invoke(null, new[] { boss, p, fixture.World });

        Assert.Equal(100000 - 8000, open.CurrentHP);
        Assert.Equal(100000 - 4000, covered.CurrentHP);
        Assert.Equal(100000, map.Players.First(pl => pl.Name == "Far").CurrentHP);
    }

    private void BossTick(NPC boss) =>
        boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

    private void Blizzard(double chance, double seconds = 20) =>
        krampusTemplate.ScriptParams = krampusTemplate.ScriptParams.TrimEnd('}') + $", \"blizzardChance\": {chance}, \"blizzardSeconds\": {seconds}, \"blizzardPercent\": 0.07}}";

    [Fact]
    public void Casts_a_blizzard_only_above_half_health()
    {
        Blizzard(chance: 1);
        Fighter(21, 21, "One");
        var boss = SpawnKrampus();

        boss.CurrentHP = boss.MaxHP / 2;
        BossTick(boss);
        Assert.NotEqual(WeatherType.Blizzard, map.Ambience.CurrentWeather);

        boss.CurrentHP = boss.MaxHP / 2 + 1;
        BossTick(boss);
        Assert.Equal(WeatherType.Blizzard, map.Ambience.CurrentWeather);
    }

    [Fact]
    public void Blizzard_hurts_everyone_each_second_then_clears()
    {
        Blizzard(chance: 1, seconds: 2.5);
        var near = Fighter(21, 21, "Near");
        var far = Fighter(39, 39, "Far");
        var boss = SpawnKrampus();
        map.Ambience.SetWeather(WeatherType.Snow);
        BossTick(boss);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 3.6)
        {
            fixture.World.EventHandler.Update(fixture.World);
            Thread.Sleep(5);
        }

        Assert.Equal((100000 - 3 * 7000, 100000 - 3 * 7000), (near.CurrentHP, far.CurrentHP));
        Assert.Equal(WeatherType.Snow, map.Ambience.CurrentWeather);
    }

    [Fact]
    public void Dying_ends_the_blizzard()
    {
        Blizzard(chance: 1);
        Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        BossTick(boss);
        Assert.Equal(WeatherType.Blizzard, map.Ambience.CurrentWeather);

        boss.Script!.Object.OnKilledEvent(boss, map.Players.First(), fixture.World);

        Assert.Equal(WeatherType.Clear, map.Ambience.CurrentWeather);
    }

    [Fact]
    public void After_the_shield_marks_squares_three_to_five_tiles_from_every_player()
    {
        EnableFreeze();
        var players = new[] { Fighter(21, 21, "One"), Fighter(10, 30, "Two"), Fighter(30, 10, "Three") };
        var boss = FreezingKrampus(players[0]);

        var tiles = SquareTiles(boss);
        Assert.True(tiles.Count >= 4);
        Assert.Equal(tiles.Count / 4, map.GroundZones.All.Count);
        Assert.All(map.GroundZones.All, z => Assert.Equal(("heal", 4), (z.Effect.ZoneStyle, z.Tiles.Count)));
        Assert.Equal(tiles.ToHashSet(), map.GroundZones.All.SelectMany(z => z.Tiles).ToHashSet());
        foreach (var player in players)
        {
            int nearest = tiles.Min(t => Math.Max(Math.Abs(t.X - player.MapX), Math.Abs(t.Y - player.MapY)));
            Assert.InRange(nearest, 3, 5);
        }
    }

    [Fact]
    public void Players_off_the_squares_freeze_and_take_a_tenth_of_their_health_each_second()
    {
        EnableFreeze();
        var safe = Fighter(21, 21, "Safe");
        var caught = Fighter(25, 25, "Caught");
        var boss = FreezingKrampus(safe);
        var tile = SquareTiles(boss).First(t => map.GetCharacterAt(t.X, t.Y) is null);
        MoveTo(safe, tile.X, tile.Y);

        ResolveNow(boss);
        Assert.False(Frozen(safe));
        Assert.True(Frozen(caught));

        caught.CurrentHP = 100000;
        StepFreeze(boss);
        Assert.Equal(100000 - 10000, caught.CurrentHP);
    }

    [Fact]
    public void Another_players_swing_breaks_the_ice()
    {
        EnableFreeze();
        var friend = Fighter(24, 25, "Friend");
        var caught = Fighter(25, 25, "Caught");
        var boss = FreezingKrampus(friend);
        ResolveNow(boss);
        Assert.True(Frozen(caught));

        friend.Attack(caught, fixture.World);

        Assert.False(Frozen(caught));
        caught.CurrentHP = 100000;
        StepFreeze(boss);
        Assert.Equal(100000, caught.CurrentHP);
    }

    [Fact]
    public void Still_frozen_at_the_next_cast_shatters()
    {
        EnableFreeze();
        var caught = Fighter(25, 25, "Caught");
        var boss = FreezingKrampus(caught);
        ResolveNow(boss);
        Assert.True(Frozen(caught));

        CastNow(boss);
        caught.CurrentHP = 100000;
        ResolveNow(boss);

        Assert.True(caught.IsDead);
        Assert.False(Frozen(caught));
    }

    [Fact]
    public void Freeze_phase_ends_in_a_rage_and_thaws_everyone()
    {
        EnableFreeze(phaseSeconds: 0.001);
        var caught = Fighter(25, 25, "Caught");
        var boss = FreezingKrampus(caught);
        ResolveNow(boss);

        Assert.False(Frozen(caught));
        Assert.Equal(1.0, boss.AttackSpeed);
    }

    [Fact]
    public void Reset_removes_the_spawner_and_its_goblins()
    {
        Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, map.Players.First());
        SpawnerTick(Spawner()!);
        Assert.Equal(1, Minions());

        foreach (var pl in map.Players.ToList()) map.RemovePlayer(pl, fixture.World);
        boss.Properties["bossLastSeen"] = fixture.World.TimeNow - 31L * fixture.World.TimerFrequency;
        boss.CurrentHP = boss.MaxHP - 1;
        boss.Script!.Object.GetType().GetMethod("BossTick")!.Invoke(boss.Script.Object, new object[] { boss, fixture.World });

        Assert.Null(Spawner());
        Assert.Equal(0, Minions());
        Assert.Equal(boss.MaxHP, boss.CurrentHP);
    }

    private NPC Minion(int x, int y, int dx, int dy) =>
        fixture.World.NPCHandler.SpawnNPC(fixture.World, map.ID, x, y, minionTemplate, shouldRespawn: false,
            new PropertiesDictionary { ["chargeDx"] = dx, ["chargeDy"] = dy })!;

    private void Step(NPC npc)
    {
        npc.MoveEvent = null;
        npc.Script!.Object.OnMoveEvent(npc, fixture.World);
    }

    [Fact]
    public void Frenzied_goblin_charges_five_tiles_ignoring_players_then_chases()
    {
        var player = Fighter(11, 21, "Close");
        var goblin = Minion(10, 20, 1, 0);
        Assert.Equal(0.15, goblin.MoveSpeed);

        for (int i = 0; i < 4; i++) Step(goblin);
        Assert.Equal((14, 20), (goblin.MapX, goblin.MapY));

        Step(goblin);
        Assert.Equal((15, 20), (goblin.MapX, goblin.MapY));
        Assert.Equal(0.5, goblin.MoveSpeed);
        Assert.Equal(player, goblin.AggroTarget);
    }

    [Fact]
    public void Frenzied_goblin_hits_for_four_percent()
    {
        var goblin = Minion(10, 20, 0, 0);
        var player = Fighter(goblin.MapX + 1, goblin.MapY, "Target");
        goblin.AggroTarget = player;

        goblin.Script!.Object.OnAttackEvent(goblin, fixture.World);

        Assert.Equal(100000 - 4000, player.CurrentHP);
    }

    [Fact]
    public void Spawner_points_each_goblin_out_of_its_exit()
    {
        Fighter(30, 30, "Far");
        var boss = SpawnKrampus();
        HitTo(boss, 0.5, map.Players.First());
        var spawner = Spawner()!;

        SpawnerTick(spawner);

        var goblin = map.NPCs.First(n => n.State == NPC.States.Alive && n.NPCTemplateID == MinionId);
        Assert.Equal((spawner.MapX, spawner.MapY + 1), (goblin.MapX, goblin.MapY));
        Assert.Equal(0, goblin.Properties.GetProperty("chargeDx", 0));
        Assert.Equal(1, goblin.Properties.GetProperty("chargeDy", 0));
    }

    [Fact]
    public void Spawner_appears_at_one_of_the_listed_tiles()
    {
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/Krampus.csx");
        var template = fixture.AddNpcTemplate(98103, "Krampus Two", t =>
        {
            t.Script = script;
            t.ScriptParams = $"{{\"capPerHit\": 200000, \"hitsPerPlayer\": 80, \"spawnerTemplate\": {SpawnerId}, \"spawnerTiles\": [[5, 30], [30, 5]]}}";
            t.AggroRange = 0;
        });
        var player = Fighter(21, 21, "One");
        var seen = new HashSet<(int, int)>();
        for (int i = 0; i < 20 && seen.Count < 2; i++)
        {
            var boss = fixture.SpawnNpc(map, 20, 20, template);
            HitTo(boss, 0.5, player);
            var spawner = Spawner()!;
            seen.Add((spawner.MapX, spawner.MapY));
            spawner.Despawn(fixture.World);
            boss.Despawn(fixture.World);
        }

        Assert.Equal(new HashSet<(int, int)> { (5, 30), (30, 5) }, seen);
    }

    [Fact]
    public void Frenzied_goblin_takes_two_capped_hits()
    {
        var goblin = Minion(10, 20, 0, 0);

        Assert.Equal(400000, goblin.MaxHP);
        Assert.Equal(200000, goblin.Script!.Object.InterceptDamageTaken(goblin, goblin, 15_000_000, fixture.World));
    }

    [Fact]
    public void Frenzied_goblin_goes_for_priests_first_and_ignores_taunts()
    {
        var warrior = Fighter(16, 20, "Warrior");
        warrior.ClassID = 3;
        var priest = Fighter(20, 28, "Priest");
        priest.ClassID = 5;
        var goblin = Minion(10, 20, 1, 0);

        for (int i = 0; i < 5; i++) Step(goblin);
        Assert.Equal(priest, goblin.AggroTarget);

        goblin.AddAggro(warrior, 10_000_000, wastaunt: true, fixture.World);
        goblin.AggroTarget = warrior;
        Step(goblin);
        Assert.Equal(priest, goblin.AggroTarget);
    }

    [Fact]
    public void Krampus_waits_to_be_pulled_then_keeps_his_own_target_through_taunts()
    {
        var boss = SpawnKrampus();
        var a = Fighter(21, 21, "A");
        var b = Fighter(19, 21, "B");

        boss.MoveEvent = null;
        boss.Script!.Object.OnMoveEvent(boss, fixture.World);
        Assert.Null(boss.AggroTarget);

        boss.AggroTarget = a;
        boss.AttackEvent = null;
        boss.Script.Object.OnAttackEvent(boss, fixture.World);
        Assert.Contains(boss.AggroTarget, new[] { a, b });

        boss.Properties["bossLockedTarget"] = b.LoginID;
        boss.Properties["bossSwitchAt"] = fixture.World.TimeNow + 60L * fixture.World.TimerFrequency;
        boss.AddAggro(a, 10_000_000, wastaunt: true, fixture.World);
        boss.AggroTarget = a;
        boss.AttackEvent = null;
        boss.Script.Object.OnAttackEvent(boss, fixture.World);

        Assert.Equal(b, boss.AggroTarget);
    }

    [Fact]
    public void Shows_the_shield_while_the_spawner_lives()
    {
        var player = (TestWorldFixture.CapturingPlayer)Fighter(21, 21, "One");
        var boss = SpawnKrampus();
        player.Sent.Clear();

        HitTo(boss, 0.5, player);

        Assert.Contains(player.Sent, s => s.Contains(P.SpellPlayer(boss.LoginID, 900002, 30023)));
    }
}

