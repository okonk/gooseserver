using System.Text;

namespace Goose
{
    /**
     * RankHandler, handles caching of ranks
     *
     *
     */
    public class RankHandler
    {
        public Ranks All { get; set; }
        public Ranks Gold { get; set; }
        public Ranks Playtime { get; set; }
        public Ranks AfkTime { get; set; }
        public Ranks PetExperience { get; set; }
        public Dictionary<string, Ranks> ClassRanks { get; set; }

        public RankHandler()
        {
            this.All = new Ranks(Ranks.RankTypes.All);
            this.Gold = new Ranks(Ranks.RankTypes.Gold);
            this.Playtime = new Ranks(Ranks.RankTypes.Playtime);
            this.AfkTime = new Ranks(Ranks.RankTypes.AfkTime);
            this.PetExperience = new Ranks(Ranks.RankTypes.PetExperience);
            this.ClassRanks = [];
        }

        public void UpdateAll(GameWorld world)
        {
            this.All.Update(world);
            this.Gold.Update(world);
            this.Playtime.Update(world);
            this.AfkTime.Update(world);
            this.PetExperience.Update(world);
            foreach (var rank in this.ClassRanks.Values)
                rank.Update(world);
        }

        public void AddClass(Class @class)
        {
            this.ClassRanks[@class.ClassName.ToLowerInvariant()] = new Ranks(Ranks.RankTypes.Class, @class.ClassID);
        }
    }
}
