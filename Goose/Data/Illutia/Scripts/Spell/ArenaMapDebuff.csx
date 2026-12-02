using System;
using Goose;
using Goose.Scripting;

public class ArenaMapDebuff : BaseSpellEffectScript
{
	public override void OnBuffAdded(Buff buff, GameWorld world)
	{
		var player = (Player)buff.Target;

		player.AddStats(new AttributeSet { Dexterity = -(player.MaxStats.Dexterity + 1000) }, world);
		player.TemporaryMaxHP = Param(buff.SpellEffect, "hp", 100000);
		player.TemporaryMaxMP = Param(buff.SpellEffect, "mp", 100000);

		player.CurrentHP = player.MaxHP;
		player.CurrentMP = player.MaxMP;

		world.Send(player, P.StatusInfo(player));
	}

	public override void OnBuffRemoved(Buff buff, GameWorld world)
	{
		var player = (Player)buff.Target;
		player.TemporaryMaxHP = null;
		player.TemporaryMaxMP = null;

		player.MaxStats = new AttributeSet();
		player.MaxStats.Haste = world.Settings.BaseHaste;
		player.MaxStats.SpellDamage = world.Settings.BaseSpellDamage;
		player.MaxStats.SpellCrit = world.Settings.BaseSpellCrit;
		player.MaxStats.MeleeDamage = world.Settings.BaseMeleeDamage;
		player.MaxStats.MeleeCrit = world.Settings.BaseMeleeCrit;
		player.MaxStats.DamageReduction = world.Settings.BaseDamageReduction;
		player.MaxStats.HPPercentRegen = world.Settings.BaseHPPercentRegen;
		player.MaxStats.HPStaticRegen = world.Settings.BaseHPStaticRegen;
		player.MaxStats.MPPercentRegen = world.Settings.BaseMPPercentRegen;
		player.MaxStats.MPStaticRegen = world.Settings.BaseMPStaticRegen;

		ReAdd(player, player.Class.GetLevel(player.Level)?.BaseStats ?? new AttributeSet(), world);
		ReAdd(player, player.BaseStats, world);

		foreach (Inventory.EquipSlots slot in Enum.GetValues(typeof(Inventory.EquipSlots)))
		{
			var equipSlot = player.Inventory.GetEquippedSlot(slot);
			if (equipSlot == null) continue;

			ReAdd(player, equipSlot.Item.TotalStats, world);
		}

		foreach (var otherBuff in player.Buffs)
		{
			if (otherBuff == buff) continue;

			ReAdd(player, otherBuff.SpellEffect.Stats, world);
		}

		player.CurrentHP = player.MaxHP;
		player.CurrentMP = player.MaxMP;

		world.Send(player, P.StatusInfo(player));
	}

	// Resetting MaxStats leaves the move speed queue intact, so re-adding speeds would duplicate them.
	private static void ReAdd(Player player, AttributeSet stats, GameWorld world)
	{
		var withoutSpeed = stats + new AttributeSet();
		withoutSpeed.MoveSpeed = 0;
		player.AddStats(withoutSpeed, world);
	}

	private static long Param(SpellEffect effect, string key, long fallback)
	{
		foreach (var part in (effect.ScriptParams ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			var kv = part.Split('=', 2);
			if (kv.Length == 2 && kv[0] == key && long.TryParse(kv[1], out long value)) return value;
		}
		return fallback;
	}
}

return typeof(ArenaMapDebuff);
