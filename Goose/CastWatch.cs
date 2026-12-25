using System.Globalization;

namespace Goose
{
    public class CastWatch
    {
        private const string StateKey = "castwatch.players";
        private const int MaxCombos = 5;

        private readonly GameWorld world;
        private readonly CastLogFiles files;
        private readonly Dictionary<int, Bucket> buckets = new();

        internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        private sealed class Bucket
        {
            public required DateTime Second { get; init; }
            public required string Name { get; init; }
            public required int MapId { get; init; }
            public required int FirstMs { get; init; }
            public int LastMs { get; set; }
            public int Accepted { get; set; }
            public int Rejected { get; set; }
            public int Other { get; set; }
            public List<(int SpellId, string Target, int Count)> Combos { get; } = [];
        }

        internal CastWatch(GameWorld world, CastLogFiles files)
        {
            this.world = world;
            this.files = files;
        }

        public IReadOnlyList<int> Watched => this.world.WorldState.Get<List<int>>(StateKey) ?? [];

        public bool IsWatched(Player player) => this.Watched.Contains(player.PlayerID);

        public bool Toggle(Player player)
        {
            var ids = this.Watched.ToList();
            bool watching = !ids.Remove(player.PlayerID);
            if (watching) ids.Add(player.PlayerID);
            this.world.WorldState.Set(StateKey, ids);
            return watching;
        }

        public void Record(Player player, int mapId, int spellId, string target, bool accepted)
        {
            DateTime now = this.UtcNow();
            DateTime second = Truncate(now);

            if (this.buckets.TryGetValue(player.PlayerID, out var bucket) &&
                (bucket.Second != second || bucket.MapId != mapId))
            {
                this.Emit(bucket);
                bucket = null;
            }

            if (bucket is null)
            {
                bucket = new Bucket { Second = second, Name = player.Name, MapId = mapId, FirstMs = now.Millisecond };
                this.buckets[player.PlayerID] = bucket;
            }

            bucket.LastMs = now.Millisecond;
            if (accepted) bucket.Accepted++;
            else bucket.Rejected++;

            int index = bucket.Combos.FindIndex(c => c.SpellId == spellId && c.Target == target);
            if (index >= 0)
                bucket.Combos[index] = (spellId, target, bucket.Combos[index].Count + 1);
            else if (bucket.Combos.Count < MaxCombos)
                bucket.Combos.Add((spellId, target, 1));
            else
                bucket.Other++;
        }

        public void Update()
        {
            DateTime now = this.UtcNow();
            this.files.DeleteExpired(now);
            if (this.buckets.Count == 0) return;

            DateTime second = Truncate(now);
            foreach (var (id, bucket) in this.buckets.Where(b => b.Value.Second != second).ToList())
            {
                this.Emit(bucket);
                this.buckets.Remove(id);
            }
        }

        public void Flush()
        {
            foreach (var bucket in this.buckets.Values) this.Emit(bucket);
            this.buckets.Clear();
        }

        private void Emit(Bucket b)
        {
            string casts = string.Join(",", b.Combos.Select(c => $"{c.SpellId}>{c.Target}:{c.Count}"));
            string other = b.Other > 0 ? $" other={b.Other}" : "";
            string time = b.Second.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
            this.files.Write(
                $"{time} {b.Name.Trim()} map={b.MapId} ok={b.Accepted} no={b.Rejected} first={b.FirstMs} last={b.LastMs} casts={casts}{other}",
                this.UtcNow());
        }

        private static DateTime Truncate(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);
    }
}
