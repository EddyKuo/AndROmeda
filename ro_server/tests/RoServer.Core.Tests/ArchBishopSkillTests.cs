using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Arch Bishop skills (Skills/ArchBishopSkills.cs).</summary>
public sealed class ArchBishopSkillTests
{
    private const short JobArchBishop = 4057;

    private static BattleUnit Side(Unit u, int level) => new(u, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    private static Player Bishop(SkillEnv env, int x, int y, int baseLv = 99, int intStat = 50)
    {
        var p = env.AddPlayer(x, y, out _, job: JobArchBishop, baseLv: baseLv, intStat: intStat);
        p.Character.JobLevel = 50;
        foreach (var id in env.Data.Skills.All.Where(s => s.Name.StartsWith("AL_") || s.Name.StartsWith("PR_") || s.Name.StartsWith("AB_")).Select(s => s.Id))
            p.Skills[id] = env.Data.Skills.Get(id)!.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        return p;
    }

    [Theory]
    [InlineData(ArchBishopSkills.AB_JUDEX, 5, 100, 650)]           // 100 - 100 + 300 + 70 * 5
    [InlineData(ArchBishopSkills.AB_ADORAMUS, 10, 100, 2800)]      // 300 + 250 * 10
    [InlineData(ArchBishopSkills.AB_ADORAMUS, 10, 150, 4200)]      // 2800 * 150 / 100 (RE_LVL_DMOD)
    [InlineData(ArchBishopSkills.AB_DUPLELIGHT_MELEE, 10, 99, 300)] // 100 + 50 + 15 * 10
    [InlineData(ArchBishopSkills.AB_DUPLELIGHT_MAGIC, 10, 99, 800)] // 100 + 300 + 40 * 10
    public void Ratios(int skillId, int lv, int baseLv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobArchBishop, baseLv: baseLv);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, baseLv), Side(p, baseLv), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void EveryArchBishopSkillHasAClass()
    {
        var env = new SkillEnv();
        var missing = env.Data.Skills.All.Where(s => s.Name.StartsWith("AB_") && s.Name != "AB_EUCHARISTICA" && SkillImpls.Get(s.Id) is null)
            .Select(s => s.Name).ToList();
        Assert.Empty(missing);
    }

