using NLog;
using Goose.Testing;

namespace Goose.Tests;

public sealed class CastWatchTests : IDisposable
{
    private readonly TestWorldFixture fixture = new(s => s.SpellbookSize = 10);
    private readonly TestWorldFixture.CapturingPlayer gm;
    private readonly TestWorldFixture.CapturingPlayer player;
    private readonly List<string> lines = [];
    private readonly string directory = Directory.CreateTempSubdirectory("castwatch").FullName;
    private DateTime now = new(2026, 12, 26, 18, 21, 38, 42, DateTimeKind.Utc);

    public CastWatchTests()
    {
        this.UseFreshWatch();
        var map = this.fixture.AddBaseMap(56, "Test");
        map.CanCast = true;

        this.gm = this.fixture.CommandPlayerOn(map, 1, 1, "Gm");
        this.gm.Access = Player.AccessStatus.GameMaster;

        this.player = this.fixture.CommandPlayerOn(map, 2, 2, "Wourldd");
        this.player.PlayerID = 109;
        this.player.LoginID = 5;
        this.player.Spellbook = new Spellbook(this.player, this.fixture.Settings);
        this.player.BaseStats = new AttributeSet { HP = 100, MP = 100 };
        this.player.MaxStats = this.player.BaseStats + new AttributeSet();
        this.player.CurrentHP = 100;
        this.player.CurrentMP = 100;
        this.player.Spellbook.AddSpell(new Spell
        {
            ID = 412,
            Name = "Heal",
            Target = Spell.SpellTargets.Self,
            Aether = 60000,
            SpellEffect = new SpellEffect { ID = 7, Name = "Heal" },
        }, this.fixture.World);
        this.fixture.RegisterDatabasePlayer(this.player);
    }

    private void MakeDead(bool dead) =>
        typeof(Player).GetProperty(nameof(Player.IsDead))!.SetValue(this.player, dead);

    private void Mount()
    {
        var template = this.fixture.AddBaseItemTemplate(651, "Horse", ItemTemplate.UseTypes.Armor,
            t => t.Slot = ItemTemplate.ItemSlots.Mount);
        var mount = new Item();
        mount.LoadFromTemplate(template);
        this.fixture.World.ItemHandler.AddAndAssignId(mount, this.fixture.World);
        Assert.True(this.player.Inventory.AddItem(mount, 1, this.fixture.World));
        Assert.True(this.player.Inventory.Equip(mount, this.fixture.World));
        Assert.True(this.player.IsMounted(this.fixture.World));
    }

    private CastWatch Watch => this.fixture.World.CastWatch;

    private void UseFreshWatch() =>
        this.fixture.World.CastWatch = new CastWatch(this.fixture.World, new CastLogFiles(() => this.directory, this.lines.Add))
        {
            UtcNow = () => this.now,
        };

    public void Dispose()
    {
        this.fixture.Dispose();
        Directory.Delete(this.directory, true);
    }

    [Fact]
    public void Casts_in_one_second_become_one_line_when_the_second_passes()
    {
        this.Watch.Toggle(this.player);

        this.fixture.RunCommand(this.player, "CAST1,5");
        this.now = this.now.AddMilliseconds(500);
        this.fixture.RunCommand(this.player, "CAST1,5");
        this.fixture.RunCommand(this.player, "CAST1,99");
        this.Watch.Update();
        Assert.Empty(this.lines);

        this.now = this.now.AddSeconds(1);
        this.Watch.Update();

        Assert.Equal("2026-12-26T18:21:38Z Wourldd id=109 map=56 ok=1 no=2 pos=2,2 steps=0 swings=0 at=42,542,542 hits=1:0,1:-,2:- near=0,0,0 casts=412>self:2,412>missing:1",
            Assert.Single(this.lines));
    }

    [Fact]
    public void Unwatched_casts_are_not_logged()
    {
        this.fixture.RunCommand(this.player, "CAST1,5");
        this.Watch.Flush();

        Assert.Empty(this.lines);
        Assert.NotEqual(0, this.player.Spellbook.GetSlotLastCast(1));
    }

    [Fact]
    public void Casts_while_dead_or_mounted_are_logged_as_rejected()
    {
        this.Watch.Toggle(this.player);

        this.MakeDead(true);
        this.fixture.RunCommand(this.player, "CAST1,5");
        this.MakeDead(false);
        this.Mount();
        this.fixture.RunCommand(this.player, "CAST1,5");
        this.Watch.Flush();

        Assert.Contains(" ok=0 no=2 ", Assert.Single(this.lines));
    }

    [Fact]
    public void Changing_map_mid_second_starts_a_new_line()
    {
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", true);
        this.Watch.Record(this.player, new CastOrigin(57, 2, 2, 0), 1, "self", true);
        this.Watch.Flush();

        Assert.Collection(this.lines, l => Assert.Contains(" map=56 ok=1 ", l), l => Assert.Contains(" map=57 ok=1 ", l));
    }

