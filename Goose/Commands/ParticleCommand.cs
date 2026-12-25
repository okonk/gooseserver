using System.Globalization;

namespace Goose.Commands
{
    [Command("/particle", AccessPrivilege.ManageParticles, Section = "GM",
        Help = "Give yourself or a tile on your map a scripted particle effect.",
        Usage = "<name> [seconds] | off <name> | tile <x> <y> <name> [seconds] | tile <x> <y> off <name>")]
    public sealed class ParticleCommand : BaseCommand
    {
        public void Execute(CommandContext ctx, string[] args)
        {
            if (args.Length == 0 || args[0].Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length != 2)
                {
                    ctx.Send(ctx.Usage);
                    return;
                }

                if (!ParticleName.IsValid(args[1]))
                {
                    ctx.Send("Invalid particle name or tile.");
                    return;
                }

                var removed = ctx.Player.RemoveParticle(args[1], ctx.World);
                ctx.Send(removed ? "Removed particle " + args[1] + "." : "Particle " + args[1] + " is not active.");
                return;
            }

            if (args[0].Equals("tile", StringComparison.OrdinalIgnoreCase))
            {
                this.Tile(ctx, args);
                return;
            }

            if (args.Length is > 2)
            {
                ctx.Send(ctx.Usage);
                return;
            }

            double? seconds = null;
            if (args.Length == 2 && !TryParseSeconds(args[1], out seconds))
            {
                ctx.Send(ctx.Usage);
                return;
            }

            var set = ctx.Player.SetParticle(args[0], ctx.World, seconds);
            ctx.Send(set ? "Particle " + args[0] + " is active." : "Invalid particle name or tile.");
        }

        private void Tile(CommandContext ctx, string[] args)
        {
            if (args.Length is not (4 or 5))
            {
                ctx.Send(ctx.Usage);
                return;
            }

            if (!int.TryParse(args[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var x) ||
                !int.TryParse(args[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var y))
            {
                ctx.Send(ctx.Usage);
                return;
            }

            var map = ctx.Player.Map;

            if (args[3].Equals("off", StringComparison.OrdinalIgnoreCase))
            {
                if (args.Length != 5)
                {
                    ctx.Send(ctx.Usage);
                    return;
                }

                if (x < 1 || x > map.Width || y < 1 || y > map.Height || !ParticleName.IsValid(args[4]))
                {
                    ctx.Send("Invalid particle name or tile.");
                    return;
                }

                var removed = map.TileParticles.Remove(x, y, args[4], ctx.World);
                ctx.Send(removed ? "Removed " + args[4] + " from tile " + x + "," + y + "." : "Tile " + x + "," + y + " has no active " + args[4] + ".");
                return;
            }

            double? seconds = null;
            if (args.Length == 5 && !TryParseSeconds(args[4], out seconds))
            {
                ctx.Send(ctx.Usage);
                return;
            }

            var set = map.TileParticles.Set(x, y, args[3], ctx.World, seconds);
            ctx.Send(set ? "Set " + args[3] + " on tile " + x + "," + y + "." : "Invalid particle name or tile.");
        }

        // Invariant culture, no thousands separators: tokens are wire input, not locale-formatted.
        private static bool TryParseSeconds(string token, out double? seconds)
        {
            const NumberStyles numeric = NumberStyles.Float & ~NumberStyles.AllowThousands;

            if (double.TryParse(token, numeric, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value > 0)
            {
                seconds = value;
                return true;
            }

            seconds = null;
            return false;
        }
    }
}
