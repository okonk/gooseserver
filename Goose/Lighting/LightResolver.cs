namespace Goose.Lighting
{
    public sealed class LightResolver
    {
        private readonly Dictionary<LightSourceKey, LightState> sources = new();

        public LightState? Current { get; private set; }

        public bool Set(LightSourceKey key, LightState? state)
        {
            if (state is { } value)
            {
                this.sources[key] = value;
            }
            else if (!this.sources.Remove(key))
            {
                return false;
            }

            return this.Resolve();
        }

        public bool RemoveAll(LightSourceType type)
        {
            int removed = 0;
            foreach (LightSourceKey key in this.sources.Keys.Where(k => k.Type == type).ToList())
            {
                this.sources.Remove(key);
                removed++;
            }

            return removed > 0 && this.Resolve();
        }

        private bool Resolve()
        {
            LightState? winner = null;
            foreach (LightState state in this.sources.Values)
            {
                if (winner is not { } current || Beats(state, current))
                {
                    winner = state;
                }
            }

            LightState? visible = winner is { IsOff: false } ? winner : null;
            if (visible == this.Current)
            {
                return false;
            }

            this.Current = visible;
            return true;
        }

        private static bool Beats(LightState candidate, LightState current)
            => candidate.Priority != current.Priority
                ? candidate.Priority > current.Priority
                : candidate.Radius > current.Radius;
    }
}