    [Fact]
    public void Successful_tile_casts_are_logged_as_accepted()
    {
        var effect = this.fixture.AddBaseSpellEffect(9, "Zone", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.GroundZone;
            e.TargetType = SpellEffect.TargetTypes.Area;
            e.TargetSize = 1;
            e.Duration = 10;
            e.ZoneTickMs = 1000;
            e.HPFormula = "0";
        });
        var spell = this.fixture.AddBaseSpell(500, "Fire Patch", effect.ID, s =>
        {
            s.Target = Spell.SpellTargets.Target;
            s.GroundTargetable = true;
        });
        this.player.Spellbook.AddSpell(spell, this.fixture.World);
        this.Watch.Toggle(this.player);

        this.fixture.RunCommand(this.player, "CAST2,0,3,3");
        this.Watch.Flush();

        Assert.EndsWith(" ok=1 no=0 pos=2,2 steps=0 swings=0 at=42 hits=1:- near=0 casts=500>tile:1", Assert.Single(this.lines));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Area_casts_log_how_many_targets_they_hit(int monsters)
    {
        var effect = this.fixture.AddBaseSpellEffect(9, "Slam", e =>
        {
            e.EffectType = SpellEffect.EffectTypes.Formula;
            e.TargetType = SpellEffect.TargetTypes.Area;
            e.TargetSize = 2;
            e.Effected = SpellEffect.SpellEffected.NPCPlayer;
            e.MinimumLevelEffected = 0;
            e.MaximumLevelEffected = 50;
            e.HPFormula = "0";
            e.MPFormula = "0";
        });
        this.player.Spellbook.AddSpell(this.fixture.AddBaseSpell(500, "Slam", effect.ID,
            s => s.Target = Spell.SpellTargets.Self), this.fixture.World);
        var template = this.fixture.AddNpcTemplate(9001, "Goblin", t => t.CanBeKilled = true);
        for (int i = 0; i < monsters; i++) this.fixture.SpawnNpc(this.player.Map, 3 + i, 3, template);
        this.Watch.Toggle(this.player);

        this.fixture.RunCommand(this.player, "CAST2,5");
        this.Watch.Flush();

        Assert.Contains($" at=42 hits=1:{monsters} near={monsters} casts=500>self:1", Assert.Single(this.lines));
    }

    [Fact]
    public void Steps_and_swings_are_logged_without_any_casts()
    {
        this.Watch.Toggle(this.player);

        this.fixture.RunCommand(this.player, "M2");
        this.fixture.RunCommand(this.player, "M3");
        this.fixture.RunCommand(this.player, "ATT");
        this.Watch.Flush();

        Assert.Equal("2026-12-26T18:21:38Z Wourldd id=109 map=56 ok=0 no=0 pos=3,3 steps=2 swings=1 at= hits= near= casts=",
            Assert.Single(this.lines));
    }

    [Fact]
    public void Unwatched_steps_and_swings_are_not_logged()
    {
        this.fixture.RunCommand(this.player, "M2");
        this.fixture.RunCommand(this.player, "ATT");
        this.Watch.Flush();

        Assert.Empty(this.lines);
    }

    [Fact]
    public void Only_living_killable_monsters_in_range_count_as_near()
    {
        var goblin = this.fixture.AddNpcTemplate(9001, "Goblin");
        var vendor = this.fixture.AddNpcTemplate(9002, "Vendor", t => t.CanBeKilled = false);
        this.fixture.SpawnNpc(this.player.Map, 4, 4, goblin);
        this.fixture.SpawnNpc(this.player.Map, 5, 5, goblin).State = NPC.States.Dead;
        this.fixture.SpawnNpc(this.player.Map, 6, 6, vendor);

        Assert.Equal(1, CastOrigin.Of(this.player).Monsters);
    }

    [Fact]
    public void Hits_point_at_their_spell_when_casts_interleave()
    {
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", true, 3);
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 2, "self", true, 0);
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", false);
        this.Watch.Flush();

