using System.Text.Json;
using Goose.Testing;

namespace Goose.IntegrationTests;

public class AdventCalendarScriptTests
{
    private const int CalendarId = 900;
    private const int HatId = 901;
    private const int CookieId = 902;

    private static (TestWorldFixture Fixture, TestWorldFixture.CapturingPlayer Player, Item Calendar) Setup()
    {
        var fixture = new TestWorldFixture();
        var map = fixture.AddBaseMap(1, "Town", width: 100, height: 100);
        var player = fixture.CommandPlayerOn(map, 5, 5);
        map.AddPlayer(player, fixture.World);

        var template = fixture.AddBaseItemTemplate(CalendarId, "Advent Calendar", ItemTemplate.UseTypes.OneTime);
        var shipped = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ItemScripts", "AdventCalendar.csx"));
        template.Script = fixture.CompileItemScript(shipped, "AdventCalendar.csx");
        fixture.AddBaseItemTemplate(HatId, "Santa Hat", ItemTemplate.UseTypes.Armor);
        fixture.AddBaseItemTemplate(CookieId, "Christmas Cookies", ItemTemplate.UseTypes.OneTime, t => t.StackSize = 999);

        var calendar = new Item();
        calendar.LoadFromTemplate(template);
        fixture.World.ItemHandler.AddAndAssignId(calendar, fixture.World);
        player.Inventory.AddItem(calendar, 1, fixture.World);

        return (fixture, player, calendar);
    }

    private static void WriteConfig(TestWorldFixture fixture, DateTime nowUtc)
    {
        var dir = Path.Combine(fixture.DataDirectory, "Scripts", "Global", "Christmas");
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "advent.json"), JsonSerializer.Serialize(new
        {
            year = 2026,
            utcOffsetHours = -5,
            nowUtc,
            days = new Dictionary<string, object[]>
            {
                ["1"] = [new { item = HatId }],
                ["2"] = [new { item = CookieId, count = 10 }],
                ["3"] = [new { item = HatId }, new { item = CookieId, count = 5 }],
            },
        }));
    }

    private static long CountOf(Player player, int templateId) =>
        player.Inventory.GetInventorySlots().Where(s => s?.Item.TemplateID == templateId).Sum(s => s!.Stack);

    [Fact]
    public void Opening_todays_door_gives_the_gift_and_keeps_the_calendar()
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(2026, 12, 2, 17, 0, 0, DateTimeKind.Utc));

        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(10, CountOf(player, CookieId));
        Assert.Same(calendar, player.Inventory.GetSlot(1)!.Item);
        Assert.Contains(player.Sent, s => s.Contains(P.ServerMessage("You open door 2 and find 10 Christmas Cookies!")));
        Assert.Equal("A Advent Calendar Last door opened: 2.", calendar.Description);
        Assert.Contains(player.Sent, s => s.Contains(P.InventorySlot(calendar, fixture.World, 1, 1)));
    }

    [Fact]
    public void A_door_can_only_be_opened_once()
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(2026, 12, 2, 17, 0, 0, DateTimeKind.Utc));

        player.Inventory.UseConsumable(calendar, fixture.World);
        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(10, CountOf(player, CookieId));
        Assert.Contains(player.Sent, s => s.Contains(P.ServerMessage("You've already opened today's door. Come back tomorrow!")));
    }

    [Fact]
    public void The_day_rolls_over_at_midnight_eastern_time()
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(2026, 12, 2, 4, 59, 0, DateTimeKind.Utc));

        player.Inventory.UseConsumable(calendar, fixture.World);
        WriteConfig(fixture, new DateTime(2026, 12, 2, 5, 0, 0, DateTimeKind.Utc));
        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(1, CountOf(player, HatId));
        Assert.Equal(10, CountOf(player, CookieId));
    }

    [Fact]
    public void A_missed_day_is_not_given_later()
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc));

        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(1, CountOf(player, HatId));
        Assert.Equal(5, CountOf(player, CookieId));
    }

    [Fact]
    public void A_full_inventory_keeps_the_door_closed_for_later_that_day()
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(2026, 12, 3, 17, 0, 0, DateTimeKind.Utc));
        var filler = fixture.AddBaseItemTemplate(903, "Rock", ItemTemplate.UseTypes.NoUse);
        for (int i = 0; i < fixture.Settings.InventorySize - 2; i++)
        {
            var rock = new Item();
            rock.LoadFromTemplate(filler);
            fixture.World.ItemHandler.AddAndAssignId(rock, fixture.World);
            player.Inventory.AddItem(rock, 1, fixture.World);
        }

        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(0, CountOf(player, HatId));
        Assert.Contains(player.Sent, s => s.Contains(P.ServerMessage("You need 2 free inventory slots to open today's door.")));

        player.Inventory.RemoveItem(player.Inventory.GetSlot(29)!.Item, 1, fixture.World);
        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(1, CountOf(player, HatId));
        Assert.Equal(5, CountOf(player, CookieId));
    }

    [Theory]
    [InlineData(2026, 11, 30, "The first door opens on the 1st of December.")]
    [InlineData(2026, 12, 26, "Every door has been opened. Merry Christmas!")]
    [InlineData(2027, 1, 2, "Every door has been opened. Merry Christmas!")]
    public void Outside_the_calendar_nothing_is_given(int year, int month, int day, string message)
    {
        var (fixture, player, calendar) = Setup();
        using var _ = fixture;
        WriteConfig(fixture, new DateTime(year, month, day, 17, 0, 0, DateTimeKind.Utc));

        player.Inventory.UseConsumable(calendar, fixture.World);

        Assert.Equal(0, CountOf(player, HatId) + CountOf(player, CookieId));
        Assert.Contains(player.Sent, s => s.Contains(P.ServerMessage(message)));
    }

    [Fact]
    public void The_shipped_config_has_a_gift_behind_all_25_doors()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "ItemScripts", "advent.json")),
            new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var days = doc.RootElement.GetProperty("days");

        Assert.Equal(Enumerable.Range(1, 25).Select(d => d.ToString()), days.EnumerateObject().Select(p => p.Name));
        Assert.Equal(JsonValueKind.Null, doc.RootElement.GetProperty("nowUtc").ValueKind);
        foreach (var day in days.EnumerateObject())
            Assert.All(day.Value.EnumerateArray(), g => Assert.True(g.GetProperty("item").GetInt32() > 0));
    }
}
