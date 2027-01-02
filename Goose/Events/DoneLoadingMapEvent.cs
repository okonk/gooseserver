using System.Text;

namespace Goose.Events
{
    /**
     * DoneLoadingMapEvent, event for DLM
     *
     * Called in response to SCMMapId,MapVersion,MapName
     * Packet format: DLM
     *
     * Server responds:
     * - SMNMapname - Send Map Name, I'm unsure why it sends it twice or if it's even needed
     * - DSM - Done Sending Map
     * - MWPx,y - Minimap warp position (one per warp tile on the map)
     * - AMB - Map ambience (see MapAmbience.BuildPacket for the wire format)
     * - MKC - See Player.MKCString() for full syntax.
     * This is sent to all players in the range of the player. Including the player himself.
     * - SUCId - Set Your Character (I think) - Tells the client which character is the player
     *
     */
    class DoneLoadingMapEvent : Event
    {
        private static NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public override void Ready(GameWorld world)
        {
            if (this.Player.State == Player.States.LoadingMap)
            {
                Map? map = world.MapHandler.GetMap(this.Player.MapID);
                if (map is null)
                {
                    log.Error("Player {0}: map {1} not found on done-loading-map; disconnecting",
                        this.Player.Name, this.Player.MapID);
                    world.GameServer!.Disconnect(this.Player.Sock);
                    return;
                }

                if (!this.Player.IsGMInvisible)
                {
                    map.PlaceCharacter(this.Player);
                    map.SetCharacter(this.Player, this.Player.MapX, this.Player.MapY);
                }

                this.Player.State = Player.States.Ready;
                this.Player.UnconfirmedPositions = 0;
                world.Send(this.Player, P.DoneSendingMap());
                foreach (var warp in map.GetWarpTiles())
                    world.Send(this.Player, P.MapWarp(warp.X, warp.Y));
                world.Send(this.Player, map.Ambience.BuildPacket(world.TimeNow));
                foreach (var (group, on) in map.LightGroupStates)
                    world.Send(this.Player, P.LightGroup(group, on));
                world.Send(this.Player, P.MakeCharacter(this.Player));
                world.Send(this.Player, P.SeeInvisible(this.Player.CanSeeInvisible));
                world.Send(this.Player, P.SetYourCharacter(this.Player.LoginID));

                string gmstring = P.AdminMode(this.Player.LoginID);
                if (this.Player.Access == Goose.Player.AccessStatus.GameMaster)
                {
                    world.Send(this.Player, gmstring);
                }

                // Notify people in range that someone joined
                // Notify person that joined about people in range
                List<Player> range = map.GetPlayersInRange(this.Player);
                foreach (var player in range)
                {
                    if (!this.Player.IsGMInvisible)
                    {
                        world.Send(player, P.MakeCharacter(this.Player));
                        if (this.Player.HasPrivilege(AccessPrivilege.GMInvisible))
                        {
                            world.Send(player, gmstring);
                        }
                        if (this.Player.Group is not null && player.Group == this.Player.Group)
                        {
                            this.Player.Group.SendBuffSnapshot(player, this.Player, world);
                        }
                    }

                    if (!player.IsGMInvisible)
                    {
                        world.Send(this.Player, P.MakeCharacter(player));
                        if (player.HasPrivilege(AccessPrivilege.GMInvisible))
                        {
                            world.Send(this.Player, P.AdminMode(player.LoginID));
                        }
                    }
                }

                // Must be set before the NPC loop: SendIcon's quest resolution can run
                // scripted requirements that read Player.Map.
                this.Player.Map = map;

                List<NPC> npcrange = map.GetNPCsInRange(this.Player);
                foreach (var npc in npcrange)
                {
                    world.Send(this.Player, P.MakeNPCCharacter(npc));
                    world.QuestHandler.SendIcon(this.Player, npc, world);

                    if (!this.Player.IsGMInvisible)
                        npc.AggroIfInRange(this.Player, world);
                }

                this.Player.Map.AddPlayer(this.Player, world);

                this.Player.AddRegenEvent(world);

                world.Send(this.Player, P.ExpBar(this.Player));
                world.Send(this.Player, P.WeaponSpeed(this.Player));

                this.Player.SendBuffBar(world);

                foreach (var tile in this.Player.Map.Items)
                {
                    world.Send(this.Player, P.MakeObject(tile));
                }

                if (this.Player.Group is not null)
                {
                    this.Player.Group.SendPartyWindow(this.Player, world);
                    foreach (var p in this.Player.Group.Players)
                    {
                        if (p == this.Player) continue;
                        this.Player.Group.SendBuffSnapshotIfVisible(this.Player, p, world);
                    }
                }
            }
        }
    }
}
