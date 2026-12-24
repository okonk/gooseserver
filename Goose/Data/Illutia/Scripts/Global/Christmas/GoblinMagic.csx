using System;
using System.Collections.Generic;
using System.Linq;
using Goose;
using Goose.Scripting;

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
            world.SendCharacterPacket(player, target, packet);
    }

    // A visual-only ground zone; the heal runs here so only the chosen NPCs are healed, never players or bosses.
    public static GroundZone HealingZone(GameWorld world, NPC caster, int x, int y, int size, double seconds, string style,
        Func<NPC, bool> heals, Func<NPC, long> amount)
    {
        var effect = new SpellEffect
        {
            Name = "Goblin Sanctuary",
            ZoneStyle = style,
            TargetType = SpellEffect.TargetTypes.Area,
            TargetSize = size,
            Duration = (int)Math.Ceiling(seconds),
        };
        var zone = caster.Map.GroundZones.Create(effect, caster, x, y, world);
        world.SendToMap(caster.Map, P.Cast(caster));
        ScriptTimerEvent.Create(() => HealingTick(world, zone, heals, amount), TimeSpan.FromSeconds(1), world);
        return zone;
    }

    private static void HealingTick(GameWorld world, GroundZone zone, Func<NPC, bool> heals, Func<NPC, long> amount)
    {
        if (!zone.Map.GroundZones.All.Contains(zone)) return;
        foreach (var (x, y) in zone.Tiles)
            if (zone.Map.GetCharacterAt(x, y) is NPC npc && npc.State == NPC.States.Alive && npc.CurrentHP < npc.MaxHP && heals(npc))
                Heal(world, npc, amount(npc), []);
        ScriptTimerEvent.Create(() => HealingTick(world, zone, heals, amount), TimeSpan.FromSeconds(1), world);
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