    [Fact]
    public void AdoramusLowersAgiAndBlinds()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobArchBishop, baseLv: 99);
        var t = env.AddPlayer(12, 10, out _, job: JobArchBishop, baseLv: 1);
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, ArchBishopSc.Adoramus, 10000, 10, 10000));
        Assert.Equal(12, t.Sc.Get(ArchBishopSc.Adoramus)!.Val2); // 2 + lv
        Assert.True(t.Sc.Has(Sc.Blind));
        Assert.Equal(12, ArchBishopSkills.AgiDown(t.Sc));
    }

    [Fact]
    public void ClementiaAndCantoUseTheLearnedLevelPlusJobLevel()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_CLEMENTIA)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_CANTO)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal(10 + 5, p.Sc.Get(Sc.Blessing)!.Val1); // AL_BLESSING 10 + 50 / 10
        Assert.Equal(10 + 5, p.Sc.Get(Sc.IncreaseAgi)!.Val1);
    }

    [Fact]
    public void PraefatioIsAStrongerKyrie()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_PRAEFATIO)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        var k = p.Sc.Get(Sc.Kyrie)!;
        Assert.Equal(16, k.Val3); // 6 + lv hits
        var praefatio = k.Val2;
        env.Run(() => StatusChange.End(env.Map, p, Sc.Kyrie));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Kyrie, 100, 10, 60000)); // plain Kyrie Eleison 10
        Assert.Equal(10, p.Sc.Get(Sc.Kyrie)!.Val3);
        Assert.Equal(p.Sc.Get(Sc.Kyrie)!.Val2 + 2, praefatio); // + party count (1) * 2
    }

    [Fact]
    public void LaudaAgnusCuresOrRaisesMaxHp()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.Blind, 10000, 1, 30000));
        Assert.True(p.Sc.Has(Sc.Blind));
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_LAUDAAGNUS)!.CastEndNoDamageId(env.Map, p, p, 4, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(Sc.Blind)); // lv 4: 100 %
        Assert.False(p.Sc.Has(ArchBishopSc.LaudaAgnus)); // cured targets get no bonus
        var before = p.Status.MaxHp;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_LAUDAAGNUS)!.CastEndNoDamageId(env.Map, p, p, 4, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ArchBishopSc.LaudaAgnus));
        Assert.Equal(10, StatusChangeCalc.MaxHpRate(p.Sc)); // 2 + 4 * 2
        Assert.True(p.Status.MaxHp > before);
    }

    [Fact]
    public void RenovatioHealsEveryFiveSeconds()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        p.Character.Hp = 1;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_RENOVATIO)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ArchBishopSc.Renovatio));
        env.Advance(5100);
        Assert.Equal(1 + p.Status.MaxHp * 5 / 100, p.Character.Hp); // (lv + 4) % of max HP
    }

    [Fact]
    public void HighnessHealUsesItsOwnFormula()
    {
        var src = new BattleUnit(null!, BlType.Pc, new StatusData { Int = 10, Dex = 1, Luk = 1 }, 10, 0, 0, 1, 1);
        // (INT 10 + BaseLv 10) / 5 * 30 = 120, + base MATK 17, x (2 + 0.3 x (lv - 1)) (skill.cpp:741-742)
        Assert.Equal(274, MagicAttack.Heal(src, src, SkillData_.Data(), new MapBattleRandom(new SeededRandom(1)), ArchBishopSkills.AB_HIGHNESSHEAL, 1, heal: true));
        Assert.Equal(438, MagicAttack.Heal(src, src, SkillData_.Data(), new MapBattleRandom(new SeededRandom(1)), ArchBishopSkills.AB_HIGHNESSHEAL, 5, heal: true));
    }

    [Fact]
    public void OffertoriumRaisesHealAndSpCost()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10, baseLv: 10, intStat: 10);
        var heal = SkillImpls.Get(SkillIds.AL_HEAL)!;
        var sk = env.Data.Skills.Get(SkillIds.AL_HEAL)!;
        var spBefore = UnitSkill.Requirement(p, sk, 10).Sp;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_OFFERTORIUM)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var o = p.Sc.Get(ArchBishopSc.Offertorium)!;
        Assert.Equal(150, o.Val2);
        Assert.Equal(200, o.Val3);
        Assert.Equal(spBefore * 3, UnitSkill.Requirement(p, sk, 10).Sp); // + 200 %
        Assert.Equal(150, ArchBishopSkills.HealBonus(p, null, SkillIds.AL_HEAL));
        Assert.Equal(0, ArchBishopSkills.HealBonus(p, null, SkillIds.PR_SANCTUARY + 1));
        _ = heal;
    }

    [Fact]
    public void ExpiatioSecramentAndOratioValues()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_EXPIATIO)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_SECRAMENT)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(25, ArchBishopSkills.ExpiatioIgnore(p));
        Assert.Equal(50, ArchBishopSkills.SecramentFixcast(p.Sc));
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, mob, ArchBishopSc.Oratio, 10000, 10, 30000));
        Assert.True(mob.Sc.Has(ArchBishopSc.Oratio));
        var holy = WeaponAttack.AttrFix(env.Data, new MapBattleRandom(env.Map.Random), 1000, 6, 0, 1, 0, null, mob.Sc);
        var plain = WeaponAttack.AttrFix(env.Data, new MapBattleRandom(env.Map.Random), 1000, 6, 0, 1);
        Assert.Equal(plain + 200, holy); // + 2 % a level
    }

    [Fact]
    public void EpiclesisHealsPlayersInsideEveryThreeSeconds()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var ally = env.AddPlayer(12, 12, out _, job: JobArchBishop, baseLv: 50);
        ally.Character.Hp = 1;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_EPICLESIS)!.CastEndPos2(env.Map, p, 12, 12, 5, env.Clock.NowMs, 0));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.UnitId == ArchBishopSkills.UntEpiclesis);
        env.Advance(3500);
        Assert.True(ally.Sc.Has(ArchBishopSc.Epiclesis));
        Assert.True(ally.Character.Hp > 1);
        Assert.Equal(25, StatusChangeCalc.MaxHpRate(ally.Sc)); // 5 * lv
    }

    [Fact]
    public void ConvenioNeedsAParty()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var c = env.Run(() => { SkillImpls.Get(ArchBishopSkills.AB_CONVENIO)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0); return 0; });
        Assert.Equal(0, c); // no party, no world: it only fails
    }

    [Fact]
    public void DupleLightFollowsMeleeHits()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchBishopSc.DupleLight, 100, 10, 60000));
        var hp = Combat.Hp(mob);
        for (var i = 0; i < 20 && Combat.Hp(mob) == hp && !mob.IsDead; i++)
            env.Run(() => ArchBishopSkills.DupleLight(env.Map, p, mob, 10, 0x10, env.Clock.NowMs)); // BF_SHORT
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
        var hp2 = Combat.Hp(mob);
        env.Run(() => ArchBishopSkills.DupleLight(env.Map, p, mob, 10, 0x40, env.Clock.NowMs)); // BF_LONG: nothing
        env.Advance(1000);
        Assert.Equal(hp2, Combat.Hp(mob));
    }

    // ---- 2026-12-15 third-job leftovers ----

    [Fact]
    public void LaudaRamusRaisesCriticalDamageAndAncillaAddsItsSpRegen()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var skillSp = NaturalHeal.Values(p).SkillSp;
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchBishopSc.LaudaRamus, 100, 4, 60_000));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ArchBishopSc.Ancilla, 100, 1, 60_000));
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        Assert.Equal(20, p.Status.Bonus.CritAtkRate); // 5 * lv (status.cpp:4861-4862)
        Assert.Equal(30, p.Sc.Get(ArchBishopSc.Ancilla)!.Val2);
        Assert.Equal(skillSp, NaturalHeal.Values(p).SkillSp); // + val2 / 100 = 30 / 100 = 0 (status.cpp:5317-5319)
    }

    [Fact]
    public void EpiclesisRevealsCloakingExceedNewMoonAndShadowForm()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var ally = env.AddPlayer(12, 12, out _, job: JobArchBishop, baseLv: 50);
        env.Run(() => StatusChange.ScStart1(env.Map, ally, ally, GuillotineCrossSc.CloakingExceed, 100, 1, 600_000));
        env.Run(() => StatusChange.ScStart1(env.Map, ally, ally, StarEmperorSc.NewMoon, 100, 1, 600_000));
        env.Run(() => StatusChange.ScStart1(env.Map, ally, ally, ShadowChaserSc.ShadowForm, 100, 0, 600_000)); // lv 0: 100 % (skill.cpp:7357)
        Assert.True(ally.Sc.Has(GuillotineCrossSc.CloakingExceed) && ally.Sc.Has(StarEmperorSc.NewMoon));
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_EPICLESIS)!.CastEndPos2(env.Map, p, 12, 12, 5, env.Clock.NowMs, 0));
        env.Advance(5500); // the 5th second (skill.cpp:7350-7359)
        Assert.False(ally.Sc.Has(GuillotineCrossSc.CloakingExceed));
        Assert.False(ally.Sc.Has(StarEmperorSc.NewMoon));
        Assert.False(ally.Sc.Has(ShadowChaserSc.ShadowForm));
    }

    [Fact]
    public void KaiteBouncesHighnessHealBackToTheCaster()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var t = env.AddPlayer(12, 10, out _, job: JobArchBishop, baseLv: 50);
        p.Character.Hp = 1;
        t.Character.Hp = 1;
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, MagicReflect.ScKaite, 100, 1, 60_000)); // val2 = 1 + 1 / 5 = 1
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_HIGHNESSHEAL)!.CastEndNoDamageId(env.Map, p, t, 5, env.Clock.NowMs, 0));
        Assert.Equal(1, t.Character.Hp);        // highnessheal.cpp:31-38: the heal goes to the caster
        Assert.True(p.Character.Hp > 1);
        Assert.False(t.Sc.Has(MagicReflect.ScKaite)); // the last bounce ends it
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, MagicReflect.ScKaite, 100, 5, 60_000));
        var hp = p.Character.Hp;
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_HIGHNESSHEAL)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(hp, p.Character.Hp); // on yourself under Kaite the heal is voided
        Assert.Equal(1, p.Sc.Get(MagicReflect.ScKaite)!.Val2); // 1 + 5 / 5 = 2, one used
    }

    [Fact]
    public void HealOnAnImmuneTargetHealsNothing()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var t = env.AddPlayer(12, 10, out _, job: JobArchBishop, baseLv: 50);
        t.Character.Hp = 1;
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, 158 /* SC_HERMODE */, 100, 1, 60_000)); // status_isimmune = 100
        env.Run(() => SkillImpls.Get(ArchBishopSkills.AB_HIGHNESSHEAL)!.CastEndNoDamageId(env.Map, p, t, 5, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(SkillIds.AL_HEAL)!.CastEndNoDamageId(env.Map, p, t, 10, env.Clock.NowMs, 0));
        Assert.Equal(1, t.Character.Hp); // highnessheal.cpp:25-26, heal.cpp:21-22
    }

    [Fact]
    public void ImmuneTargetsShowTargetedMagicAsAMiss()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var t = env.AddPlayer(12, 10, out var client, job: JobArchBishop, baseLv: 50);
        var hp = t.Character.Hp;
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, 158 /* SC_HERMODE */, 100, 1, 60_000));
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, t, ArchBishopSkills.AB_ADORAMUS, 10, env.Clock.NowMs, 0));
        Assert.Equal(hp, t.Character.Hp); // skill.cpp:4199-4206
        Assert.False(t.Sc.Has(ArchBishopSc.Adoramus));
        Assert.Contains(client.Of<RoServer.Protocol.ZcNotifySkill>(), n => n.SkillId == ArchBishopSkills.AB_ADORAMUS && n.Damage == 0 && n.Count == 1);
    }

    [Fact]
    public void CriticalWoundAndDeathHurtCutSkillHeals()
    {
        var env = new SkillEnv();
        var p = Bishop(env, 10, 10);
        var t = env.AddPlayer(12, 10, out _, job: JobArchBishop, baseLv: 50);
        int HealOn() => MagicAttack.Heal(Combat.Side(p), Combat.Side(t), env.Data, new MapBattleRandom(new SeededRandom(1)), SkillIds.AL_HEAL, 10, heal: true);
        var full = HealOn();
        env.Run(() => StatusChange.ScStart1(env.Map, p, t, NpcSc.CriticalWound, 10000, 1, 60_000)); // val2 = 20
        env.Run(() => StatusChange.ScStart4(env.Map, p, t, GuillotineCrossSkills.ScDeathHurt, 10000, 1, 0, 1, 0, 60_000)); // target part
        var cw = t.Sc.Get(NpcSc.CriticalWound)!.Val2;
        Assert.Equal((int)(full * (double)((100 - (cw + 20)) / 100f)), HealOn()); // skill.cpp:747-760 (RENEWAL: a global multiplier)
    }
}
