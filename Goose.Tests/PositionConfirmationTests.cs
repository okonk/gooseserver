using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Events;
using Goose.Testing;
using Xunit;

namespace Goose.Tests;

public class PositionConfirmationTests
{
    private static TestWorldFixture.CapturingPlayer PlayerAt(TestWorldFixture fixture) =>
        fixture.CommandPlayerOn(fixture.AddBaseMap(1, "Town", 20, 20), 5, 10);

    private static int Corrections(TestWorldFixture.CapturingPlayer player) =>
        player.Sent.Count(s => s.StartsWith("SUP"));

    [Fact]
    public void Steps_sent_before_a_refresh_is_confirmed_are_ignored()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);

        fixture.RunCommand(player, "RPU");
        fixture.RunCommand(player, "M1");
        Assert.Equal((5, 10), (player.MapX, player.MapY));
        Assert.Equal(Direction.Up, player.Facing);
        Assert.Equal(1, Corrections(player));

        fixture.RunCommand(player, "SUP");
        fixture.RunCommand(player, "M1");
        Assert.Equal((5, 9), (player.MapX, player.MapY));
    }

    [Fact]
    public void Two_refreshes_need_two_confirmations()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);

        fixture.RunCommand(player, "RPU");
        fixture.RunCommand(player, "/refresh");
        fixture.RunCommand(player, "SUP");
        fixture.RunCommand(player, "M1");
        Assert.Equal(10, player.MapY);

        fixture.RunCommand(player, "SUP");
        fixture.RunCommand(player, "M1");
        Assert.Equal(9, player.MapY);
    }

    [Fact]
    public void A_blocked_step_ignores_the_steps_already_on_their_way()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);
        player.Map.SetTile(5, 9, new BlockedTile());

        fixture.RunCommand(player, "M1");
        fixture.RunCommand(player, "M2");

        Assert.Equal((5, 10), (player.MapX, player.MapY));
        Assert.Equal(1, Corrections(player));
    }

    [Fact]
    public void A_warp_within_the_map_ignores_steps_until_confirmed()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);

        player.WarpTo(fixture.World, player.Map, 12, 12);
        fixture.RunCommand(player, "M1");
        Assert.Equal((12, 12), (player.MapX, player.MapY));

        fixture.RunCommand(player, "SUP");
        fixture.RunCommand(player, "M1");
        Assert.Equal((12, 11), (player.MapX, player.MapY));
    }

    [Fact]
    public void An_ignored_step_while_stunned_corrects_the_clients_heading()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);
        player.Facing = Direction.Down;
        player.Buffs.Add(new Buff
        {
            Caster = player, Target = player,
            SpellEffect = new SpellEffect { EffectType = SpellEffect.EffectTypes.Stun, Duration = 1000 },
        });
        fixture.RunCommand(player, "RPU");
        player.Sent.Clear();

        fixture.RunCommand(player, "M1");

        Assert.Equal(Direction.Down, player.Facing);
        Assert.Contains(P.ChangeHeading(player) + "\x01", player.Sent);
        Assert.Equal(0, Corrections(player));
    }

    [Fact]
    public void Loading_a_map_forgets_unconfirmed_positions()
    {
        using var fixture = new TestWorldFixture();
        var player = PlayerAt(fixture);
        var other = fixture.AddBaseMap(2, "Arena", 20, 20);

        fixture.RunCommand(player, "RPU");
        player.WarpTo(fixture.World, other, 3, 3);
        fixture.RunCommand(player, "DLM");
        fixture.RunCommand(player, "M3");

        Assert.Equal((3, 4), (player.MapX, player.MapY));
    }

    private static int TimesOutOfSync(bool ignoreUnconfirmedSteps)
    {
        // One tick is 16 ms: a 480 ms ping and the default 320 ms step.
        const int oneWay = 15, stepTime = 20, walks = 200;
        var random = new Random(1);
        int outOfSync = 0;

        for (int walk = 0; walk < walks; walk++)
        {
            using var fixture = new TestWorldFixture();
            var player = PlayerAt(fixture);
            for (int i = 0; i < 25; i++)
            {
                var (bx, by) = (random.Next(1, 21), random.Next(1, 21));
                if ((bx, by) != (5, 10)) player.Map.SetTile(bx, by, new BlockedTile());
            }

            var toServer = new Queue<(int At, string Packet)>();
            var toClient = new Queue<(int At, string Packet)>();
            var (x, y) = (5, 10);

            for (int now = 0; now < 1000; now++)
            {
                while (toServer.TryPeek(out var up) && up.At <= now)
                {
                    toServer.Dequeue();
                    player.Sent.Clear();
                    if (!ignoreUnconfirmedSteps) player.UnconfirmedPositions = 0;
                    fixture.RunCommand(player, up.Packet);
                    foreach (var sent in player.Sent.Where(s => s.StartsWith("SUP")))
                        toClient.Enqueue((now + oneWay, sent));
                }

                while (toClient.TryPeek(out var down) && down.At <= now)
                {
                    toClient.Dequeue();
                    var tile = down.Packet[3..].TrimEnd('\x01').Split(',');
                    (x, y) = (int.Parse(tile[0]), int.Parse(tile[1]));
                    toServer.Enqueue((now + oneWay, "SUP"));
                }

                if (now >= 800) continue;
                if (random.Next(60) == 0) toServer.Enqueue((now + oneWay, "RPU"));
                if (now % stepTime != 0) continue;

                int direction = random.Next(1, 5);
                toServer.Enqueue((now + oneWay, "M" + direction));
                (x, y) = direction switch
                {
                    1 => (x, y - 1),
                    2 => (x + 1, y),
                    3 => (x, y + 1),
                    _ => (x - 1, y),
                };
            }

            if ((x, y) != (player.MapX, player.MapY)) outOfSync++;
        }

        return outOfSync;
    }

    [Fact]
    public void A_laggy_client_that_confirms_always_ends_up_where_the_server_has_it()
    {
        Assert.Equal(0, TimesOutOfSync(ignoreUnconfirmedSteps: true));
        Assert.NotEqual(0, TimesOutOfSync(ignoreUnconfirmedSteps: false));
    }
}
