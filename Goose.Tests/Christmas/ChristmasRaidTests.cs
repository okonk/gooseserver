using System.Text.Json.Nodes;

namespace Goose.Tests.Christmas;

[Collection("NLog")]
public class ChristmasRaidTests
{
    private static NPC Snatcher(ChristmasRaidKit kit) => Assert.Single(kit.Npcs(ChristmasRaidKit.SnatcherId));

    private static (ChristmasRaidKit Kit, Player Player) NightWithWave(Action<JsonObject>? configure = null)
    {
        var kit = new ChristmasRaidKit(configure);
        Player player = kit.PlayerAt(10, 10);
        kit.Tick();
        kit.SetHour(20);
        kit.Tick();
        return (kit, player);
    }


    private static int HouseUnderAttack(ChristmasRaidKit kit)
    {
        var wave = kit.Get<object>("Current");
        var houses = (System.Collections.IEnumerable)wave.GetType().GetProperty("Houses")!.GetValue(wave)!;
        var house = houses.Cast<object>().Single();
        return (int)house.GetType().GetProperty("Index")!.GetValue(house)!;
    }

    private static void WalkSnatcherToTree(ChristmasRaidKit kit, int house)
    {
        var tree = kit.Tree(house);
        kit.Teleport(Snatcher(kit), tree.MapX, tree.MapY + 2);
        kit.MoveAll();
    }

    [Fact]
    public void Shipped_config_is_valid_once_enabled()
    {
        using var kit = new ChristmasRaidKit();
        var shipped = File.ReadAllText(Path.Combine(ChristmasRaidKit.ShippedDataDirectory, "Scripts", "Global", "Christmas", "christmas.json"));
        File.WriteAllText(kit.ConfigPath, shipped.Replace("\"enabled\": false", "\"enabled\": true"));
        File.SetLastWriteTimeUtc(kit.ConfigPath, DateTime.UtcNow.AddMinutes(1));

        var raid = kit.Call("Config", kit.World)!;

        Assert.True((bool)raid.GetType().GetProperty("Enabled")!.GetValue(raid)!);
        Assert.Equal(65, (int)raid.GetType().GetProperty("Map")!.GetValue(raid)!);
    }

    [Fact]
    public void Disabled_config_spawns_nothing_and_status_says_so()
    {
        using var kit = new ChristmasRaidKit(raid => raid["enabled"] = false);
        var gm = kit.PlayerAt(5, 5, "Gm");
        gm.Access = Player.AccessStatus.GameMaster;

        kit.Tick();

        Assert.Empty(kit.Npcs(ChristmasRaidKit.TreeId));
        Assert.True(kit.Fixture.RunCommand(gm, "/raid status"));
        Assert.Contains(((Testing.TestWorldFixture.CapturingPlayer)gm).Sent, s => s.Contains("disabled"));
    }

    [Fact]
    public void Every_house_gets_a_full_tree()
    {
        using var kit = new ChristmasRaidKit();

        kit.Tick();

        var trees = kit.Npcs(ChristmasRaidKit.TreeId);
        Assert.Equal(2, trees.Count);
        Assert.Contains(trees, t => t.MapX == 20 && t.MapY == 17);
        Assert.All(trees, t => Assert.Equal(3000, t.MaxHP));
        Assert.All(trees, t => Assert.Equal(501, t.CurrentBodyID));
    }

    [Fact]
    public void Nightfall_starts_a_wave_with_capped_goblins()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;

