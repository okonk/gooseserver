using System.Diagnostics;

namespace Goose;

public static class CharacterParticleExtensions
{
    public static bool SetParticle(this ICharacter character, string name, GameWorld world, double? seconds = null)
    {
        if (!ParticleName.IsValid(name)) return false;
        if (seconds is not null && (!double.IsFinite(seconds.Value) || seconds.Value <= 0)) return false;

        long expiresAt = seconds is null
            ? CharacterParticles.NoExpiry
            : world.TimeNow + (long)(seconds.Value * Stopwatch.Frequency);

        character.Particles.Set(name, expiresAt);
        character.Particles.Refresh(world);
        return true;
    }

    public static bool RemoveParticle(this ICharacter character, string name, GameWorld world)
    {
        if (!character.Particles.Remove(name)) return false;

        character.Particles.Refresh(world);
        return true;
    }
}
