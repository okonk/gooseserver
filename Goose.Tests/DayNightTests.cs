using System.Diagnostics;
using Goose.Events;
using Goose.Testing;
using Xunit;

namespace Goose.Tests;

public class DayNightTests : IDisposable
{
    private readonly TestWorldFixture fixture = new();
    private readonly Map map;
    private readonly TestWorldFixture.CapturingPlayer gm;

    public DayNightTests()
    {
        map = fixture.AddBaseMap(1, "Town", 60, 40);
        map.Lighting = LightingConfig.Parse("{\"preset\":\"outside\",\"cycleDuration\":3600}", out _);
        map.Ambience = new MapAmbience(map.Lighting, map.Weather, new Random(1), fixture.World.TimeNow);
        gm = fixture.CommandPlayerOn(map, 5, 5, "Gm");
        gm.Access = Player.AccessStatus.GameMaster;
        map.AddPlayer(gm, fixture.World);
    }

    public void Dispose() => fixture.Dispose();

    private static long Seconds(double s) => (long)(s * Stopwatch.Frequency);

    private void SetHour(double hour)
    {
        map.Ambience.SetTimeOfDay(hour, fixture.World.TimeNow);
        map.OnHourChanged(map.Ambience.WholeHour(fixture.World.TimeNow)!.Value, fixture.World);
    }

    private NPC Spawn(string? activeAt, bool respawn = true, int x = 10, int y = 10)
    {
        var template = fixture.AddNpcTemplate(500 + x, "Goblin" + x);
        var props = activeAt is null ? null : new PropertiesDictionary { ["activeAt"] = activeAt };
        return fixture.SpawnNpc(map, x, y, template, respawn, props);
    }

    [Fact]
    public void Clock_StartsAtNineInTheMorning()
    {
        long now = fixture.World.TimeNow;

        Assert.Equal(9.0, map.Ambience.HourOfDay(now)!.Value, 2);
        Assert.Equal(9, map.Ambience.WholeHour(now));
        Assert.False(map.Ambience.IsNight(now));
    }

    [Theory]
    [InlineData(19.9, false)]
    [InlineData(20.0, true)]
    [InlineData(23.5, true)]
    [InlineData(0.0, true)]
    [InlineData(5.9, true)]
    [InlineData(6.0, false)]
    [InlineData(12.0, false)]
    public void IsNight_RunsFromEightPmToSixAm(double hour, bool night)
    {
        long now = fixture.World.TimeNow;
        map.Ambience.SetTimeOfDay(hour, now);

        Assert.Equal(night, map.Ambience.IsNight(now));
    }

    [Fact]
    public void NoDayCycle_HasNoHourAndIsNeverNight()
    {
        var ambience = new MapAmbience(LightingConfig.None, new WeatherDistribution(), new Random(1), 0);

        Assert.Null(ambience.HourOfDay(0));
        Assert.Null(ambience.WholeHour(0));
        Assert.False(ambience.IsNight(0));
    }

    [Fact]
    public void TicksUntilNextHour_LandsOnTheNextHour()
    {
        long now = fixture.World.TimeNow;
        map.Ambience.SetTimeOfDay(9.5, now);

        long until = map.Ambience.TicksUntilNextHour(now);

        Assert.InRange(until, Seconds(74), Seconds(76));
        Assert.Equal(10, map.Ambience.WholeHour(now + until));
        Assert.Equal(9, map.Ambience.WholeHour(now + until - 1));
    }

    [Fact]
    public void TicksUntilHour_WrapsPastMidnight()
    {
        long now = fixture.World.TimeNow;
        map.Ambience.SetTimeOfDay(22, now);

        Assert.InRange(map.Ambience.TicksUntilHour(20, now), Seconds(22 * 150 - 1), Seconds(22 * 150 + 1));
        Assert.InRange(map.Ambience.TicksUntilHour(6, now), Seconds(8 * 150 - 1), Seconds(8 * 150 + 1));
    }

    [Fact]
    public void NightNpc_WaitsForNightThenWithdrawsAtDawn()
    {
        NPC npc = Spawn("night");

        Assert.Equal(NPC.States.Dead, npc.State);
        Assert.True(npc.AwaitingActiveTime);

        SetHour(20);
        Assert.Equal(NPC.States.Alive, npc.State);
        Assert.Same(npc, map.GetCharacterAt(10, 10));

        SetHour(6);
        Assert.Equal(NPC.States.Dead, npc.State);
        Assert.Null(map.GetCharacterAt(10, 10));
        Assert.Contains(npc, map.NPCs);
        Assert.Contains(gm.Sent, s => s.StartsWith(P.EraseCharacter(npc.LoginID)));

        SetHour(21);
        Assert.Equal(NPC.States.Alive, npc.State);
    }

