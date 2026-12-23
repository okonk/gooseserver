namespace Goose.Commands
{
    [Command("/rank", Section = "General", Help = "Show rank lists for all, gold, playtime, afk, pets, or a specific class.")]
    public sealed class RankCommand : BaseCommand
    {
        private const string Usage = "Usage: /rank [all, gold, playtime, afk, pets, <classname>]";

        public void Execute(CommandContext ctx, string? arg = null)
        {
            var world = ctx.World;

            if (arg is null)
            {
                world.Send(ctx.Player, P.ServerMessage(Usage));
                return;
            }

            var argumentLower = arg.ToLowerInvariant();
            (string title, Ranks? ranks) = argumentLower switch
            {
                "all" => ("All Ranks", world.RankHandler.All),
                "gold" => ("Gold Ranks", world.RankHandler.Gold),
                "playtime" => ("Playtime Ranks", world.RankHandler.Playtime),
                "afk" => ("AFK Time Ranks", world.RankHandler.AfkTime),
                "pets" => ("Pet Experience Ranks", world.RankHandler.PetExperience),
                _ => ($"{System.Globalization.CultureInfo.InvariantCulture.TextInfo.ToTitleCase(argumentLower)} Ranks",
                    world.RankHandler.ClassRanks.GetValueOrDefault(argumentLower)),
            };

            if (ranks is null)
            {
                world.Send(ctx.Player, P.ServerMessage(Usage));
                return;
            }

            var window = new Window
            {
                Type = Window.WindowTypes.Rank,
                Title = title,
                Buttons = "0,0,0,0,0",
                Data = ranks,
            };

            ctx.Player.Windows.Add(window);
            window.Create(ctx.Player, world);
        }
    }
}
