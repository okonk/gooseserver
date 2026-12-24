using Goose.Testing;

namespace Goose.Tests;

public class GMInvisiblePacketVisibilityTests
{
    private sealed class Ctx : IDisposable
    {
        public TestWorldFixture Fixture { get; }
        public Map Map { get; }
        public TestWorldFixture.CapturingPlayer Gm { get; }
        public TestWorldFixture.CapturingPlayer Observer { get; }
        public TestWorldFixture.CapturingPlayer Bystander { get; }

        public Ctx()
        {
            this.Fixture = new TestWorldFixture(s =>
            {
                s.DamageModifier = 1;
                s.PartyWindowMax = 10;
            });
            this.Map = this.Fixture.AddBaseMap(1, "Field", 40, 40);
            this.Map.CanCast = true;
            this.Map.CanPVP = true;
            this.Gm = this.PlayerAt(10, 10, "Gm", 101);
            this.Observer = this.PlayerAt(11, 10, "Observer", 102);
            this.Bystander = this.PlayerAt(12, 10, "Bystander", 103);
            this.Map.Players.Add(this.Gm);
            this.Map.Players.Add(this.Observer);
            this.Map.Players.Add(this.Bystander);
            this.Clear();
        }

        private TestWorldFixture.CapturingPlayer PlayerAt(int x, int y, string name, int loginId)
        {
            var player = this.Fixture.CommandPlayerOn(this.Map, x, y, name);
            player.LoginID = loginId;
            player.Level = 10;
            player.MaxStats = new AttributeSet { HP = 1000, MP = 100 };
            player.CurrentHP = 1000;
            player.CurrentMP = 100;
            return player;
        }

        public NPC AddNpc(int x, int y)
        {
            var template = this.Fixture.AddNpcTemplate(500 + x + y, "Dummy", t => t.AggroRange = 0);
            return this.Fixture.SpawnNpc(this.Map, x, y, template);
        }

        public SpellEffect Formula(string name, SpellEffect.SpellEffected affected, string hpFormula = "-10")
        {
            return this.Fixture.AddBaseSpellEffect(1, name, e =>
            {
                e.EffectType = SpellEffect.EffectTypes.Formula;
                e.Effected = affected;
                e.HPFormula = hpFormula;
                e.MPFormula = "0";
                e.Animation = 5;
                e.AnimationFile = 2;
                e.DoCastAnimation = true;
                e.WorksInPVP = true;
            });
        }

        public void HideGm()
        {
            this.Gm.Access = Player.AccessStatus.GameMaster;
            Assert.True(this.Gm.IsGMInvisible);
        }

        public void ShowGm()
        {
            this.Gm.Access = Player.AccessStatus.Normal;
            Assert.False(this.Gm.IsGMInvisible);
        }

        public void Clear()
        {
            this.Gm.Sent.Clear();
            this.Observer.Sent.Clear();
            this.Bystander.Sent.Clear();
        }

        public void Dispose() => this.Fixture.Dispose();
    }

    [Fact]
    public void RecipientLookup_HiddenGm_ReturnsNoBystandersButCanIncludeSelf()
    {
        using var ctx = new Ctx();
        ctx.HideGm();

        Assert.Empty(ctx.Map.GetPlayersWhoCanSee(ctx.Gm));
        var self = ctx.Map.GetPlayersWhoCanSee(ctx.Gm, includeSelf: true);
        Assert.Single(self);
        Assert.Same(ctx.Gm, self[0]);

        ctx.ShowGm();
        Assert.Equal(2, ctx.Map.GetPlayersWhoCanSee(ctx.Gm).Count);
    }

    [Fact]
    public void HiddenGm_NameChange_DoesNotRespawnForNearbyPlayers()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        ctx.Clear();

        ctx.Gm.SetTitle("Hidden title", ctx.Fixture.World);

