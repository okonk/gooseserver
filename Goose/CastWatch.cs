using System.Globalization;

namespace Goose
{
    public readonly record struct CastOrigin(int MapId, int X, int Y, int Monsters)
    {
        public static CastOrigin Of(Player player) => new(player.MapID, player.MapX, player.MapY,
            player.Map.GetNPCsInRange(player).Count(n => n.CanBeKilled));
    }

    public class CastWatch
    {
        private const string StateKey = "castwatch.players";
        private const int MaxCombos = 5;
        internal const int MaxOffsets = 60;

        private readonly GameWorld world;
        private readonly CastLogFiles files;
        private readonly Dictionary<int, Bucket> buckets = new();

        internal Func<DateTime> UtcNow { get; set; } = () => DateTime.UtcNow;

        private sealed class Bucket
        {
            public required int PlayerId { get; init; }
            public required DateTime Second { get; init; }
            public required string Name { get; init; }
            public required int MapId { get; init; }
            public List<int> Offsets { get; } = [];
            public List<string> Hits { get; } = [];
            public List<int> Near { get; } = [];
            public int X { get; set; }
            public int Y { get; set; }
            public int Steps { get; set; }
            public int Swings { get; set; }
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

        public bool Toggle(Player player) => this.Toggle(player.PlayerID);

        internal bool Toggle(int playerId)
        {
            var ids = this.Watched.ToList();
            bool watching = !ids.Remove(playerId);
            if (watching) ids.Add(playerId);
            this.world.WorldState.Set(StateKey, ids);
            return watching;
        }

        public void RecordStep(Player player) =>
            this.BucketFor(player, player.MapID, player.MapX, player.MapY, this.UtcNow()).Steps++;

        public void RecordSwing(Player player) =>
            this.BucketFor(player, player.MapID, player.MapX, player.MapY, this.UtcNow()).Swings++;

        private Bucket BucketFor(Player player, int mapId, int x, int y, DateTime now)
        {
            DateTime second = Truncate(now);

            if (this.buckets.TryGetValue(player.PlayerID, out var bucket) &&
                (bucket.Second != second || bucket.MapId != mapId))
            {
                this.Emit(bucket);
                bucket = null;
            }

            if (bucket is null)
            {
                bucket = new Bucket { PlayerId = player.PlayerID, Second = second, Name = player.Name, MapId = mapId };
                this.buckets[player.PlayerID] = bucket;
            }

            bucket.X = x;
            bucket.Y = y;
            return bucket;
        }

        public void Record(Player player, CastOrigin origin, int spellId, string target, bool accepted, int? hits = null)
        {
            DateTime now = this.UtcNow();
            Bucket bucket = this.BucketFor(player, origin.MapId, origin.X, origin.Y, now);

            if (accepted) bucket.Accepted++;
            else bucket.Rejected++;

            int index = bucket.Combos.FindIndex(c => c.SpellId == spellId && c.Target == target);
            if (index >= 0)
                bucket.Combos[index] = (spellId, target, bucket.Combos[index].Count + 1);
            else if (bucket.Combos.Count < MaxCombos)
            {
                index = bucket.Combos.Count;
                bucket.Combos.Add((spellId, target, 1));
            }
            else
                bucket.Other++;

            if (bucket.Offsets.Count < MaxOffsets)
            {
                bucket.Offsets.Add(now.Millisecond);
                // <position in casts=, 0 for other>:<targets hit, - when refused or unknown>
                bucket.Hits.Add($"{index + 1}:{hits?.ToString(CultureInfo.InvariantCulture) ?? "-"}");
                bucket.Near.Add(origin.Monsters);
            }
        }

        public void Update()
        {
            DateTime now = this.UtcNow();
            this.files.DeleteExpired(now);
            if (this.buckets.Count == 0) return;

            DateTime second = Truncate(now);
            foreach (var (id, bucket) in this.buckets.Where(b => b.Value.Second != second).ToList())
            {
                this.buckets.Remove(id);
                this.Emit(bucket);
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
                $"{time} {b.Name.Trim()} id={b.PlayerId} map={b.MapId} ok={b.Accepted} no={b.Rejected} pos={b.X},{b.Y} steps={b.Steps} swings={b.Swings} at={string.Join(",", b.Offsets)} hits={string.Join(",", b.Hits)} near={string.Join(",", b.Near)} casts={casts}{other}",
                this.UtcNow());
        }

        private static DateTime Truncate(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerSecond, t.Kind);
    }
}
