using System.Text;

namespace Goose
{
    /**
     * Group, holds group related information
     *
     */
    public class Group
    {
        public List<Player> Players { get; set; }

        /**
         * Constructor
         */
        public Group()
        {
            this.Players = [];
        }

        /**
         * AddPlayer, adds player to group
         *
         * Updates everyone about new member
         *
         */
        public void AddPlayer(Player player, GameWorld world, Player adder)
        {
            if (this.Players.Contains(player)) return;

            string packet = P.Notice(NoticeType.Info, player.Name + " has joined your group. (" + adder.Name + ")");
            foreach (var p in this.Players)
            {
                if (p.State != Player.States.Ready) continue;

                if (Map.CanSeeCharacter(p, player) && Map.CanSeeCharacter(p, adder))
                    world.Send(p, packet);
            }
            world.Send(player, P.Notice(NoticeType.Info, "You have joined a group."));

            player.Group = this;
            this.Players.Add(player);

            foreach (var p in this.Players)
            {
                this.SendPartyWindow(p, world);
            }

            foreach (var p in this.Players)
            {
                if (p == player) continue;
                this.SendBuffSnapshotIfVisible(p, player, world);
                this.SendBuffSnapshotIfVisible(player, p, world);
            }
        }

        /**
          * RemovePlayer, removes player from group
          *
          * Updates everyone about member leaving
          *
          */
        public void RemovePlayer(Player player, GameWorld world, bool kicked, Player kicker)
        {
            if (!this.Players.Contains(player)) return;

            player.Group = null;
            this.Players.Remove(player);
            this.SendPartyWindow(player, world);

            string packet;
            if (kicked) { packet = P.Notice(NoticeType.Info, player.Name + " was kicked from your group. (" + kicker.Name + ")"); }
            else { packet = P.Notice(NoticeType.Info, player.Name + " has left your group."); }

            foreach (var p in this.Players)
            {
                if (p.State != Player.States.Ready) continue;

                if (Map.CanSeeCharacter(p, player) && (!kicked || Map.CanSeeCharacter(p, kicker)))
                    world.Send(p, packet);
                this.SendPartyWindow(p, world);
            }

            if (kicked)
            {
                if (Map.CanSeeCharacter(player, kicker))
                    world.Send(player, P.Notice(NoticeType.Info, kicker.Name + " kicked you from the group."));
                else
                    world.Send(player, P.Notice(NoticeType.Info, "You were kicked from your group."));
            }
            else { world.Send(player, P.Notice(NoticeType.Info, "You have left the group.")); }

            if (this.Players.Count == 1)
            {
                this.Players[0].Group = null;
                world.Send(this.Players[0], P.Notice(NoticeType.Info, "Your group has been disbanded."));
            }
        }

        /**
         * SendPartyWindow, sends party window to player
         *
         */
        public void SendPartyWindow(Player player, GameWorld world)
        {
            int i = 1;
            // send players in party window if player is in party
            if (this.Players.Contains(player))
            {
                foreach (var p in this.Players)
                {
                    // Can only display PartyWindowMax players in list
                    if (i > world.Settings.PartyWindowMax) return;
                    if (p == player) continue;

                    if (!Map.CanSeeCharacter(player, p))
                    {
                        world.Send(player, P.GroupUpdate(null, i));
                        i++;
                        continue;
                    }

                    world.Send(player, P.GroupUpdate(p, i));

                    i++;
                }
            }
            // blank out the rest of the party window
            while (i <= world.Settings.PartyWindowMax)
            {
                world.Send(player, P.GroupUpdate(null, i));
                i++;
            }
        }

        public void SendBuffSnapshotIfVisible(Player viewer, Player target, GameWorld world)
        {
            if (viewer.Group != this || target.Group != this) return;
            if (viewer.State != Player.States.Ready || target.State != Player.States.Ready) return;
            if (viewer.Map is null || target.Map is null) return;
            if (!Map.InRange(viewer, target)) return;
            if (!Map.CanSeeCharacter(viewer, target)) return;

            this.SendBuffSnapshot(viewer, target, world);
        }