        Assert.DoesNotContain(ctx.Observer.Sent, s => s.StartsWith("ERC101") || s.StartsWith("MKC101"));
        Assert.DoesNotContain(ctx.Bystander.Sent, s => s.StartsWith("ERC101") || s.StartsWith("MKC101"));
        Assert.Contains(ctx.Gm.Sent, s => s.StartsWith("MKC101"));
    }

    [Fact]
    public void HiddenGm_MeleeAttack_DoesNotBroadcastAttackAnimation()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        ctx.Clear();

        Assert.True(ctx.Fixture.RunCommand(ctx.Gm, "ATT"));
        Assert.DoesNotContain(ctx.Observer.Sent, s => s.StartsWith("ATT101"));
        Assert.DoesNotContain(ctx.Bystander.Sent, s => s.StartsWith("ATT101"));

        ctx.ShowGm();
        ctx.Gm.LastAttack = 0;
        ctx.Clear();
        Assert.True(ctx.Fixture.RunCommand(ctx.Gm, "ATT"));
        Assert.Contains(ctx.Observer.Sent, s => s.StartsWith("ATT101"));
    }

    [Fact]
    public void HiddenGm_Formula_KeepsTargetParticleButHidesCastAnimation()
    {
        using var ctx = new Ctx();
        var npc = ctx.AddNpc(10, 12);
        var effect = ctx.Formula("Burn", SpellEffect.SpellEffected.NPC);
        ctx.HideGm();
        ctx.Clear();

        Assert.True(effect.CastFormulaSpell(ctx.Gm, npc, ctx.Fixture.World));

        string observerPackets = string.Concat(ctx.Observer.Sent);
        Assert.Contains("SPP" + npc.LoginID + ",5,", observerPackets);
        Assert.DoesNotContain("CST101", observerPackets);
        Assert.DoesNotContain("CST101", string.Concat(ctx.Bystander.Sent));

        ctx.ShowGm();
        ctx.Clear();
        Assert.True(effect.CastFormulaSpell(ctx.Gm, npc, ctx.Fixture.World));
        Assert.Contains("CST101", string.Concat(ctx.Observer.Sent));
    }

    [Fact]
    public void HiddenGm_Target_KeepsVisibleCasterAnimationButHidesTargetParticle()
    {
        using var ctx = new Ctx();
        ctx.Gm.Access = Player.AccessStatus.Normal;
        ctx.Observer.Access = Player.AccessStatus.GameMaster;
        Assert.True(ctx.Observer.IsGMInvisible);
        var effect = ctx.Formula("Utility", SpellEffect.SpellEffected.NPCPlayer, "0");
        ctx.Clear();

        Assert.True(effect.CastFormulaSpell(ctx.Gm, ctx.Observer, ctx.Fixture.World));

        string bystanderPackets = string.Concat(ctx.Bystander.Sent);
        Assert.Contains("CST101", bystanderPackets);
        Assert.DoesNotContain("SPP102", bystanderPackets);
    }

    [Fact]
    public void HiddenGm_AreaCast_KeepsTileAndTargetParticlesButHidesCasterAnimations()
    {
        using var ctx = new Ctx();
        var npc = ctx.AddNpc(10, 11);
        ctx.Observer.MapX = 10;
        ctx.Observer.MapY = 12;
        ctx.Map.SetCharacter(ctx.Observer, 10, 12);
        var effect = ctx.Formula("Area", SpellEffect.SpellEffected.NPCPlayer, "0");
        effect.TargetType = SpellEffect.TargetTypes.Area;
        effect.TargetSize = 1;
        effect.Display = SpellEffect.SpellDisplays.Tile;
        effect.Animation = 77;
        effect.AnimationFile = 3;
        effect.DoAttackAnimation = true;
        ctx.HideGm();
        ctx.Clear();

        Assert.True(effect.Cast(ctx.Gm, ctx.Observer, ctx.Fixture.World));

        string observerPackets = string.Concat(ctx.Observer.Sent);
        string bystanderPackets = string.Concat(ctx.Bystander.Sent);
        Assert.Contains("SPA", observerPackets);
        Assert.Contains("SPA", bystanderPackets);
        Assert.Contains("SPP" + npc.LoginID + ",77,", bystanderPackets);
        Assert.DoesNotContain("ATT101", observerPackets + bystanderPackets);
        Assert.DoesNotContain("CST101", observerPackets + bystanderPackets);
    }

    [Fact]
    public void HiddenGm_PartyRoster_UsesBlankSlotInsteadOfIdentity()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        var group = new Group();
        group.AddPlayer(ctx.Gm, ctx.Fixture.World, ctx.Gm);
        group.AddPlayer(ctx.Observer, ctx.Fixture.World, ctx.Gm);
        ctx.Clear();

        group.SendPartyWindow(ctx.Observer, ctx.Fixture.World);

        Assert.DoesNotContain(ctx.Observer.Sent, s => s.StartsWith("GUD") && s.Contains("101"));
        Assert.Contains(ctx.Observer.Sent, s => s.StartsWith("GUD") && s.Contains(",0,,"));
    }

    [Fact]
    public void ToggleInvisibility_StillErasesForNearbyPlayers()
    {
        using var ctx = new Ctx();
        ctx.Gm.Access = Player.AccessStatus.GameMaster;
        ctx.Gm.ToggleSettings = Player.ToggleSetting.GMInvisible;
        Assert.False(ctx.Gm.IsGMInvisible);
        ctx.Clear();

        Assert.True(ctx.Fixture.RunCommand(ctx.Gm, "/toggle gm-invisible"));

        Assert.True(ctx.Gm.IsGMInvisible);
        Assert.Contains(ctx.Observer.Sent, s => s.StartsWith("ERC101"));
    }

    [Fact]
    public void CharacterPackets_FullyFilteredComponents_DoNotEmitDelimiterOnly()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        ctx.Clear();
        var packets = new (ICharacter? Subject, string Packet)[]
        {
            (null, ""),
            (ctx.Gm, "CST101")
        };

        ctx.Fixture.World.SendCharacterPackets(ctx.Observer, packets);

        Assert.Empty(ctx.Observer.Sent);
    }

    [Fact]
    public void CharacterPackets_FilteringLeadingPlaceholder_KeepsOnlyTheTilePacket()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        ctx.Clear();
        var packets = new (ICharacter? Subject, string Packet)[]
        {
            (null, ""),
            (ctx.Gm, "CST101"),
            (null, "SPA1,2,3,4")
        };

        ctx.Fixture.World.SendCharacterPackets(ctx.Observer, packets);

        Assert.Equal(new[] { "SPA1,2,3,4\x1" }, ctx.Observer.Sent);
    }

    [Fact]
    public void CharacterPackets_TargetOverload_FiltersEachSubjectIndependently()
    {
        using var ctx = new Ctx();
        ctx.Observer.Access = Player.AccessStatus.GameMaster;
        Assert.True(ctx.Observer.IsGMInvisible);
        ctx.Clear();
        var packets = new (ICharacter? Subject, string Packet)[]
        {
            (ctx.Observer, "SPP102"),
            (ctx.Gm, "CST101"),
            (null, "SPA1,2,3,4")
        };

        ctx.Fixture.World.SendCharacterPackets(ctx.Observer, includeSelf: false, packets);

        string bystanderPackets = string.Concat(ctx.Bystander.Sent);
        Assert.Contains("CST101", bystanderPackets);
        Assert.Contains("SPA1,2,3,4", bystanderPackets);
        Assert.DoesNotContain("SPP102", bystanderPackets);
    }

    [Fact]
    public void HiddenGm_GroupJoinAndLeaveNotices_AreNotBroadcast()
    {
        using var ctx = new Ctx();
        ctx.HideGm();
        var group = new Group();
        group.AddPlayer(ctx.Observer, ctx.Fixture.World, ctx.Observer);
        group.AddPlayer(ctx.Bystander, ctx.Fixture.World, ctx.Observer);
        ctx.Clear();

        group.AddPlayer(ctx.Gm, ctx.Fixture.World, ctx.Observer);

        Assert.DoesNotContain(ctx.Observer.Sent, s => s.Contains("Gm has joined"));
        Assert.DoesNotContain(ctx.Bystander.Sent, s => s.Contains("Gm has joined"));
        ctx.Clear();

        group.RemovePlayer(ctx.Gm, ctx.Fixture.World, false, ctx.Observer);

        Assert.DoesNotContain(ctx.Observer.Sent, s => s.Contains("Gm has left"));
        Assert.DoesNotContain(ctx.Bystander.Sent, s => s.Contains("Gm has left"));
    }

    [Fact]
    public void Formula_CasterAnimation_UsesCasterRangeInsteadOfTargetRange()
    {
        using var ctx = new Ctx();
        ctx.Gm.MapX = 1;
        ctx.Observer.MapX = 20;
        ctx.Bystander.MapX = 40;
        var effect = ctx.Formula("Ranged", SpellEffect.SpellEffected.NPCPlayer, "0");
        ctx.Clear();

        Assert.True(effect.CastFormulaSpell(ctx.Gm, ctx.Observer, ctx.Fixture.World));

        string bystanderPackets = string.Concat(ctx.Bystander.Sent);
        Assert.Contains("SPP102", bystanderPackets);
        Assert.DoesNotContain("CST101", bystanderPackets);
    }
}