    [Fact]
    public void DayNpc_WithdrawsAtNight()
    {
        NPC npc = Spawn("day");
        Assert.Equal(NPC.States.Alive, npc.State);

        SetHour(23);

        Assert.Equal(NPC.States.Dead, npc.State);
        Assert.True(npc.AwaitingActiveTime);
    }

    [Fact]
    public void NonRespawningNightNpc_IsRemovedAtDawn()
    {
        SetHour(22);
        NPC npc = Spawn("night", respawn: false);
        Assert.Equal(NPC.States.Alive, npc.State);

        SetHour(7);

        Assert.DoesNotContain(npc, map.NPCs);
    }

    [Fact]
    public void RespawnDuringTheDay_WaitsForNight()
    {
        SetHour(22);
        NPC npc = Spawn("night");
        npc.Withdraw(fixture.World);
        SetHour(10);

        new NPCSpawnEvent { NPC = npc }.Ready(fixture.World);

        Assert.Equal(NPC.States.Dead, npc.State);
        Assert.True(npc.AwaitingActiveTime);
    }

    [Fact]
    public void HourTick_DoesNotSpawnANightNpcStillOnItsRespawnTimer()
    {
        SetHour(22);
        NPC npc = Spawn("night");
        npc.Attacked(gm, 1_000_000, fixture.World);
        Assert.Equal(NPC.States.Dead, npc.State);
        Assert.False(npc.AwaitingActiveTime);

        SetHour(23);

        Assert.Equal(NPC.States.Dead, npc.State);
    }

    [Fact]
    public void ActiveAt_IsIgnoredOnAMapWithoutADayCycle()
    {
        var indoors = fixture.AddBaseMap(2, "Cellar");
        var template = fixture.AddNpcTemplate(600, "Rat");

        NPC npc = fixture.SpawnNpc(indoors, 3, 3, template, true, new PropertiesDictionary { ["activeAt"] = "night" });

        Assert.Equal(NPC.States.Alive, npc.State);
    }

    [Fact]
    public void UnknownActiveAt_MeansAlways()
    {
        NPC npc = Spawn("dusk");

        Assert.Equal(NPC.ActiveTimes.Always, npc.ActiveAt);
        Assert.Equal(NPC.States.Alive, npc.State);
    }

    [Fact]
    public void TemplateActiveAt_AppliesToItsSpawns()
    {
        var template = fixture.AddNpcTemplate(700, "Ice Wraith", t => t.Properties = new PropertiesDictionary { ["activeAt"] = "night" });

        NPC npc = fixture.SpawnNpc(map, 12, 12, template, true);

        Assert.Equal(NPC.ActiveTimes.Night, npc.ActiveAt);
        Assert.Equal(NPC.States.Dead, npc.State);
    }

    [Fact]
    public void Settime_RunsTheHourHooks()
    {
        map.Script = fixture.CompileMapScript("""
            using Goose;
            using Goose.Scripting;
            public class Clock : BaseMapScript
            {
                public override void OnHourChanged(Map map, int hour, GameWorld world) => map.ScriptParams = hour.ToString();
            }
            return typeof(Clock);
            """, "Clock.csx");
        NPC npc = Spawn("night");

        Assert.True(fixture.RunCommand(gm, "/settime 20"));

        Assert.Equal("20", map.ScriptParams);
        Assert.Equal(NPC.States.Alive, npc.State);
        Assert.NotNull(map.Ambience.PendingHour);
    }

    [Fact]
    public void HourTickEvent_RunsTheHookAndReschedules()
    {
        map.Script = fixture.CompileMapScript("""
            using Goose;
            using Goose.Scripting;
            public class Clock : BaseMapScript
            {
                public override void OnHourChanged(Map map, int hour, GameWorld world) => map.ScriptParams = hour.ToString();
            }
            return typeof(Clock);
            """, "Clock2.csx");
        map.Ambience.SetTimeOfDay(19.5, fixture.World.TimeNow - Seconds(75));
        map.Ambience.ScheduleHourTick(map, fixture.World);
        var first = map.Ambience.PendingHour!;

        first.Ready(fixture.World);

        Assert.Equal("20", map.ScriptParams);
        Assert.Same(first, map.Ambience.PendingHour);
        Assert.InRange(first.Ticks - fixture.World.TimeNow, Seconds(140), Seconds(150));
    }
}
