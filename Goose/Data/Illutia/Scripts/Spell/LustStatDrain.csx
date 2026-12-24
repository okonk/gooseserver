using System;
using System.Collections.Generic;
using Goose;
using Goose.Scripting;

public class LustStatDrain : BaseSpellEffectScript
{
	public override bool Cast(SpellEffect thisEffect, ICharacter caster, ICharacter target, GameWorld world, SpellCast? cast)
	{
		if (target is NPC) return false;

		double drainPercent = 0.05;
		var packets = new List<(ICharacter? Subject, string Packet)>
		{
			(target, P.SpellPlayer(target.LoginID, thisEffect.Animation, thisEffect.AnimationFile)),
			(target, P.VitalsPercentage(target))
		};

		if (target.CurrentMP / (double)target.MaxMP >= drainPercent)
		{
			// mp drain
			long drainAmount = (long)(target.MaxMP * drainPercent);
			drainAmount = Math.Min(target.CurrentMP - 1, drainAmount);
			if (drainAmount == 0) return false;

			target.CurrentMP -= drainAmount;

			packets.Add((target, P.BattleTextYellow(target, "-" + drainAmount)));

			caster.CurrentHP += drainAmount;
			packets.Add((caster, P.BattleTextHeal(caster, drainAmount)));
		}
		else
		{
			// health drain
			long drainAmount = (long)(target.MaxHP * drainPercent);
			drainAmount = Math.Min(target.CurrentHP - 1, drainAmount);
			if (drainAmount == 0) return false;

			target.CurrentHP -= drainAmount;

			packets.Add((target, P.BattleTextDamage(target, drainAmount)));

			caster.CurrentHP += drainAmount;
			packets.Add((caster, P.BattleTextHeal(caster, drainAmount)));
		}

		foreach (var player in target.Map.GetPlayersInRange(target))
		{
			world.SendCharacterPackets(player, packets.ToArray());
		}

		var p = (Player)target;
		world.Send(p, P.StatusInfo(p));
		world.SendCharacterPackets(p, packets.ToArray());

		p.AddRegenEvent(world);

		return true;
	}
}

return typeof(LustStatDrain);
