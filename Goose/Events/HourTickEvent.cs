namespace Goose.Events
{
    public class HourTickEvent : Event
    {
        public override void Ready(GameWorld world)
        {
            Map map = (Map)this.Data;
            MapAmbience amb = map.Ambience;

            if (!ReferenceEquals(amb.PendingHour, this)) return;

            this.Ticks = world.TimeNow + amb.TicksUntilNextHour(world.TimeNow);
            world.EventHandler.AddEvent(this);

            map.OnHourChanged(amb.WholeHour(world.TimeNow)!.Value, world);
        }
    }
}
