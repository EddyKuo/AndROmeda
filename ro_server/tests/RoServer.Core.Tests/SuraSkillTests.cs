using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// Sura skills (Skills/SuraSkills.cs). Expected values follow rathena src/map/skills/acolyte/*.cpp, skill.cpp,
/// status.cpp and battle.cpp (commit 1c33058) as cited in that file.
/// </summary>
public sealed class SuraSkillTests
{
    private const short JobSura = 4070;

    private static Player Sura(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: JobSura, baseLv: 99, dex: 99);
        p.Character.JobLevel = 50;
        p.Character.Agi = 90;
        p.Character.Str = 90;
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("AL_") || s.Name.StartsWith("MO_") || s.Name.StartsWith("SR_")))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); p.Status = env.Data.Status.Calc(p); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 2000;
        return p;
    }

    private static Player Sura(SkillEnv env, int x, int y) => Sura(env, x, y, out _);

    private static void Spheres(SkillEnv env, Player p, int n, int max = 15) =>
        env.Run(() => { for (var i = 0; i < n; i++) SpiritBalls.Add(env.Map, p, 600_000, max); });

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv, int mflag = 0)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref ratio, mflag);
        return ratio;
    }

    [Fact]
    public void TripleAttackOpensDragonComboThenFallenEmpireThenTheFinishers()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => Combo.Run(env.Map, p, p, mob, SkillIds.MO_TRIPLEATTACK, 10, env.Clock.NowMs));
        Assert.Equal(SkillIds.MO_TRIPLEATTACK, p.Sc.Get(MonkSc.Combo)!.Val1);
        Assert.Contains(client.Of<ZcSkillinfoUpdate2>(), u => u.SkillId == SuraSkills.SR_DRAGONCOMBO);
        // Fallen Empire needs the Dragon Combo window (skill.cpp:8841-8844)
        Assert.False(SkillImpls.Get(SuraSkills.SR_FALLENEMPIRE)!.CheckCastBegin(env.Map, p, 10));
        env.Run(() => Combo.Run(env.Map, p, p, mob, SuraSkills.SR_DRAGONCOMBO, 10, env.Clock.NowMs));
        Assert.Equal(SuraSkills.SR_DRAGONCOMBO, p.Sc.Get(MonkSc.Combo)!.Val1);
        Assert.True(SkillImpls.Get(SuraSkills.SR_FALLENEMPIRE)!.CheckCastBegin(env.Map, p, 10));
        Assert.Equal(2, Combo.IsCombo(SuraSkills.SR_FALLENEMPIRE));
        env.Run(() => Combo.Run(env.Map, p, p, mob, SuraSkills.SR_FALLENEMPIRE, 10, env.Clock.NowMs));
        Assert.Equal(SuraSkills.SR_FALLENEMPIRE, p.Sc.Get(MonkSc.Combo)!.Val1);
        Assert.Contains(client.Of<ZcSkillinfoUpdate2>(), u => u.SkillId == SuraSkills.SR_GATEOFHELL);
        // in the Fallen Empire window: Gate of Hell is 800% a level instead of 500%, instant, 10% cheaper
        Assert.Equal(800 * 10, Ratio(env, p, mob, SuraSkills.SR_GATEOFHELL, 10));
        var cast = 1000;
        SkillImpls.Get(SuraSkills.SR_GATEOFHELL)!.BeforeCast(env.Map, p, mob, 10, ref cast);
        Assert.Equal(-1, cast);
        var gate = env.Data.Skills.Get(SuraSkills.SR_GATEOFHELL)!;
        Assert.Equal(gate.Require.Sp[9] - gate.Require.Sp[9] * 10 / 100, UnitSkill.Requirement(p, gate, 10).Sp);
        env.Run(() => StatusChange.End(env.Map, p, MonkSc.Combo));
        Assert.Equal(500 * 10, Ratio(env, p, mob, SuraSkills.SR_GATEOFHELL, 10));
    }

    [Fact]
    public void FallenEmpireInTheComboTargetsTheComboTarget()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => Combo.Run(env.Map, p, p, mob, SuraSkills.SR_DRAGONCOMBO, 10, env.Clock.NowMs));
        var fe = env.Data.Skills.Get(SuraSkills.SR_FALLENEMPIRE)!;
        Assert.Equal(mob.Id, env.Run(() => Combo.Target(env.Map, p, p.Id, fe, 10)));
    }

    [Fact]
    public void TigerCannonHitsHarderAfterFallenEmpire()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        var plain = Ratio(env, p, mob, SuraSkills.SR_TIGERCANNON, 10);
        var combo = Ratio(env, p, mob, SuraSkills.SR_TIGERCANNON, 10, 8);
        var hp = p.Status.MaxHp * (10 + 20) / 100;
        var sp = p.Status.MaxSp * (5 + 10) / 100;
        Assert.Equal(-100 + (hp + sp) / 4 + 100, plain);
        Assert.Equal(-100 + (hp + sp) / 2 + 100, combo);
        // the after-critical addition: level x 500 in the combo, x 240 outside it, plus target level x 40
        Assert.Equal(10 * 240 + Combat.Side(mob).Level * 40, SuraSkills.AfterCritAdd(Combat.Side(p), Combat.Side(mob), SuraSkills.SR_TIGERCANNON, 10, 0));
        Assert.Equal(10 * 500 + Combat.Side(mob).Level * 40, SuraSkills.AfterCritAdd(Combat.Side(p), Combat.Side(mob), SuraSkills.SR_TIGERCANNON, 10, 8));
        // used from the caster it hits around itself
        var mhp = Combat.Hp(mob);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SuraSkills.SR_TIGERCANNON, 10, env.Clock.NowMs, 0));
        env.Advance(2000);
        Assert.True(mob.IsDead || Combat.Hp(mob) < mhp);
    }

    [Fact]
    public void RaisingDragonRaisesTheSphereLimitAndMaxHp()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var (maxHp, maxSp) = (p.Status.MaxHp, p.Status.MaxSp);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_RAISINGDRAGON)!.CastEndNoDamageId(env.Map, p, p, 10, env.Clock.NowMs, 0));
        Assert.Equal(15, p.SkillState.SpiritBall);
        Assert.True(p.Sc.Has(MonkSc.ExplosionSpirits));
        Assert.Equal(10, p.Sc.Get(SuraSc.RaisingDragon)!.Val1);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.InRange(p.Status.MaxHp, maxHp + maxHp * 10 / 100 - 1, maxHp + maxHp * 10 / 100 + 1);
        Assert.InRange(p.Status.MaxSp, maxSp + maxSp * 10 / 100 - 1, maxSp + maxSp * 10 / 100 + 1);
        // Call Spirits can go past its level while it lasts (skill.cpp:8406-8409)
        env.Run(() => SpiritBalls.Del(env.Map, p, 10));
        Assert.True(MonkSkills.CheckCastBegin(p, env.Data.Skills.Get(SkillIds.MO_CALLSPIRITS)!, 5));
        // it ends at 1000 HP or less, leaving at most 5 spheres
        Spheres(env, p, 5);
        env.Run(() => Combat.StatusDamage(env.Map, null, p, p.Character.Hp - 900, 0));
        Assert.False(p.Sc.Has(SuraSc.RaisingDragon));
        Assert.Equal(5, p.SkillState.SpiritBall);
        Assert.False(p.Sc.Has(MonkSc.ExplosionSpirits));
    }

    [Fact]
    public void GentleTouchStatusesChangeTheStatus()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var (watk, maxHp) = (p.Status.Watk, p.Status.MaxHp);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_GENTLETOUCH_CHANGE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var gc = p.Sc.Get(SuraSc.GtChange)!;
        Assert.Equal((40, p.Status.Agi * 5 / 60), (gc.Val2, gc.Val3));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.Equal(40, StatusChangeCalc.Watk(p.Sc, 0)); // status_calc_watk (no weapon here: it lands on the left hand)
        _ = watk;
        // Revitalize ends Change (EndOnStart) and raises max HP by 2% a level
        env.Run(() => SkillImpls.Get(SuraSkills.SR_GENTLETOUCH_REVITALIZE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(SuraSc.GtChange));
        Assert.Equal((10, 200, 100), (p.Sc.Get(SuraSc.GtRevitalize)!.Val2, p.Sc.Get(SuraSc.GtRevitalize)!.Val3, p.Sc.Get(SuraSc.GtRevitalize)!.Val4));
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        Assert.InRange(p.Status.MaxHp, maxHp + maxHp * 10 / 100 - 1, maxHp + maxHp * 10 / 100 + 1);
        Assert.Equal(100, SuraSkills.TargetDef1(p));
        env.Run(() => SkillImpls.Get(SuraSkills.SR_GENTLETOUCH_ENERGYGAIN)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(35, p.Sc.Get(SuraSc.GtEnergyGain)!.Val2);
    }

    [Fact]
    public void EnergyGainGivesSpheresWhenHit()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, SuraSc.GtEnergyGain, 100, 5, 60_000));
        for (var i = 0; i < 40 && p.SkillState.SpiritBall == 0; i++)
            env.Run(() => SuraSkills.EnergyGainOnHit(p, 0x11, new MapBattleRandom(env.Map.Random)));
        Assert.True(p.SkillState.SpiritBall > 0);
        // magic does not count
        env.Run(() => SpiritBalls.Del(env.Map, p, p.SkillState.SpiritBall));
        for (var i = 0; i < 40; i++) env.Run(() => SuraSkills.EnergyGainOnHit(p, 0x12, new MapBattleRandom(env.Map.Random)));
        Assert.Equal(0, p.SkillState.SpiritBall);
    }

    [Fact]
    public void CursedCircleLocksEnemiesAndFreesThemWhenItEnds()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10, out var client);
        var a = env.AddMob("ORK_WARRIOR", 11, 10);
        var b = env.AddMob("ORK_WARRIOR", 9, 10);
        Spheres(env, p, 5);
        Assert.True(MonkSkills.CheckCastBegin(p, env.Data.Skills.Get(SuraSkills.SR_CURSEDCIRCLE)!, 5));
        Assert.Equal(5, p.SkillState.SpiritBallOld);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_CURSEDCIRCLE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.True(a.Sc.Has(SuraSc.CursedCircleTarget));
        Assert.True(b.Sc.Has(SuraSc.CursedCircleTarget));
        Assert.Equal(2, p.Sc.Get(SuraSc.CursedCircleAtker)!.Val2);
        Assert.Equal(3, p.SkillState.SpiritBall); // one sphere per locked target
        Assert.True(a.Sc.CantMove > 0 && a.Sc.CantCast > 0);
        // any other no-damage skill ends it and frees the targets
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, SuraSkills.SR_GENTLETOUCH_ENERGYGAIN, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(SuraSc.CursedCircleAtker));
        Assert.False(a.Sc.Has(SuraSc.CursedCircleTarget));
        Assert.Contains(client.Of<ZcBladestop>(), f => f.Flag == 0);
    }

    [Fact]
    public void LightningWalkDodgesARangedHitAndStepsToTheAttacker()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var archer = env.AddMob("ORC_ARCHER", 16, 10);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_LIGHTNINGWALK)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(50 / 2 + 40 + 25, p.Sc.Get(SuraSc.LightningWalk)!.Val1);
        Assert.False(env.Run(() => SuraSkills.LightningWalk(archer, p, 0x11, new FixedRandom(0)))); // short range: no
        Assert.True(env.Run(() => SuraSkills.LightningWalk(archer, p, 0x41, new FixedRandom(0))));
        Assert.Equal((15, 10), (p.X, p.Y));
        Assert.False(p.Sc.Has(SuraSc.LightningWalk));
    }

    /// <summary>knucklearrow.cpp:20-24: the wall hit adds pc_getpercentweight of a player target (Status/WeightStatus.Percent).</summary>
    [Fact]
    public void KnuckleArrowWallHitAddsTheTargetsWeightPercent()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var q = env.AddPlayer(15, 10, out _, baseLv: 150);
        p.Character.BaseLevel = 150; // RE_LVL_DMOD(150) leaves the ratio as it is
        q.Status.MaxWeight = 1000;
        q.Status.Weight = 0;
        var none = Ratio(env, p, q, SuraSkills.SR_KNUCKLEARROW, 10, 4);
        q.Status.Weight = 455;
        Assert.Equal(none + 45, Ratio(env, p, q, SuraSkills.SR_KNUCKLEARROW, 10, 4));
        q.Status.MaxWeight = 0; // max(max_weight, 1)
        q.Status.Weight = 3;
        Assert.Equal(none + 300, Ratio(env, p, q, SuraSkills.SR_KNUCKLEARROW, 10, 4));
    }

    [Fact]
    public void KnuckleArrowSlidesAndHitsAgainAgainstAWall()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 15, 10);
        Assert.Equal(400 + 100 * 10, Ratio(env, p, mob, SuraSkills.SR_KNUCKLEARROW, 10) - 100);
        Assert.Equal(150 * 10 + Combat.Side(mob).Level * 5, Ratio(env, p, mob, SuraSkills.SR_KNUCKLEARROW, 10, 4));
        env.Run(() => SkillImpls.Get(SuraSkills.SR_KNUCKLEARROW)!.CastEndDamageId(env.Map, p, mob, 10, env.Clock.NowMs, 0));
        Assert.Equal((14, 10), (p.X, p.Y)); // one cell next to the target
        Assert.Contains(SkillTimers.Of(p), e => e.SkillId == SuraSkills.SR_KNUCKLEARROW);
        var hp = Combat.Hp(mob);
        env.Advance(1500); // the hit 300 ms later, then the damage after the attack motion
        Assert.True(mob.IsDead || Combat.Hp(mob) < hp);
    }

    [Fact]
    public void FlashComboRunsDragonComboFallenEmpireAndTigerCannon()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10, out var client);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_FLASHCOMBO)!.CastEndNoDamageId(env.Map, p, mob, 5, env.Clock.NowMs, 0));
        Assert.Equal(120, p.Sc.Get(SuraSc.FlashCombo)!.Val2);
        Assert.Equal(env.Clock.NowMs + 1250, p.CanActTick);
        env.Advance(1500);
        var used = client.Of<ZcNotifySkill>().Select(f => (int)f.SkillId).ToHashSet();
        Assert.Contains(SuraSkills.SR_DRAGONCOMBO, used);
        Assert.True(mob.IsDead || used.Contains(SuraSkills.SR_FALLENEMPIRE));
    }

    [Fact]
    public void CrescentElbowReturnsShortRangeHits()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var mob = env.AddMob("ORK_WARRIOR", 11, 10);
        env.Run(() => SkillImpls.Get(SuraSkills.SR_CRESCENTELBOW)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(25 + 50 + 25, p.Sc.Get(SuraSc.CrescentElbow)!.Val2);
        Assert.False(SkillImpls.Get(SuraSkills.SR_CRESCENTELBOW)!.CheckCastBegin(env.Map, p, 5)); // USESKILL_FAIL_DUPLICATE
        var mhp = Combat.Hp(mob);
        var tries = 0;
        while (p.Sc.Has(SuraSc.CrescentElbow) && tries++ < 50)
            env.Run(() => SuraSkills.CrescentElbowReturn(env.Map, mob, p, 100, 0x11, env.Clock.NowMs));
        Assert.False(p.Sc.Has(SuraSc.CrescentElbow));
        Assert.True(mob.IsDead || Combat.Hp(mob) < mhp);
    }

    [Fact]
    public void AssimilatePowerTakesTheCastersSpheresForSp()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        Spheres(env, p, 4);
        p.Character.Sp = 100;
        env.Run(() => SkillImpls.Get(SuraSkills.SR_ASSIMILATEPOWER)!.CastEndNoDamageId(env.Map, p, p, 1, env.Clock.NowMs, 0));
        Assert.Equal(0, p.SkillState.SpiritBall);
        Assert.Equal(100 + p.Character.MaxSp * 4 / 100, p.Character.Sp);
    }

    [Fact]
    public void GentleTouchCureHealsAndIsUsableWhileStunned()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        p.Character.Hp = 100;
        env.Run(() => SkillImpls.Get(SuraSkills.SR_GENTLETOUCH_CURE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.Equal(Math.Min(p.Character.MaxHp, 100 + 600 + p.Character.MaxHp * 5 / 100), p.Character.Hp);
        env.Run(() => StatusChange.ScStart1(env.Map, null, p, Sc.Stun, 100, 1, 5000));
        Assert.True(p.Sc.CantCast > 0);
        Spheres(env, p, 1); // SpiritSphereCost 1
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, SuraSkills.SR_GENTLETOUCH_CURE, 5)));
    }

    [Fact]
    public void SuraComboSkillsHaveTheAgiDexDelay()
    {
        var env = new SkillEnv();
        var p = Sura(env, 10, 10);
        var s = env.Data.Skills.Get(SuraSkills.SR_DRAGONCOMBO)!;
        var st = p.Status;
        var expected = (s.GetDelay(10) == 0 ? 1000 : s.GetDelay(10)) - 4 * st.Agi - 2 * st.Dex;
        Assert.Equal(Math.Max(expected, 0), UnitSkill.DelayFix(env.Data, p, s, 10));
    }

    private sealed class FixedRandom(int v) : IBattleRandom
    {
        public int Next(int max) => Math.Min(v, Math.Max(max - 1, 0));
    }
}
