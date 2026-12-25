using System.Diagnostics;

namespace Goose;

public sealed class CharacterParticles
{
    public const long NoExpiry = long.MaxValue;

    private readonly ICharacter owner;
    private readonly Dictionary<string, long> scripted = new(StringComparer.Ordinal);

    public CharacterParticles(ICharacter owner)
        => this.owner = owner;

    public void Set(string name, long expiresAt)
        => this.scripted[name] = expiresAt;

    public bool Remove(string name)
        => this.scripted.Remove(name);

    public void ClearScripted()
        => this.scripted.Clear();

    public IReadOnlyDictionary<string, long> Active(long now)
    {
        foreach (string name in this.scripted.Keys.Where(n => this.scripted[n] <= now).ToList())
            this.scripted.Remove(name);

        var merged = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (var (name, expiresAt) in this.scripted)
            Merge(merged, name, expiresAt);

        foreach (Buff buff in this.owner.Buffs ?? [])
        {
            var effect = buff.SpellEffect;
            if (effect is null) continue;
            string? name = ParticleName.From(effect.Properties);
            if (name is null) continue;

            long expiresAt = buff.ItemBuff || buff.SourceZone is not null || effect.Duration <= 0
                ? NoExpiry
                : buff.TimeCast + effect.Duration * Stopwatch.Frequency;

            if (expiresAt <= now) continue;
            Merge(merged, name, expiresAt);
        }

        if (this.owner is Player { Inventory: not null } player)
        {
            foreach (ItemSlot? slot in player.Inventory.GetEquippedSlots())
            {
                if (slot?.Item?.Template is not { } template) continue;
                string? name = ParticleName.From(template.Properties);
                if (name is null) continue;
                Merge(merged, name, NoExpiry);
            }
        }

        return merged;
    }

    // Wire convention: -1 means persistent; a timed effect clamps to 0 at expiry instead of going negative.
    public static long ToWireMs(long expiresAt, long now)
    {
        if (expiresAt == NoExpiry) return -1;
        long diff = expiresAt - now;
        if (diff <= 0) return 0;
        return diff / Stopwatch.Frequency * 1000 + diff % Stopwatch.Frequency * 1000 / Stopwatch.Frequency;
    }

    private static void Merge(Dictionary<string, long> merged, string name, long expiresAt)
        => merged[name] = Math.Max(merged.GetValueOrDefault(name), expiresAt);
}
