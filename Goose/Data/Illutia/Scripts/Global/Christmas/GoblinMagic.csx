using System;
using System.Collections.Generic;
using System.Linq;
using Goose;

public static class GoblinMagic
{
    public static List<Player> PlayersAround(Map map, Player target, int radius)
    {
        var hits = new List<Player> { target };
        if (radius <= 0) return hits;
        hits.AddRange(map.Players.Where(p => p != target && !p.IsDead && p.State == Player.States.Ready &&
            Math.Max(Math.Abs(p.MapX - target.MapX), Math.Abs(p.MapY - target.MapY)) <= radius));
        return hits;
    }

    public static void ShowSpell(GameWorld world, ICharacter target, int[] animation)
    {
        if (target.Map is null || animation is not [var anim, var file]) return;
        string packet = P.SpellPlayer(target.LoginID, anim, file);
        if (target is Player self) world.Send(self, packet);
        foreach (var player in target.Map.GetPlayersInRange(target))
            world.Send(player, packet);
    }

    public static void Heal(GameWorld world, NPC target, long amount, int[] animation)
    {
        if (target.Map is null || amount <= 0) return;
        long before = target.CurrentHP;
        target.CurrentHP += amount;
        string packet = P.BattleTextHeal(target, before - target.CurrentHP) + "\x1" + P.VitalsPercentage(target);
        if (animation is [var anim, var file])
            packet += "\x1" + P.SpellPlayer(target.LoginID, anim, file);
        foreach (var player in target.Map.GetPlayersInRange(target))
            world.Send(player, packet);
    }
}
