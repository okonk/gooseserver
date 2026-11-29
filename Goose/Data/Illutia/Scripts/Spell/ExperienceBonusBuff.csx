using System.Globalization;
using Goose;
using Goose.Scripting;

// RenewBuff does not re-run OnBuffAdded, so a second potion only resets the timer.
public class ExperienceBonusBuff : BaseSpellEffectScript
{
    public override void OnBuffAdded(Buff buff, GameWorld world)
    {
        if (buff.Target is Player player) player.AdditionalExperienceModifier += Bonus(buff);
    }

    public override void OnBuffRemoved(Buff buff, GameWorld world)
    {
        if (buff.Target is Player player) player.AdditionalExperienceModifier -= Bonus(buff);
    }

    private static double Bonus(Buff buff) =>
        double.TryParse(buff.SpellEffect.ScriptParams, NumberStyles.Float, CultureInfo.InvariantCulture, out var bonus) ? bonus : 0;
}

return typeof(ExperienceBonusBuff);
