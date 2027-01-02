using System.Text;

namespace Goose.Events
{
    /**
     * MoveEvent, event for "M" + 1-4 packet
     *
     * Called when someone moves
     * Packet format: MDirection
     * Direction being a number 1-4 corresponding to 1,2,3,4 = up,right,down,left
     *
     * Server responds: MOCLoginID,X,Y
     * Server sends the response to everyone in the area excluding the player who generated it
     *
     */
    class MoveEvent : Event
    {
        public override void Ready(GameWorld world)
        {
            bool watched = this.Player.State == Player.States.Ready && world.CastWatch.IsWatched(this.Player);
            this.Move(world);
            if (watched) world.CastWatch.RecordStep(this.Player);
        }

        // Sent before the client saw our correction, which undoes the step on its screen but keeps the facing.
        private void IgnoreStep(GameWorld world, Direction direction)
        {
            if (this.Player.Buffs.Any(b => b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun))
                world.Send(this.Player, P.ChangeHeading(this.Player));
            else
                this.Player.Facing = direction;
        }

        private void Move(GameWorld world)
        {
            if (this.Player.State == Player.States.Ready && !this.Player.IsDead)
            {
                this.Player.UpdateIdleStatus(world);

                if (((string)this.Data).Length == 1) return; // log bad move event

                int rawDirection = Convert.ToInt32(((string)this.Data)[1].ToString());

                if (rawDirection <= 0 || rawDirection >= 5) return; // log bad move event

                Direction direction = (Direction)rawDirection;

                if (this.Player.UnconfirmedPositions > 0)
                {
                    this.IgnoreStep(world, direction);
                    return;
                }

                foreach (var b in this.Player.Buffs)
                {
                    // can't move when stunned or rooted
                    if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun)
                    {
                        // stunned battletext
                        world.Send(this.Player, P.BattleTextStunned(this.Player));
                        // Fix the clients position and its predicted facing
                        this.Player.SendPosition(world);
                        world.Send(this.Player, P.ChangeHeading(this.Player));
                        return;
                    }
                    else if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Root)
                    {
                        // rooted battletext
                        world.Send(this.Player, P.BattleTextRooted(this.Player));
                        this.Player.Turn(world, direction);
                        // Fix the clients position
                        this.Player.SendPosition(world);
                        return;
                    }
                }

                foreach (var window in this.Player.Windows)
                {
                    if (window.Type == Window.WindowTypes.Vendor)
                    {
                        world.Send(this.Player, P.Notice(NoticeType.Info, "You can't move while with a vendor."));
                        this.Player.Turn(world, direction);
                        this.Player.SendPosition(world);
                        return;
                    }
                }

                /* Speedhack detection */
                if (world.Settings.SpeedhackDetectionEnabled)
                {
                    if (this.Player.MovementRecordingSteps == 0)
                    {
                        this.Player.MovementRecordingStarted = world.TimeNow;
                    }

                    this.Player.MovementRecordingSteps++;

                    if (this.Player.MovementRecordingSteps >= 15)
                    {
                        long diff = world.TimeNow - this.Player.MovementRecordingStarted;
                        double secs = diff / (double)world.TimerFrequency;
                        double rate = (double)this.Player.MovementRecordingSteps / secs;

                        if (rate > 5.0)
                        {
                            Console.WriteLine("SUSPECTED SPEEDHACK: " +
                                this.Player.Name + " 15sq/" + secs + "sec = " + rate);
                        }

                        this.Player.MovementRecordingSteps = 0;
                    }
                }

                // original x/y
                int ox = this.Player.MapX;
                int oy = this.Player.MapY;
                int x = ox;
                int y = oy;

                (x, y) = direction switch
                {
                    Direction.Up => (x, y - 1),
                    Direction.Right => (x + 1, y),
                    Direction.Down => (x, y + 1),
                    Direction.Left => (x - 1, y),
                    _ => (x, y),
                };

                this.Player.Facing = direction;

                if (this.Player.CanMoveTo(x, y))
                {
                    this.Player.MoveTo(world, x, y);

                    // Check if new tile is a warp tile
                    ITile? tile = this.Player.Map.GetTile(x, y);
                    if (tile is not null && tile is WarpTile)
                    {
                        WarpTile warp = (WarpTile)tile;
                        if (warp.WarpMap is not null && warp.WarpMap.PlayerCanJoin(this.Player, world))
                        {
                            this.Player.WarpTo(world, warp.WarpMap, warp.WarpX, warp.WarpY);
                        }
                        else
                        {
                            // Have to move player back
                            this.Player.MoveTo(world, ox, oy);
                            // Fix the clients position
                            this.Player.SendPosition(world);
                        }
                    }
                }
                else
                {
                    // Fix the clients position
                    this.Player.SendPosition(world);
                }
            }
        }
    }
}
