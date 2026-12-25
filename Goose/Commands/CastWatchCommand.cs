namespace Goose.Commands
{
    [Command("/castwatch", AccessPrivilege.ViewLogs, Section = "GM", Help = "Toggle cast logging for a player, or list watched players.")]
    public sealed class CastWatchCommand : BaseCommand
    {
        private static readonly NLog.Logger log = NLog.LogManager.GetCurrentClassLogger();

        public void Execute(CommandContext ctx, string? name = null)
        {
            var world = ctx.World;

            if (name is null)
            {
                var names = world.CastWatch.Watched
                    .Select(id => world.PlayerHandler.GetPlayerName(id) ?? "#" + id)
                    .ToList();
                ctx.Send(names.Count == 0 ? "Not watching any casts." : "Watching casts: " + string.Join(", ", names));
                return;
            }

            if (name.StartsWith('#') && int.TryParse(name.AsSpan(1), out int id) && world.CastWatch.Watched.Contains(id))
            {
                world.CastWatch.Toggle(id);
                log.Info("{0} stopped cast watch on {1}", ctx.Player.Name, name);
                ctx.Send("Stopped watching casts by " + name + ".");
                return;
            }

            Player? player = world.PlayerHandler.GetPlayerFromData(name);
            if (player is null)
            {
                ctx.Send("Couldn't find player " + name + ".");
                return;
            }

            bool watching = world.CastWatch.Toggle(player);
            log.Info("{0} {1} cast watch on {2}", ctx.Player.Name, watching ? "started" : "stopped", player.Name);
            ctx.Send((watching ? "Now watching casts by " : "Stopped watching casts by ") + player.Name + ".");
        }
    }
}
