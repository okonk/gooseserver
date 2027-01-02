namespace Goose.Events
{
    public class PositionConfirmedEvent : Event
    {
        public override void Ready(GameWorld world)
        {
            if (this.Player.UnconfirmedPositions > 0) this.Player.UnconfirmedPositions--;
        }
    }
}