        Assert.True(kit.Get<bool>("Active"));
        Assert.Equal(1, kit.Get<int>("WaveCount"));
        Assert.Equal(300, Snatcher(kit).MaxHP);
        Assert.Equal(500, Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId)).MaxHP);
    }

    [Fact]
    public void No_wave_starts_without_players_in_town()
    {
        using var kit = new ChristmasRaidKit();
        kit.SetHour(21);

        kit.Tick();

        Assert.True(kit.Get<bool>("Active"));
        Assert.Equal(0, kit.Get<int>("WaveCount"));
    }

    [Fact]
    public void No_new_wave_after_the_last_wave_hour()
    {
        using var kit = new ChristmasRaidKit();
        kit.PlayerAt(10, 10);
        kit.SetHour(5);

        kit.Tick();

        Assert.True(kit.Get<bool>("Active"));
        Assert.Equal(0, kit.Get<int>("WaveCount"));
    }

    [Fact]
    public void Snatcher_in_range_keeps_walking_until_it_is_next_to_the_tree()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var tree = kit.Tree(house);
        var snatcher = Snatcher(kit);
        kit.Teleport(snatcher, tree.MapX, tree.MapY + 2);

        kit.MoveAll(2);

        Assert.Equal(1, Tiles.Chebyshev((tree.MapX, tree.MapY), (snatcher.MapX, snatcher.MapY)));
    }

    [Fact]
    public void Escort_marches_in_formation_around_the_snatcher()
    {
        var (kit, _) = NightWithWave(raid => raid["groups"] = new JsonArray(new JsonObject
        {
            ["fromWave"] = 1, ["raiders"] = new JsonArray(2, 2), ["torchbearers"] = new JsonArray(1, 1), ["shamans"] = new JsonArray(0, 0),
        }));
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var tree = kit.Tree(house);

        kit.MoveAll(6);

        var snatcher = Snatcher(kit);
        int fx = Math.Abs(tree.MapX - snatcher.MapX) >= Math.Abs(tree.MapY - snatcher.MapY) ? Math.Sign(tree.MapX - snatcher.MapX) : 0;
        int fy = fx == 0 ? Math.Sign(tree.MapY - snatcher.MapY) : 0;
        int Forward(NPC n) => (n.MapX - snatcher.MapX) * fx + (n.MapY - snatcher.MapY) * fy;
        int Side(NPC n) => (n.MapX - snatcher.MapX) * -fy + (n.MapY - snatcher.MapY) * fx;

        var raiders = kit.Npcs(ChristmasRaidKit.RaiderId);
        Assert.Equal(2, raiders.Count);
        Assert.True(Side(raiders[0]) * Side(raiders[1]) < 0, $"raiders not on both flanks: {Side(raiders[0])}, {Side(raiders[1])}");
        Assert.All(raiders, r => Assert.True(Tiles.Chebyshev((r.MapX, r.MapY), (snatcher.MapX, snatcher.MapY)) <= 2));
        var torch = Assert.Single(kit.Npcs(ChristmasRaidKit.TorchbearerId));
        Assert.True(Forward(torch) <= -2, $"torchbearer forward offset {Forward(torch)}");
    }

    [Fact]
    public void Snatcher_in_range_hits_the_tree_and_the_tree_changes_look()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);

        kit.Tick();
        kit.Tick();

        var tree = kit.Tree(house);
        Assert.Equal(1000, tree.CurrentHP);
        Assert.Equal(503, tree.CurrentBodyID);
    }

    [Fact]
    public void Tree_dying_loots_the_house_and_the_snatcher_flees()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);

        for (int i = 0; i < 4; i++) kit.Tick();

        Assert.Contains(house, kit.Get<IReadOnlyCollection<int>>("Looted"));
        Assert.False(kit.Get<IReadOnlyDictionary<int, NPC>>("Trees").ContainsKey(house));
        Assert.Equal(0.2, Snatcher(kit).MoveSpeed);
        Assert.False(kit.Map.LightGroupStates["h" + (house + 1)]);
    }

    [Fact]
    public void Killing_the_snatcher_in_time_saves_the_house_and_pays_defenders()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        kit.Tick();
        var snatcher = Snatcher(kit);
        var player = tp;
        kit.Map.SetCharacter(null, player.MapX, player.MapY);
        player.MapX = snatcher.MapX + 1;
        player.MapY = snatcher.MapY;
        kit.Map.SetCharacter(player, player.MapX, player.MapY);

        for (int i = 0; i < 3; i++) kit.Hit(snatcher, player, 1_000_000);

        Assert.Equal(NPC.States.Dead, snatcher.State);
        Assert.Equal(6, kit.Presents(player));
        Assert.True(kit.Tree(house).CurrentHP < kit.Tree(house).MaxHP);
        Assert.DoesNotContain(house, kit.Get<IReadOnlyCollection<int>>("Looted"));
    }

    [Fact]
    public void Damage_from_beyond_reach_does_nothing()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        var snatcher = Snatcher(kit);

        kit.Hit(snatcher, tp, 50);

        Assert.Equal(snatcher.MaxHP, snatcher.CurrentHP);
    }

    [Fact]
    public void Diagonal_steps_count_once_toward_reach()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        var snatcher = Snatcher(kit);
        var player = kit.PlayerAt(snatcher.MapX + 3, snatcher.MapY + 3, "Diagonal");

        kit.Hit(snatcher, player, 1_000_000);

        Assert.Equal(snatcher.MaxHP - ChristmasRaidKit.Cap, snatcher.CurrentHP);
    }

    [Fact]
    public void Damage_in_reach_is_capped_per_hit()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        var snatcher = Snatcher(kit);
        var player = tp;
        kit.Map.SetCharacter(null, player.MapX, player.MapY);
        player.MapX = snatcher.MapX + 2;
        player.MapY = snatcher.MapY;

        kit.Hit(snatcher, player, 1_000_000);

        Assert.Equal(snatcher.MaxHP - ChristmasRaidKit.Cap, snatcher.CurrentHP);
    }

    [Fact]
    public void Players_cannot_damage_a_house_tree()
    {
        using var kit = new ChristmasRaidKit();
        kit.Tick();
        var tree = kit.Tree(0);
        var player = kit.PlayerAt(tree.MapX + 1, tree.MapY);

        kit.Hit(tree, player, 1_000_000);

        Assert.Equal(tree.MaxHP, tree.CurrentHP);
    }

    [Fact]
    public void Raiders_still_take_damage_after_their_snatcher_dies()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        kit.Tick();
        var snatcher = Snatcher(kit);
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Map.SetCharacter(tp, tp.MapX, tp.MapY);
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);
        Assert.Equal(NPC.States.Dead, snatcher.State);

        kit.MoveAll(3);
        kit.Tick();
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        var fighter = kit.PlayerAt(raider.MapX + 1, raider.MapY, "Fighter");
        kit.Hit(raider, fighter, 1_000_000);

        Assert.Equal(raider.MaxHP - ChristmasRaidKit.Cap, raider.CurrentHP);
    }

    private static (ChristmasRaidKit Kit, NPC Captain, NPC Raider, Player Fighter) CaptainWave(Action<System.Text.Json.Nodes.JsonObject>? configure = null)
    {
        var (kit, _) = NightWithWave(raid =>
        {
            raid["captainAfterHour"] = 20;
            configure?.Invoke(raid);
        });
        var captain = Assert.Single(kit.Npcs(ChristmasRaidKit.CaptainId));
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        var fighter = kit.PlayerAt(raider.MapX + 1, raider.MapY, "Fighter");
        fighter.MaxStats.HP = 100000;
        fighter.CurrentHP = 100000;
        return (kit, captain, raider, fighter);
    }

    private static void Swing(ChristmasRaidKit kit, NPC raider, Player target)
    {
        raider.AggroTarget = target;
        raider.AttackEvent = null;
        raider.OnAttackEvent(kit.World);
    }

    [Fact]
    public void Shaman_drops_a_healing_zone_on_the_most_hurt_goblin()
    {
        var (kit, _) = NightWithWave(raid => raid["groups"] = System.Text.Json.Nodes.JsonNode.Parse(
            "[{\"fromWave\": 1, \"raiders\": [1, 1], \"torchbearers\": [0, 0], \"shamans\": [1, 1]}]"));
        using var _k = kit;
        var shaman = Assert.Single(kit.Npcs(ChristmasRaidKit.ShamanId));
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        kit.Teleport(raider, shaman.MapX + 1, shaman.MapY);
        raider.CurrentHP = raider.MaxHP - 3 * ChristmasRaidKit.Cap;

        kit.Tick();
        var zone = Assert.Single(kit.Map.GroundZones.All);
        Assert.Equal("heal", zone.Effect.ZoneStyle);
        Assert.Contains((raider.MapX, raider.MapY), zone.Tiles);
        long afterCast = raider.CurrentHP;

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 1.5)
        {
            kit.World.EventHandler.Update(kit.World);
            Thread.Sleep(5);
        }

        Assert.Equal(afterCast + ChristmasRaidKit.Cap, raider.CurrentHP);
    }

    [Fact]
    public void Captain_war_scream_doubles_his_goblins_damage_and_halves_what_they_take()
    {
        var (kit, captain, raider, fighter) = CaptainWave();
        using var _k = kit;
        captain.CurrentHP = captain.MaxHP / 2;
        kit.Tick();

        Swing(kit, raider, fighter);
        Assert.Equal(100000 - 8000, fighter.CurrentHP);

        kit.Hit(raider, fighter, 1_000_000);
        Assert.Equal(raider.MaxHP - ChristmasRaidKit.Cap / 2, raider.CurrentHP);
    }

    [Fact]
    public void War_scream_glows_on_buffed_goblins_until_it_fades()
    {
        var (kit, captain, raider, fighter) = CaptainWave(raid =>
            raid["warScream"] = System.Text.Json.Nodes.JsonNode.Parse("{\"seconds\": 1, \"animation\": [815024, 0], \"pulseSeconds\": 2}"));
        using var _k = kit;
        var watcher = (Goose.Testing.TestWorldFixture.CapturingPlayer)fighter;
        captain.CurrentHP = captain.MaxHP / 2;

        kit.Tick();
        kit.Tick(0.25);
        Assert.Contains(watcher.Sent, m => m.Contains("SPP" + raider.LoginID + ",815024,0"));

        kit.Tick(1);
        Assert.Contains(watcher.Sent, m => m.Contains("The goblins' fury fades."));
    }

    [Fact]
    public void Captain_above_half_health_does_not_scream()
    {
        var (kit, captain, raider, fighter) = CaptainWave();
        using var _k = kit;
        captain.CurrentHP = captain.MaxHP / 2 + 1;
        kit.Tick();

        Swing(kit, raider, fighter);
        Assert.Equal(100000 - 4000, fighter.CurrentHP);

        kit.Hit(raider, fighter, 1_000_000);
        Assert.Equal(raider.MaxHP - ChristmasRaidKit.Cap, raider.CurrentHP);
    }

    [Fact]
    public void Fleeing_snatcher_walks_around_its_own_escort()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var raiders = kit.Npcs(ChristmasRaidKit.RaiderId);
        var firstStep = kit.Map.FindPath(snatcher.MapX, snatcher.MapY, 20, 38)![0];
        kit.Teleport(raiders[0], firstStep.X, firstStep.Y);
        var start = (snatcher.MapX, snatcher.MapY);

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal(1, Tiles.Chebyshev(start, (snatcher.MapX, snatcher.MapY)));
    }

    [Fact]
    public void Fleeing_snatcher_boxed_in_by_its_escort_swaps_past_it()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        FleeClearOfEscort(kit);
        kit.Teleport(snatcher, 10, 30);
        kit.Teleport(raider, 10, 31);
        foreach (var (x, y) in new[] { (9, 30), (11, 30), (10, 29), (9, 31), (11, 31) })
            kit.Map.SetTile(x, y, new BlockedTile());

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal((10, 31), (snatcher.MapX, snatcher.MapY));
        Assert.Equal((10, 30), (raider.MapX, raider.MapY));
        Assert.Same(snatcher, kit.Map.GetCharacterAt(10, 31));
        Assert.Same(raider, kit.Map.GetCharacterAt(10, 30));
    }

    private static void FleeClearOfEscort(ChristmasRaidKit kit)
    {
        int x = 1;
        foreach (var npc in kit.Map.NPCs.Where(n => n.State == NPC.States.Alive && n.NPCTemplateID != ChristmasRaidKit.SnatcherId && n.NPCTemplateID != ChristmasRaidKit.TreeId).ToList())
            kit.Teleport(npc, x++, 1);
    }

    [Fact]
    public void Fleeing_snatcher_blinks_just_past_a_blocking_player()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        FleeClearOfEscort(kit);
        var snatcher = Snatcher(kit);
        var path = kit.Map.FindPath(snatcher.MapX, snatcher.MapY, 20, 38)!;
        kit.PlayerAt(path[0].X, path[0].Y, "Blocker");

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal(path[1], (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void Snatcher_blinks_past_a_player_two_tiles_ahead()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        FleeClearOfEscort(kit);
        var snatcher = Snatcher(kit);
        var path = kit.Map.FindPath(snatcher.MapX, snatcher.MapY, 20, 38)!;
        kit.PlayerAt(path[1].X, path[1].Y, "Blocker");

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal(path[2], (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void Snatcher_waits_behind_a_blocking_player_instead_of_dodging_around()
    {
        var (kit, _) = NightWithWave(raid => raid["snatcher"]!["blinkStuckSeconds"] = 100);
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        FleeClearOfEscort(kit);
        var snatcher = Snatcher(kit);
        var path = kit.Map.FindPath(snatcher.MapX, snatcher.MapY, 20, 38)!;
        kit.PlayerAt(path[0].X, path[0].Y, "Blocker");
        var start = (snatcher.MapX, snatcher.MapY);

        for (int i = 0; i < 3; i++) snatcher.OnMoveEvent(kit.World);

        Assert.Equal(start, (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void Fleeing_snatcher_heads_for_an_exit_on_a_warp_tile()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        for (int x = 18; x <= 22; x++) kit.Map.SetTile(x, 38, new WarpTile());
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var start = (snatcher.MapX, snatcher.MapY);

        snatcher.OnMoveEvent(kit.World);

        Assert.NotEqual(start, (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void While_the_snatcher_loots_the_escort_goes_after_players_near_the_house()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var door = house == 0 ? (X: 20, Y: 20) : (X: 30, Y: 30);
        WalkSnatcherToTree(kit, house);
        kit.Tick();

        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        kit.Teleport(raider, door.X, door.Y + 1);
        var fighter = kit.PlayerAt(door.X + 5, door.Y + 1, "Fighter");
        kit.MoveAll(6);

        Assert.Same(fighter, raider.AggroTarget);
        Assert.True(Tiles.Walk(kit.Map, raider, fighter) <= 1);
    }

    [Fact]
    public void While_the_snatcher_loots_an_idle_escort_patrols_around_the_door()
    {
        var (kit, _) = NightWithWave(raid => raid["escort"]!["patrolPauseSeconds"] = 0);
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var door = house == 0 ? (X: 20, Y: 20) : (X: 30, Y: 30);
        WalkSnatcherToTree(kit, house);
        kit.Tick();

        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        kit.Teleport(raider, door.X, door.Y + 1);
        var visited = new HashSet<(int, int)>();
        for (int i = 0; i < 40; i++)
        {
            kit.MoveAll();
            visited.Add((raider.MapX, raider.MapY));
            Assert.True(Math.Max(Math.Abs(raider.MapX - door.X), Math.Abs(raider.MapY - door.Y)) <= 3);
        }

        Assert.Null(raider.AggroTarget);
        Assert.True(visited.Count >= 6, $"only visited {visited.Count} tiles");
    }

    [Fact]
    public void While_the_snatcher_loots_a_ranged_goblin_in_range_holds_its_ground()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var door = house == 0 ? (X: 20, Y: 20) : (X: 30, Y: 30);
        WalkSnatcherToTree(kit, house);
        kit.Tick();

        var torch = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        torch.AttackRange = 10;
        kit.Teleport(torch, door.X - 3, door.Y + 1);
        var fighter = kit.PlayerAt(door.X + 5, door.Y + 1, "Fighter");
        kit.MoveAll(6);

        Assert.Same(fighter, torch.AggroTarget);
        Assert.Equal((door.X - 3, door.Y + 1), (torch.MapX, torch.MapY));
    }

    [Fact]
    public void After_a_save_the_escort_retreats_to_the_pass()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var snatcher = Snatcher(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Map.SetCharacter(tp, tp.MapX, tp.MapY);
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);
        kit.Teleport(raider, 22, 35);
        var fighter = kit.PlayerAt(22, 34, "Fighter");

        kit.MoveAll(5);

        Assert.Null(raider.AggroTarget);
        Assert.NotEqual(NPC.States.Alive, raider.State);
        Assert.Equal(fighter.MaxHP, fighter.CurrentHP);
    }

    [Fact]
    public void After_catching_the_snatcher_the_escort_retreats_to_the_pass()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Map.SetCharacter(tp, tp.MapX, tp.MapY);
        var listener = kit.PlayerAt(2, 2, "Listener");
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);
        kit.Teleport(raider, 22, 35);

        kit.MoveAll(5);

        Assert.NotEqual(NPC.States.Alive, raider.State);
        Assert.Contains(listener.Sent, m => m.Contains("retreat to the pass"));
    }

    [Fact]
    public void Snatcher_does_not_blink_further_than_blink_tiles()
    {
        var (kit, _) = NightWithWave(raid => raid["snatcher"]!["blinkTiles"] = 2);
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        FleeClearOfEscort(kit);
        var snatcher = Snatcher(kit);
        var start = (snatcher.MapX, snatcher.MapY);
        var path = kit.Map.FindPath(snatcher.MapX, snatcher.MapY, 20, 38)!;
        kit.PlayerAt(path[0].X, path[0].Y, "Blocker");
        kit.PlayerAt(path[1].X, path[1].Y, "Second");

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal(start, (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void A_straggling_escort_speeds_up_instead_of_teleporting()
    {
        var (kit, _) = NightWithWave(raid => raid["escort"]!["catchUpMoveSeconds"] = 0.35);
        using var _k = kit;
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        kit.Teleport(raider, 5, 30);

        raider.OnMoveEvent(kit.World);

        Assert.True(Tiles.Chebyshev((5, 30), (raider.MapX, raider.MapY)) <= 1);
        Assert.Equal(0.35, raider.MoveSpeed, 3);
    }

    [Fact]
    public void A_stuck_escort_blinks_just_past_what_blocks_it()
    {
        var (kit, _) = NightWithWave(raid => raid["escort"]!["stuckSeconds"] = 0);
        using var _k = kit;
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        for (int x = 3; x <= 12; x++)
        {
            kit.Map.SetTile(x, 29, new BlockedTile());
            kit.Map.SetTile(x, 31, new BlockedTile());
        }
        kit.Map.SetTile(3, 30, new BlockedTile());
        kit.Teleport(raider, 5, 30);
        kit.PlayerAt(6, 30, "Blocker");

        raider.OnMoveEvent(kit.World);
        raider.OnMoveEvent(kit.World);

        Assert.Equal((7, 30), (raider.MapX, raider.MapY));
    }

    [Fact]
    public void An_escort_walks_up_to_a_block_further_down_a_corridor_instead_of_freezing()
    {
        var (kit, _) = NightWithWave(raid => raid["escort"]!["stuckSeconds"] = 100);
        using var _k = kit;
        var raider = kit.Npcs(ChristmasRaidKit.RaiderId).First();
        for (int x = 3; x <= 12; x++)
        {
            kit.Map.SetTile(x, 29, new BlockedTile());
            kit.Map.SetTile(x, 31, new BlockedTile());
        }
        kit.Map.SetTile(3, 30, new BlockedTile());
        kit.Teleport(raider, 4, 30);
        kit.PlayerAt(10, 30, "Blocker");

        for (int i = 0; i < 8; i++) raider.OnMoveEvent(kit.World);

        Assert.Equal((9, 30), (raider.MapX, raider.MapY));
    }

    [Fact]
    public void A_retreating_escort_blinks_past_a_player_blocking_its_way_out()
    {
        var (kit, tp) = NightWithWave(raid => raid["escort"]!["stuckSeconds"] = 0);
        using var _k = kit;
        HouseUnderAttack(kit);
        var snatcher = Snatcher(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Map.SetCharacter(tp, tp.MapX, tp.MapY);
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);
        for (int y = 30; y <= 37; y++)
        {
            kit.Map.SetTile(19, y, new BlockedTile());
            kit.Map.SetTile(21, y, new BlockedTile());
        }
        kit.Map.SetTile(20, 30, new BlockedTile());
        kit.Teleport(raider, 20, 31);
        kit.PlayerAt(20, 32, "Blocker");

        raider.OnMoveEvent(kit.World);
        raider.OnMoveEvent(kit.World);

        Assert.Equal((20, 33), (raider.MapX, raider.MapY));
    }

    [Fact]
    public void Nightfall_announces_the_raids_to_everyone_in_chat()
    {
        using var kit = new ChristmasRaidKit();
        var player = kit.PlayerAt(10, 10);
        using var sock = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.InterNetwork, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp);
        player.Sock = sock;
        kit.World.PlayerHandler.AddPlayer(player, kit.World);
        player.State = Player.States.Ready;
        kit.Tick();
        kit.SetHour(20);
        kit.Tick();

        Assert.Contains(player.Sent, m => m.Contains("[Event] Night has fallen on Hollybrook. The goblin raids have begun!"));
    }

    [Fact]
    public void Raid_goblins_do_not_regenerate()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        var snatcher = Snatcher(kit);
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Hit(snatcher, tp, snatcher.MaxHP / 2);
        long hurt = snatcher.CurrentHP;
        Assert.True(hurt < snatcher.MaxHP);

        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (clock.Elapsed.TotalSeconds < 2.5)
        {
            kit.World.EventHandler.Update(kit.World);
            Thread.Sleep(5);
        }

        Assert.Equal(hurt, snatcher.CurrentHP);
    }

    [Fact]
    public void Escort_formation_follows_the_route_around_a_wall_instead_of_blocking_it()
    {
        var (kit, _) = NightWithWave(r =>
        {
            r["groups"] = JsonNode.Parse("[{\"fromWave\":1,\"raiders\":[3,3],\"torchbearers\":[0,0],\"shamans\":[0,0]}]");
            r["houses"] = JsonNode.Parse("[{\"name\":\"the Baker's house\",\"door\":[20,20],\"tree\":[20,17],\"lightGroup\":\"h1\"}]");
        });
        using var _k = kit;
        for (int x = 8; x <= 32; x++) kit.Map.SetTile(x, 25, new BlockedTile());
        var snatcher = Snatcher(kit);
        var tree = kit.Tree(0);

        int closest = int.MaxValue;
        for (int i = 0; i < 70 && closest > 2; i++)
        {
            kit.MoveAll();
            closest = Math.Min(closest, Tiles.Walk(kit.Map, snatcher, tree));
        }

        Assert.True(closest <= 2, $"snatcher only got to {snatcher.MapX},{snatcher.MapY}");
    }

    [Fact]
    public void Saving_a_house_announces_it_with_a_capital_letter()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var snatcher = Snatcher(kit);
        var listener = kit.PlayerAt(2, 2, "Listener");
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        kit.Map.SetCharacter(tp, tp.MapX, tp.MapY);

        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);

        string name = house == 0 ? "The Baker's house" : "The Tinker's shop";
        Assert.Contains(listener.Sent, m => m.Contains(name + " is safe!"));
    }

    [Fact]
    public void Escort_walks_the_fleeing_snatcher_out()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        kit.Teleport(raider, snatcher.MapX + 1, snatcher.MapY);

        kit.MoveAll(6);

        Assert.True(Tiles.Chebyshev((raider.MapX, raider.MapY), (snatcher.MapX, snatcher.MapY)) <= 2,
            $"raider at {raider.MapX},{raider.MapY}, snatcher at {snatcher.MapX},{snatcher.MapY}");
    }

    [Fact]
    public void Escort_keeps_pace_with_the_fleeing_snatcher_until_it_is_caught()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        double walking = raider.MoveSpeed;
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);

        Assert.Equal(snatcher.MoveSpeed, raider.MoveSpeed);

        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = snatcher.MapX + 1;
        tp.MapY = snatcher.MapY;
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, tp, 1_000_000);

        Assert.Equal(walking, raider.MoveSpeed);
    }

    [Fact]
    public void Escort_leaves_with_a_snatcher_that_escaped()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        kit.Teleport(snatcher, 20, 37);
        kit.Teleport(raider, 22, 35);

        kit.MoveAll(5);

        Assert.Equal(NPC.States.Dead, snatcher.State);
        Assert.NotEqual(NPC.States.Alive, raider.State);
    }

    [Fact]
    public void Catching_a_fleeing_snatcher_pays_less_than_a_save()
    {
        var (kit, tp) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);
        var player = tp;
        kit.Map.SetCharacter(null, player.MapX, player.MapY);
        player.MapX = snatcher.MapX + 1;
        player.MapY = snatcher.MapY;

        for (int i = 0; i < 3; i++) kit.Hit(snatcher, player, 1_000_000);

        Assert.Equal(3, kit.Presents(player));
    }

    [Fact]
    public void A_snatcher_reaching_the_exit_escapes()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        for (int i = 0; i < 4; i++) kit.Tick();
        var snatcher = Snatcher(kit);

        kit.Teleport(snatcher, 20, 37);
        kit.MoveAll();

        Assert.Equal(NPC.States.Dead, snatcher.State);
        kit.Tick();
        Assert.Null(kit.Get<object?>("Current"));
    }

    [Fact]
    public void Next_wave_only_raids_unlooted_houses_and_the_night_ends_when_all_are_looted()
    {
        var (kit, _) = NightWithWave(raid => raid["nextWaveDelaySeconds"] = 0);
        using var _k = kit;
        for (int wave = 0; wave < 2; wave++)
        {
            int house = HouseUnderAttack(kit);
            WalkSnatcherToTree(kit, house);
            for (int i = 0; i < 4; i++) kit.Tick();
            kit.Teleport(Snatcher(kit), 20, 37);
            kit.MoveAll();
            kit.Tick();
            kit.Tick();
        }

        Assert.Equal(2, kit.Get<IReadOnlyCollection<int>>("Looted").Count);
        Assert.Equal(2, kit.Get<int>("WaveCount"));
        Assert.True(kit.Get<bool>("NightOver"));
    }

    [Fact]
    public void Blocked_snatcher_blinks_into_range_of_the_tree()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        var tree = kit.Tree(house);
        var snatcher = Snatcher(kit);
        kit.Teleport(snatcher, tree.MapX, tree.MapY + 5);
        kit.PlayerAt(tree.MapX, tree.MapY + 4, "Blocker");
        kit.PlayerAt(tree.MapX - 1, tree.MapY + 5, "Blocker2");
        kit.PlayerAt(tree.MapX + 1, tree.MapY + 5, "Blocker3");
        kit.PlayerAt(tree.MapX, tree.MapY + 6, "Blocker4");

        snatcher.OnMoveEvent(kit.World);

        Assert.Equal((tree.MapX, tree.MapY + 3), (snatcher.MapX, snatcher.MapY));
    }

    [Fact]
    public void Raiders_go_for_players_next_to_the_tree()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        var tree = kit.Tree(house);
        var hider = kit.PlayerAt(tree.MapX + 1, tree.MapY, "Hider");

        kit.MoveAll();

        Assert.Same(hider, Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId)).AggroTarget);
    }

    [Fact]
    public void Raider_hits_take_a_share_of_max_hp_whatever_the_armour()
    {
        var (kit, _) = NightWithWave();
        using var _k = kit;
        var raider = Assert.Single(kit.Npcs(ChristmasRaidKit.RaiderId));
        var tank = kit.PlayerAt(raider.MapX + 1, raider.MapY, "Tank");
        tank.MaxStats.AC = 100000;
        raider.AggroTarget = tank;

        raider.OnAttackEvent(kit.World);

        Assert.Equal(100000 - 4000, tank.CurrentHP);
    }

    [Fact]
    public void Torchbearer_hits_from_range_for_its_own_share()
    {
        var (kit, _) = NightWithWave(raid => raid["groups"]![0]!["torchbearers"] = new JsonArray(1, 1));
        using var _k = kit;
        var torch = Assert.Single(kit.Npcs(ChristmasRaidKit.TorchbearerId));
        var target = kit.PlayerAt(torch.MapX + 3, torch.MapY, "Archer");
        torch.AggroTarget = target;

        torch.OnAttackEvent(kit.World);

        Assert.Equal(100000 - 8000, target.CurrentHP);
    }

    [Fact]
    public void Torchbearer_picks_priests_before_closer_warriors()
    {
        var (kit, tp) = NightWithWave(raid =>
        {
            raid["groups"]![0]!["torchbearers"] = new JsonArray(1, 1);
            raid["escort"]!["torchTargetClasses"] = new JsonArray(5, 4, 2, 3);
        });
        using var _k = kit;
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = 1;
        tp.MapY = 1;
        var torch = Assert.Single(kit.Npcs(ChristmasRaidKit.TorchbearerId));
        var warrior = kit.PlayerAt(torch.MapX + 1, torch.MapY, "Warrior");
        warrior.ClassID = 3;
        var priest = kit.PlayerAt(torch.MapX + 3, torch.MapY + 1, "Priest");
        priest.ClassID = 5;

        kit.MoveAll();

        Assert.Same(priest, torch.AggroTarget);
    }

    [Fact]
    public void Torchbearer_never_melees_without_a_hit_share()
    {
        var (kit, _) = NightWithWave(raid =>
        {
            raid["groups"]![0]!["torchbearers"] = new JsonArray(1, 1);
            raid["mobs"]!["torchbearer"]!["hitPercent"] = 0;
        });
        using var _k = kit;
        var torch = Assert.Single(kit.Npcs(ChristmasRaidKit.TorchbearerId));
        var target = kit.PlayerAt(torch.MapX + 1, torch.MapY, "Adjacent");
        torch.AggroTarget = target;

        torch.OnAttackEvent(kit.World);

        Assert.Equal(100000, target.CurrentHP);
    }

    [Fact]
    public void Torchbearer_bolt_splashes_players_next_to_its_target()
    {
        var (kit, tp) = NightWithWave(raid => raid["groups"]![0]!["torchbearers"] = new JsonArray(1, 1));
        using var _k = kit;
        kit.Map.SetCharacter(null, tp.MapX, tp.MapY);
        tp.MapX = 1;
        tp.MapY = 1;
        var torch = Assert.Single(kit.Npcs(ChristmasRaidKit.TorchbearerId));
        var target = kit.PlayerAt(torch.MapX + 3, torch.MapY, "Target");
        var beside = kit.PlayerAt(torch.MapX + 4, torch.MapY + 1, "Beside");
        var apart = kit.PlayerAt(torch.MapX + 3, torch.MapY + 3, "Apart");
        torch.AggroTarget = target;

        torch.OnAttackEvent(kit.World);

        Assert.Equal(100000 - 8000, target.CurrentHP);
        Assert.Equal(100000 - 8000, beside.CurrentHP);
        Assert.Equal(100000, apart.CurrentHP);
    }

    [Fact]
    public void Dawn_pays_the_town_held_bonus_and_replants_trees()
    {
        var (kit, tp) = NightWithWave(raid => raid["nextWaveDelaySeconds"] = 0);
        using var _k = kit;
        int house = HouseUnderAttack(kit);
        WalkSnatcherToTree(kit, house);
        kit.Tick();
        var snatcher = Snatcher(kit);
        var player = tp;
        kit.Map.SetCharacter(null, player.MapX, player.MapY);
        player.MapX = snatcher.MapX + 1;
        player.MapY = snatcher.MapY;
        for (int i = 0; i < 3; i++) kit.Hit(snatcher, player, 1_000_000);

        kit.SetHour(6);

        Assert.False(kit.Get<bool>("Active"));
        Assert.Equal(6 + 5, kit.Presents(player));
        Assert.Empty(kit.Npcs(ChristmasRaidKit.RaiderId));
        Assert.Equal(2, kit.Npcs(ChristmasRaidKit.TreeId).Count);
        Assert.Equal(kit.Tree(house).MaxHP, kit.Tree(house).CurrentHP);
    }

    [Fact]
    public void Raid_commands_start_a_wave_and_end_the_night()
    {
        using var kit = new ChristmasRaidKit();
        var gm = kit.PlayerAt(5, 5, "Gm");
        gm.Access = Player.AccessStatus.GameMaster;
        kit.Tick();

        Assert.True(kit.Fixture.RunCommand(gm, "/raid wave"));
        Assert.True(kit.Get<bool>("Forced"));
        Assert.Single(kit.Npcs(ChristmasRaidKit.SnatcherId));

        kit.SetHour(12);
        Assert.True(kit.Get<bool>("Active"));

        Assert.True(kit.Fixture.RunCommand(gm, "/raid end"));
        Assert.False(kit.Get<bool>("Active"));
        Assert.Empty(kit.Npcs(ChristmasRaidKit.SnatcherId));
    }
}

internal static class Tiles
{
    public static int Chebyshev((int X, int Y) a, (int X, int Y) b) => Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));

    public static int Walk(Map map, ICharacter a, ICharacter b)
    {
        var seen = new HashSet<(int, int)> { (a.MapX, a.MapY) };
        var frontier = new List<(int X, int Y)> { (a.MapX, a.MapY) };
        for (int step = 0; step < 50; step++)
        {
            if (frontier.Any(t => t.X == b.MapX && t.Y == b.MapY)) return step;
            var next = new List<(int X, int Y)>();
            foreach (var (x, y) in frontier)
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    if (!map.IsTileStaticBlocked(x + dx, y + dy) && seen.Add((x + dx, y + dy)))
                        next.Add((x + dx, y + dy));
            frontier = next;
        }
        return int.MaxValue;
    }
}