        public void SendBuffSnapshot(Player viewer, Player target, GameWorld world)
        {
            if (!Map.CanSeeCharacter(viewer, target)) return;

            world.Send(viewer, P.PartyBuffClear(target));

            foreach (var buff in target.Buffs)
            {
                if (buff.ItemBuff) continue;

                var (remainingMs, totalMs) = buff.GetDurations(world);
                world.Send(viewer, P.PartyBuff(target, buff, remainingMs, totalMs));
            }
        }

        public IEnumerable<Player> GetBuffDeltaRecipients(Player target)
        {
            // Map is null while the target is mid-warp (WarpTo sets it before the load completes).
            if (target.Map is null) yield break;

            foreach (var p in this.Players)
            {
                if (p == target || p.State != Player.States.Ready) continue;
                if (!Map.InRange(p, target)) continue;
                if (!Map.CanSeeCharacter(p, target)) continue;

                yield return p;
            }
        }

        public void SendBuffAdded(Player target, Buff buff, GameWorld world)
        {
            var (remainingMs, totalMs) = buff.GetDurations(world);
            foreach (var p in this.GetBuffDeltaRecipients(target))
            {
                world.Send(p, P.PartyBuff(target, buff, remainingMs, totalMs));
            }
        }

        public void SendBuffRemoved(Player target, int effectId, GameWorld world)
        {
            foreach (var p in this.GetBuffDeltaRecipients(target))
            {
                world.Send(p, P.PartyBuffRemove(target, effectId));
            }
        }

        public void SendBuffReplaced(Player target, int oldEffectId, Buff newBuff, GameWorld world)
        {
            var (remainingMs, totalMs) = newBuff.GetDurations(world);
            foreach (var p in this.GetBuffDeltaRecipients(target))
            {
                world.Send(p, P.PartyBuffRemove(target, oldEffectId));
                world.Send(p, P.PartyBuff(target, newBuff, remainingMs, totalMs));
            }
        }

        /**
         * Chat, player talked in group chat
         *
         */
        public void Chat(Player player, string message, GameWorld world)
        {
            string packet = P.GroupMessage("[group] " + player.Name + ": " + message);
            string filteredpacket = P.GroupMessage("[group] " + player.Name + ": ");
            bool filtered = false;

            foreach (var p in this.Players)
            {
                if (p.ChatFilterEnabled)
                {
                    if (!filtered)
                    {
                        filteredpacket += world.ChatFilter.Filter(message);
                        filtered = true;
                    }
                    world.Send(p, filteredpacket);
                }
                else
                {
                    world.Send(p, packet);
                }
            }
        }

        /**
         * ItemPickup, player picked up an item
         *
         */
        public void ItemPickup(Player player, ItemSlot itemslot, GameWorld world)
        {
            string packet = P.Notice(NoticeType.Info, player.Name + " picked up " + itemslot.Item.Name + " (" + itemslot.Stack + ").");
            foreach (var p in this.Players)
            {
                if (Map.CanSeeCharacter(p, player)) world.Send(p, packet);
            }
        }

        /**
         * GainExperience, distributes experience to the group
         *
         */
        public List<Player> GainExperience(NPC npc, GameWorld world)
        {
            long exp = npc.Experience;
            double groupexp = exp * Math.Pow(0.91, this.Players.Count-1);

            int highest = 0;
            foreach (var player in this.Players)
            {
                if (player.Level > highest) highest = player.Level;
            }

            List<Player> credited = [];
            foreach (var player in this.Players)
            {
                // no exp too far away
                if (player.Map != npc.Map ||
                    Math.Abs(player.MapX - npc.MapX) > Map.RANGE_X ||
                    Math.Abs(player.MapY - npc.MapY) > Map.RANGE_Y)
                {
                    player.AddExperience(0, world, Player.ExperienceMessage.TooFarAway);
                }
                // no exp since group member is too high
                else if (player.Level + 9 < highest)
                {
                    player.AddExperience(0, world, Player.ExperienceMessage.TooLow);
                }
                else if (npc.Level + 9 < player.Level)
                {
                    player.Killed(npc, world);
                    credited.Add(player);
                    player.AddExperience((long)groupexp / 10, world, Player.ExperienceMessage.TooHigh);
                }
                else
                {
                    player.Killed(npc, world);
                    credited.Add(player);
                    player.AddExperience((long)groupexp, world, Player.ExperienceMessage.Normal);
                }
            }
            return credited;
        }
    }
}
