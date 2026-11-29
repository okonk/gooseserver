using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Scripting;

public class PvpArenaMap : BaseMapScript
{
	public override void OnPlayerEntered(Map map, Player player, GameWorld world)
	{
		if (player is Pet) return;
		int rules = Param(map, "rules").FirstOrDefault();
		if (rules == 0 || player.Buffs.Any(b => b.SpellEffect.ID == rules)) return;
		world.SpellHandler.GetSpellEffect(rules)?.Cast(player, player, world);
	}

	public override void OnPlayerLeft(Map map, Player player, GameWorld world)
	{
		int rules = Param(map, "rules").FirstOrDefault();
		var buff = player.Buffs.FirstOrDefault(b => b.SpellEffect.ID == rules);
		if (buff != null)
			player.RemoveBuff(buff, world);
	}

	public override string? CanPlayerCastSpell(Map map, Player player, Spell spell, GameWorld world)
	{
		return Param(map, "spells").Contains(spell.ID) ? null : "Only arena spells can be cast here.";
	}

	private static IEnumerable<int> Param(Map map, string key)
	{
		foreach (var part in (map.ScriptParams ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
		{
			var kv = part.Split('=', 2);
			if (kv.Length != 2 || !kv[0].Equals(key, StringComparison.OrdinalIgnoreCase)) continue;
			foreach (var id in kv[1].Split(',', StringSplitOptions.RemoveEmptyEntries))
				if (int.TryParse(id, out int value)) yield return value;
		}
	}
}

return typeof(PvpArenaMap);
