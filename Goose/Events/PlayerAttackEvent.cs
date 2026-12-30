using System.Text;

namespace Goose.Events
{
    /**
     * PlayerAttackEvent, event for "ATT" packet
     *
     * Packet syntax: ATT
     *
     */
    class PlayerAttackEvent : Event
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public override void Ready(GameWorld world)
        {
            if (this.Player.State == Player.States.Ready && world.CastWatch.IsWatched(this.Player))
                world.CastWatch.RecordSwing(this.Player);

            if (this.Player.State == Player.States.Ready && !this.Player.IsDead)
            {
                this.Player.UpdateIdleStatus(world);

                foreach (var b in this.Player.Buffs)
                {
                    // can't attack when stunned
                    if (b.SpellEffect.EffectType == SpellEffect.EffectTypes.Stun)
                    {
                        world.Send(this.Player, P.BattleTextStunned(this.Player));
                        return;
                    }
                }
                foreach (var window in this.Player.Windows)
                {
                    if (window.Type == Window.WindowTypes.Vendor)
                    {
                        world.Send(this.Player, P.Notice(NoticeType.Info, "You can't attack while with a vendor."));
                        return;
                    }
                }

                if (this.Player.IsMounted(world))
                    return;

                long delay = (long)((this.Player.WeaponDelay / 10.0 * (1 - Math.Min(0.95, this.Player.MaxStats.Haste)) * 0.85) *
                    world.TimerFrequency);
                long now = world.TimeNow;

                if (now - this.Player.LastAttack >= delay)
                {
                    // a swing reveals even when it hits nothing
                    this.Player.BreakInvisibility(world);

                    var weaponSlot = this.Player.Inventory.GetEquippedSlot(Inventory.EquipSlots.Weapon);
                    if (weaponSlot?.Item is not null)
                    {
                        try
                        {
                            weaponSlot.Item.Script?.Object.OnMeleeEvent(this.Player, weaponSlot.Item, world);
                        }
                        catch (Exception e)
                        {
                            log.Error(e, "Item OnMeleeEvent {0} ({1}) player {2} ({3}) Exception",
                                weaponSlot.Item.Name, weaponSlot.Item.TemplateID, this.Player.Name, this.Player.LoginID);
                        }
                    }

                    List<Player> range = this.Player.Map.GetPlayersInRange(this.Player);
                    string packet = P.Attack(this.Player);
                    foreach (var player in range)
                    {
                        world.SendCharacterPacket(player, this.Player, packet);
                    }

                    this.Player.LastAttack = now;

                    int x = this.Player.MapX;
                    int y = this.Player.MapY;

                    // check tile 1 square in front of player
                    (x, y) = this.Player.Facing switch
                    {
                        Direction.Up => (x, y - 1),
                        Direction.Right => (x + 1, y),
                        Direction.Down => (x, y + 1),
                        Direction.Left => (x - 1, y),
                        _ => (x, y),
                    };

                    ICharacter? character = this.Player.Map.GetCharacterAt(x, y);
                    if (character is not null) this.Player.Attack(character, world);
                }
            }
        }
    }
}