        Assert.Contains(" hits=1:3,2:0,1:- near=0,0,0 casts=1>self:2,2>self:1", Assert.Single(this.lines));
    }

    [Fact]
    public void Offsets_are_capped_but_every_cast_is_counted()
    {
        for (int i = 0; i < CastWatch.MaxOffsets + 40; i++) this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", false);
        this.Watch.Flush();

        string line = Assert.Single(this.lines);
        Assert.Contains($" no={CastWatch.MaxOffsets + 40} ", line);
        Assert.Equal(CastWatch.MaxOffsets, line.Split(" at=")[1].Split(' ')[0].Split(',').Length);
    }

    [Fact]
    public void A_failing_write_does_not_break_the_tick_or_repeat()
    {
        int writes = 0;
        this.fixture.World.CastWatch = new CastWatch(this.fixture.World, new CastLogFiles(() => this.directory, _ =>
        {
            writes++;
            throw new IOException();
        }))
        { UtcNow = () => this.now };
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", true);
        this.now = this.now.AddSeconds(1);

        this.fixture.World.Update();
        this.fixture.World.Update();

        Assert.Equal(1, writes);
    }

    [Fact]
    public void Deleted_characters_can_be_removed_by_id()
    {
        this.Watch.Toggle(4242);

        this.fixture.RunCommand(this.gm, "/castwatch");
        Assert.Contains(this.gm.Sent, s => s.Contains("Watching casts: #4242"));

        this.fixture.RunCommand(this.gm, "/castwatch #4242");
        Assert.Empty(this.Watch.Watched);
    }

    [Theory]
    [InlineData("CAST")]
    [InlineData("CASTx,y")]
    [InlineData("CAST0,5")]
    [InlineData("CAST11,5")]
    [InlineData("CAST2,5")]
    [InlineData("CAST1,0,3,3")]
    public void Malformed_and_impossible_casts_are_logged_as_rejected(string packet)
    {
        this.Watch.Toggle(this.player);

        this.fixture.RunCommand(this.player, packet);
        this.Watch.Flush();

        Assert.Contains(" ok=0 no=1 ", Assert.Single(this.lines));
    }

    [Fact]
    public void Extra_combinations_are_counted_as_other()
    {
        for (int i = 1; i <= 7; i++) this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), i, "self", true);
        this.Watch.Flush();

        Assert.EndsWith("casts=1>self:1,2>self:1,3>self:1,4>self:1,5>self:1 other=2", Assert.Single(this.lines));
    }

    [Fact]
    public void Command_toggles_and_lists_offline_players()
    {
        this.fixture.RunCommand(this.gm, "/castwatch Wourldd");
        Assert.True(this.Watch.IsWatched(this.player));

        this.gm.Sent.Clear();
        this.fixture.RunCommand(this.gm, "/castwatch");
        Assert.Contains(this.gm.Sent, s => s.Contains("Watching casts: Wourldd"));

        this.fixture.RunCommand(this.gm, "/castwatch Wourldd");
        Assert.False(this.Watch.IsWatched(this.player));
    }

    [Fact]
    public void Command_is_refused_without_the_privilege()
    {
        this.player.Sent.Clear();
        this.fixture.RunCommand(this.player, "/castwatch Wourldd");

        Assert.False(this.Watch.IsWatched(this.player));
        Assert.Empty(this.player.Sent);
    }

    [Fact]
    public void The_watch_list_survives_a_restart()
    {
        this.Watch.Toggle(this.player);
        var saved = this.fixture.World.WorldState.PlanSave().Upserts
            .Select(u => new KeyValuePair<string, string>(u.Key, u.Json)).ToList();

        this.fixture.World.WorldState.LoadRows(saved);
        this.UseFreshWatch();

        Assert.True(this.Watch.IsWatched(this.player));
    }

    [Fact]
    public void Writing_stops_for_the_day_at_the_size_cap()
    {
        using (var file = File.Create(Path.Combine(this.directory, CastLogFiles.FileName(this.now))))
            file.SetLength(CastLogFiles.MaxBytesPerDay);

        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", true);
        this.Watch.Flush();
        Assert.Empty(this.lines);

        this.now = this.now.AddDays(1);
        this.Watch.Record(this.player, new CastOrigin(56, 2, 2, 0), 1, "self", true);
        this.Watch.Flush();
        Assert.Single(this.lines);
    }

    [Fact]
    public void Only_expired_cast_logs_are_deleted()
    {
        string[] keep = ["casts-2026-12-12.log", "2026-01-01.log", "casts-notes.log"];
        foreach (string name in keep.Append("casts-2026-12-11.log"))
            File.WriteAllText(Path.Combine(this.directory, name), "");

        this.Watch.Update();

        Assert.Equal(keep.Order(), Directory.GetFiles(this.directory).Select(f => Path.GetFileName(f)!).Order());
    }

    [Fact]
    public void Shipped_config_sends_casts_only_to_their_own_file()
    {
        using var factory = new NLog.LogFactory();
        factory.Setup().LoadConfigurationFromFile(Path.Combine(AppContext.BaseDirectory, "NLog.config"));
        factory.Configuration!.Variables["datadir"] = this.directory;

        factory.GetLogger("CastWatch").Info("a cast");
        factory.Flush();
        factory.Shutdown();

        string path = Assert.Single(Directory.GetFiles(this.directory));
        Assert.Matches(@"^casts-\d{4}-\d\d-\d\d\.log$", Path.GetFileName(path));
        Assert.Equal("a cast", File.ReadAllText(path).Trim());
    }
}
