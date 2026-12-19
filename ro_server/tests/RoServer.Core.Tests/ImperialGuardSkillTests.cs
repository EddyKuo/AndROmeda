using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Imperial Guard skills (Skills/ImperialGuardSkills.cs). Expected values follow rathena src/map/skills/swordman/*.cpp,
/// status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class ImperialGuardSkillTests
{
    private const short JobImperialGuard = 4258;
    private const int RcFormless = 0, RcPlant = 3, RcInsect = 4;

    private static Player ImperialGuard(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobImperialGuard, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['I', 'G', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    private static BattleUnit Side(Unit u, int level, int pow = 0, int spl = 0, int race = RcFormless) =>
        new(u, BlType.Pc, new StatusData { Pow = pow, Spl = spl }, level, race, 0, 1, 1);

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, 0);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (ImperialGuardSkills.IG_GUARD_STANCE, "IG_GUARD_STANCE"), (ImperialGuardSkills.IG_GUARDIAN_SHIELD, "IG_GUARDIAN_SHIELD"),
                     (ImperialGuardSkills.IG_REBOUND_SHIELD, "IG_REBOUND_SHIELD"), (ImperialGuardSkills.IG_SHIELD_MASTERY, "IG_SHIELD_MASTERY"),
                     (ImperialGuardSkills.IG_SPEAR_SWORD_M, "IG_SPEAR_SWORD_M"), (ImperialGuardSkills.IG_ATTACK_STANCE, "IG_ATTACK_STANCE"),
                     (ImperialGuardSkills.IG_ULTIMATE_SACRIFICE, "IG_ULTIMATE_SACRIFICE"), (ImperialGuardSkills.IG_HOLY_SHIELD, "IG_HOLY_SHIELD"),
                     (ImperialGuardSkills.IG_GRAND_JUDGEMENT, "IG_GRAND_JUDGEMENT"), (ImperialGuardSkills.IG_JUDGEMENT_CROSS, "IG_JUDGEMENT_CROSS"),
                     (ImperialGuardSkills.IG_SHIELD_SHOOTING, "IG_SHIELD_SHOOTING"), (ImperialGuardSkills.IG_OVERSLASH, "IG_OVERSLASH"),
                     (ImperialGuardSkills.IG_CROSS_RAIN, "IG_CROSS_RAIN"), (ImperialGuardSkills.IG_RADIANT_SPEAR, "IG_RADIANT_SPEAR"),
                     (ImperialGuardSkills.IG_IMPERIAL_CROSS, "IG_IMPERIAL_CROSS"), (ImperialGuardSkills.IG_IMPERIAL_PRESSURE, "IG_IMPERIAL_PRESSURE"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(ImperialGuardSc.GuardStance, sc.IdOf("GUARD_STANCE"));
        Assert.Equal(ImperialGuardSc.AttackStance, sc.IdOf("ATTACK_STANCE"));
        Assert.Equal(ImperialGuardSc.GuardianS, sc.IdOf("GUARDIAN_S"));
        Assert.Equal(ImperialGuardSc.ReboundS, sc.IdOf("REBOUND_S"));
        Assert.Equal(ImperialGuardSc.HolyS, sc.IdOf("HOLY_S"));
        Assert.Equal(ImperialGuardSc.UltimateS, sc.IdOf("ULTIMATE_S"));
        Assert.Equal(ImperialGuardSc.SpearScar, sc.IdOf("SPEAR_SCAR"));
        Assert.Equal(ImperialGuardSc.ShieldPower, sc.IdOf("SHIELD_POWER"));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio. No player behind the side, so the masteries count 0.
    [Theory]
    [InlineData(ImperialGuardSkills.IG_GRAND_JUDGEMENT, 10, 0, 0, RcFormless, 30500)] // 100 - 100 + 250 + 15000 = 15250
    [InlineData(ImperialGuardSkills.IG_GRAND_JUDGEMENT, 10, 0, 0, RcPlant, 33700)] // + 100 + 1500
    [InlineData(ImperialGuardSkills.IG_JUDGEMENT_CROSS, 10, 0, 0, RcFormless, 39000)] // 19500
    [InlineData(ImperialGuardSkills.IG_JUDGEMENT_CROSS, 10, 0, 0, RcInsect, 42000)] // + 1500
    [InlineData(ImperialGuardSkills.IG_SHIELD_SHOOTING, 5, 0, 0, RcFormless, 37000)] // 1000 + 17500
    [InlineData(ImperialGuardSkills.IG_OVERSLASH, 10, 10, 0, RcFormless, 5340)] // 2600 + 70
    [InlineData(ImperialGuardSkills.IG_CROSS_RAIN, 10, 0, 0, RcFormless, 9000)] // 450 * 10
    [InlineData(ImperialGuardSkills.IG_RADIANT_SPEAR, 5, 0, 0, RcFormless, 18500)] // 3500 + 5750
    [InlineData(ImperialGuardSkills.IG_IMPERIAL_CROSS, 5, 0, 0, RcFormless, 16800)] // 1650 + 6750
    [InlineData(ImperialGuardSkills.IG_IMPERIAL_PRESSURE, 5, 0, 10, RcFormless, 34140)] // 3750 + 13250 + 70
    public void Ratios(int skillId, int lv, int pow, int spl, int race, int expected)
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        Assert.Equal(expected, Ratio(skillId, Side(mob, 200, pow, spl), Side(mob, 99, race: race), lv));
    }

    [Fact]
    public void SpearScarAndHolyShieldRaiseTheirSkills()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, ImperialGuardSc.SpearScar, 100, 5, 60000));
        Assert.Equal(2 * (9250 + 1250), Ratio(ImperialGuardSkills.IG_RADIANT_SPEAR, Side(mob, 200), Side(mob, 99), 5)); // + 250 * lv
        Assert.Equal(2 * (8400 + 1600), Ratio(ImperialGuardSkills.IG_IMPERIAL_CROSS, Side(mob, 200), Side(mob, 99), 5)); // + 100 + 300 * lv
        env.Run(() => StatusChange.ScStart1(env.Map, mob, mob, ImperialGuardSc.HolyS, 100, 5, 60000));
        Assert.Equal(2 * 6500, Ratio(ImperialGuardSkills.IG_CROSS_RAIN, Side(mob, 200), Side(mob, 99), 10)); // 650 * lv
    }

    [Fact]
    public void StancesChangeDefAndAttackAndEndEachOther()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        var def = p.Status.Def;
        var patk = p.Status.Patk;
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_GUARD_STANCE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var guard = p.Sc.Get(ImperialGuardSc.GuardStance)!;
        Assert.Equal((300, 250), (guard.Val2, guard.Val3)); // 50 + 50 * 5 DEF, 50 * 5 ATK
        Assert.Equal(def + 300, p.Status.Def);
        Assert.Equal(-250, ImperialGuardSkills.Watk(p.Sc));
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_ATTACK_STANCE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(ImperialGuardSc.GuardStance)); // EndOnStart
        Assert.Equal(def - 200, p.Status.Def); // 40 * 5
        Assert.Equal(patk + 15, p.Status.Patk); // 3 * 5
        // toggled off when cast again
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_ATTACK_STANCE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(ImperialGuardSc.AttackStance));
    }

    [Fact]
    public void GuardianShieldTakesWeaponHitsUntilItBreaks()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_GUARDIAN_SHIELD)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var gs = p.Sc.Get(ImperialGuardSc.GuardianS)!;
        var barrier = p.Status.MaxHp * 30 / 100 * 125 / 100 + 15 * p.Status.Sta;
        Assert.Equal(barrier, gs.Val2);
        long damage = barrier - 10;
        env.Run(() => StatusDamage.Block(p, 0x0001, ref damage, 0));
        Assert.Equal(0, damage);
        Assert.Equal(10, gs.Val2);
        damage = 50;
        env.Run(() => StatusDamage.Block(p, 0x0001, ref damage, 0));
        Assert.Equal(40, damage); // only what the barrier could not hold
        Assert.False(p.Sc.Has(ImperialGuardSc.GuardianS));
    }

    [Fact]
    public void HolyShieldAndReboundShieldValues()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_HOLY_SHIELD)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var b = new BonusState();
        ImperialGuardSkills.PcBonus(p.Sc, b);
        Assert.Equal(15, b.SubEle[7]); // ELE_DARK, 5 + 2 * 5
        Assert.Equal(15, b.SubEle[9]); // ELE_UNDEAD
        Assert.Equal(15, b.MagicAtkEle[6]); // ELE_HOLY
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_REBOUND_SHIELD)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(50, ImperialGuardSkills.ReboundShield(p, 100)); // 10 * 5 % less
    }

    [Fact]
    public void ImperialPressureIsHolyUnderGuardStance()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        var src = Combat.Side(p);
        Assert.Equal(0, ImperialGuardSkills.Element(src, ImperialGuardSkills.IG_IMPERIAL_PRESSURE, 0));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ImperialGuardSc.GuardStance, 100, 1, -1));
        Assert.Equal(6, ImperialGuardSkills.Element(src, ImperialGuardSkills.IG_IMPERIAL_PRESSURE, 0));
        Assert.Equal(0, ImperialGuardSkills.Element(src, ImperialGuardSkills.IG_RADIANT_SPEAR, 0));
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(2, 5)]
    [InlineData(4, 7)]
    public void OverslashHitsMoreWithMoreEnemies(int count, int div)
    {
        var d = new DamageData { Div = 3, MiscFlag = count };
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 10, 10);
        SkillImpls.Get(ImperialGuardSkills.IG_OVERSLASH)!.ModifyDamageData(d, Side(mob, 200), Side(mob, 99), 10);
        Assert.Equal(div, d.Div);
    }

    [Fact]
    public void GrandJudgementGivesSpearScarAndHitsTheArea()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 12, 10);
        var near = env.AddMob("ORK_WARRIOR", 13, 11);
        var hp = Combat.Hp(near);
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, ImperialGuardSkills.IG_GRAND_JUDGEMENT, 1, env.Clock.NowMs, 0));
        env.Advance(500);
        Assert.True(p.Sc.Has(ImperialGuardSc.SpearScar));
        Assert.True(near.IsDead || Combat.Hp(near) < hp);
        Assert.Contains(client.Of<ZcNotifySkill>(), n => n.SkillId == ImperialGuardSkills.IG_GRAND_JUDGEMENT);
    }

    [Fact]
    public void CrossRainLeavesAUnitThatHits()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        var hp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndPos2(env.Map, p, 15, 10, ImperialGuardSkills.IG_CROSS_RAIN, 1, env.Clock.NowMs, 0));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == ImperialGuardSkills.IG_CROSS_RAIN);
        env.Advance(1000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void UltimateSacrificeAloneOnlyBuffsTheCaster()
    {
        var env = new SkillEnv();
        var p = ImperialGuard(env, 10, 10, out _);
        env.Run(() => SkillImpls.Get(ImperialGuardSkills.IG_ULTIMATE_SACRIFICE)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(ImperialGuardSc.UltimateS)); // no party: only the caster, HP kept
        Assert.True(p.Character.Hp > 1);
    }
}
