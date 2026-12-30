using Goose.Scripting;
using Goose.Testing;

namespace Goose.IntegrationTests;

public class PermanentBuffNPCScriptTests
{
    [Fact]
    public void Spawning_adds_every_listed_effect_as_a_buff()
    {
        using var fixture = new TestWorldFixture();
        var proc = fixture.AddBaseSpellEffect(901, "Proc", e => e.EffectType = SpellEffect.EffectTypes.OnAttack);
        var aura = fixture.AddBaseSpellEffect(902, "Aura", e => e.EffectType = SpellEffect.EffectTypes.Buff);

        var npc = Spawn(fixture, "901 902");

        Assert.Equal([proc, aura], npc.Buffs.Select(b => b.SpellEffect));
        Assert.All(npc.Buffs, b => Assert.Same(npc, b.Caster));
    }

    [Fact]
    public void Unknown_or_malformed_ids_are_skipped()
    {
        using var fixture = new TestWorldFixture();
        var proc = fixture.AddBaseSpellEffect(901, "Proc", e => e.EffectType = SpellEffect.EffectTypes.OnAttack);

        var npc = Spawn(fixture, "abc 999 901");

        Assert.Same(proc, Assert.Single(npc.Buffs).SpellEffect);
    }

    [Fact]
    public void The_buff_has_no_expiry()
    {
        using var fixture = new TestWorldFixture();
        fixture.AddBaseSpellEffect(901, "Proc", e => e.EffectType = SpellEffect.EffectTypes.OnAttack);

        var npc = Spawn(fixture, "901");

        Assert.Null(Assert.Single(npc.Buffs).BuffExpireEvent);
    }

    private static NPC Spawn(TestWorldFixture fixture, string scriptParams)
    {
        var map = fixture.AddBaseMap(1, "Test", 30, 30);
        Directory.CreateDirectory(Path.Combine(fixture.DataDirectory, "Scripts", "NPC"));
        File.Copy(Path.Combine(AppContext.BaseDirectory, "NpcScripts", "PermanentBuffNPC.csx"),
            Path.Combine(fixture.DataDirectory, "Scripts", "NPC", "PermanentBuffNPC.csx"));
        var script = fixture.World.ScriptHandler.GetScript<INPCScript>("Scripts/NPC/PermanentBuffNPC.csx");
        var template = fixture.AddNpcTemplate(576, "Benji", t =>
        {
            t.Script = script;
            t.ScriptParams = scriptParams;
        });
        return fixture.SpawnNpc(map, 10, 10, template);
    }
}
