using System.Text;

namespace Goose.Events
{
    /**
     * EmoteEvent
     *
     * Format: EMOTanimId,sheetNum
     *
     * animId is 1080-1091, sheetNum 8-10
     *
     */
    public class EmoteEvent : Event
    {
        public override void Ready(GameWorld world)
        {
            if (this.Player.State == Player.States.Ready && !this.Player.IsDead)
            {
                string data = ((string)this.Data).Substring(4);
                if (data.Length <= 0) return;

                string? packet = P.Emote(this.Player, data);
                if (packet is null) return;

                world.Send(this.Player, packet);
                foreach (var player in this.Player.Map.GetPlayersInRange(this.Player))
                {
                    world.SendCharacterPacket(player, this.Player, packet);
                }
            }
        }
    }
}
