using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Lord Knight and Paladin skills (Skills/LordKnightSkills.cs, Skills/PaladinSkills.cs) and their statuses.</summary>
public sealed class LordKnightPaladinSkillTests
{
    private sealed class ZeroRandom : IBattleRandom { public int Next(int n) => 0; }

    private static Player Trans(SkillEnv env, int x, int y, short job, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99, dex: 99);
        env.Run(() => p.Status = env.Data.Status.Calc(p));
        return p;
    }

    private static Player LordKnight(SkillEnv env, int x, int y, out FakeClient client) => Trans(env, x, y, 4008 /* JOB_LORD_KNIGHT */, out client);
    private static Player Paladin(SkillEnv env, int x, int y, out FakeClient client) => Trans(env, x, y, 4015 /* JOB_PALADIN */, out client);

    private static void Self(SkillEnv env, Unit p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv, int mflag = 0)
    {
        var r = 100;
        env.Run(() => SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, mflag));
        return r;
    }

    [Fact]
    public void EveryLordKnightAndPaladinSkillIsRegistered()
    {
        foreach (var id in new[] { 355, 356, 357, 358, 359, 397, 398, 399, 367, 368, 369, 480 })
            Assert.NotNull(SkillImpls.Get(id));
    }

    [Fact]
    public void AuraBladeAddsAtkByBaseLevel()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        Self(env, p, LordKnightSkills.LK_AURABLADE, 5);
        Assert.True(p.Sc.Has(LordKnightSc.AuraBlade));
        Assert.Equal((3 + 5) * 99, LordKnightSkills.AuraBlade(Combat.Side(p)));
    }

    [Fact]
    public void ParryingBlocksWeaponHits()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out var client);
        Self(env, p, LordKnightSkills.LK_PARRYING, 10);
        Assert.Equal(50, p.Sc.Get(LordKnightSc.Parrying)!.Val2); // 20 + 3 * 10
        Assert.True(env.Run(() => LordKnightSkills.Parry(p, 0x0001 | 0x0010, 0, new ZeroRandom())));
        Assert.False(env.Run(() => LordKnightSkills.Parry(p, 0x0002, 0, new ZeroRandom()))); // magic is not parried
        Assert.False(env.Run(() => LordKnightSkills.Parry(p, 0x0001, 485 /* WS_CARTTERMINATION */, new ZeroRandom())));
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == LordKnightSkills.LK_PARRYING);
    }

    [Fact]
    public void ConcentrationRaisesAtkAndHitAndLowersDef()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        var hit = p.Status.Hit;
        Self(env, p, LordKnightSkills.LK_CONCENTRATION, 5);
        var e = p.Sc.Get(LordKnightSc.Concentration)!;
        Assert.Equal((15, 50, 15), (e.Val2, e.Val3, e.Val4));
        Assert.Equal(hit + 50, p.Status.Hit);
        Assert.Equal(100 + 15, StatusChangeCalc.AtkPercent(p.Sc));
        Assert.True(p.Sc.Has(Sc.Endure));
        env.Run(() => StatusChange.End(env.Map, p, LordKnightSc.Concentration));
        Assert.False(p.Sc.Has(Sc.Endure));
    }

    [Fact]
    public void TensionRelaxSitsAndEndsOnStanding()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        Self(env, p, LordKnightSkills.LK_TENSIONRELAX, 1);
        var e = p.Sc.Get(LordKnightSc.TensionRelax)!;
        Assert.Equal(12, e.Val2);
        Assert.Equal(-1, e.Total); // infinite to the client
        Assert.True(Sitting.IsSitting(p));
        env.Run(() => Sitting.StandUp(env.Map, p));
        Assert.False(p.Sc.Has(LordKnightSc.TensionRelax));
    }

    [Fact]
    public void BerserkHealsTriplesHpAndDropsToHundredAtTheEnd()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        var maxHp = p.Status.MaxHp;
        p.Character.Hp = maxHp / 2;
        Self(env, p, LordKnightSkills.LK_BERSERK, 1);
        Assert.True(p.Sc.Has(LordKnightSc.Berserk));
        Assert.Equal(maxHp * 3, p.Status.MaxHp);
        Assert.Equal(p.Status.MaxHp, p.Character.Hp);
        Assert.Equal(0, p.Character.Sp);
        Assert.Equal((0, 0, 0), (p.Status.Def, p.Status.Def2, p.Status.Mdef));
        Assert.Equal(5 * p.Status.MaxHp / 100, p.Sc.Get(LordKnightSc.Berserk)!.Val2);
        Assert.Equal(15, StatusChangeCalc.AspdFixed(p.Sc));
        Assert.True(p.Sc.Get(Sc.Endure) is { Val4: 1 });
        env.Advance(10_000); // the first 5% drain
        Assert.True(p.Character.Hp < p.Status.MaxHp);
        env.Run(() => StatusChange.End(env.Map, p, LordKnightSc.Berserk));
        Assert.Equal(100, p.Character.Hp);
        Assert.False(p.Sc.Has(Sc.Endure));
        Assert.True(p.Sc.Get(LordKnightSc.Regeneration) is { Val4: 3 }); // no HP / SP regen afterwards
    }

    [Fact]
    public void SpiralPierceRatioAndAnkleSnare()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal(100 + 50 + 250, Ratio(env, p, mob, LordKnightSkills.LK_SPIRALPIERCE, 5));
        env.Run(() => SkillImpls.Get(LordKnightSkills.LK_SPIRALPIERCE)!.ApplyAdditionalEffects(env.Map, p, mob, 5, env.Clock.NowMs, 1, DamageLevel.Def));
        Assert.True(mob.Sc.Has(Sc.Ankle));
    }

    [Fact]
    public void HeadCrushFailsOnBosses()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out var client);
        var boss = env.AddMob("BAPHOMET", 11, 10);
        var hp = boss.Hp;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, boss, LordKnightSkills.LK_HEADCRUSH, 5, env.Clock.NowMs, 0));
        Assert.Equal(hp, boss.Hp);
        Assert.Contains(client.Of<ZcAckTouseskill>(), f => f.SkillId == LordKnightSkills.LK_HEADCRUSH);
        Assert.Equal(100 + 200, Ratio(env, p, boss, LordKnightSkills.LK_HEADCRUSH, 5));
    }

    [Fact]
    public void JointBeatBreaksStackAndTheNeckDoubles()
    {
        var env = new SkillEnv();
        var p = LordKnight(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 11, 10);
        Assert.Equal(100, Ratio(env, p, mob, LordKnightSkills.LK_JOINTBEAT, 5)); // 100 + 50 - 50
        Assert.Equal(200, Ratio(env, p, mob, LordKnightSkills.LK_JOINTBEAT, 5, LordKnightSkills.BreakNeck));
        var speed = mob.Status.Speed;
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, mob, LordKnightSc.JointBeat, 10000, 5, LordKnightSkills.BreakAnkle, p.Id, 0, 30_000,
            ScStart.NoAvoid)));
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, mob, LordKnightSc.JointBeat, 10000, 5, LordKnightSkills.BreakWaist, p.Id, 0, 30_000,
            ScStart.NoAvoid)));
        Assert.Equal(LordKnightSkills.BreakAnkle | LordKnightSkills.BreakWaist, mob.Sc.Get(LordKnightSc.JointBeat)!.Val2);
        Assert.True(mob.Status.Speed > speed);
        Assert.Equal(100 - 25, StatusChangeCalc.AtkPercent(mob.Sc));
        // the neck bleeds and cannot take new breaks
        Assert.True(env.Run(() => StatusChange.Start(env.Map, p, mob, LordKnightSc.JointBeat, 10000, 5, LordKnightSkills.BreakNeck, p.Id, 0, 30_000,
            ScStart.NoAvoid)));
        Assert.True(mob.Sc.Has(Sc.Bleeding));
        Assert.False(env.Run(() => StatusChange.Start(env.Map, p, mob, LordKnightSc.JointBeat, 10000, 5, LordKnightSkills.BreakWrist, p.Id, 0, 30_000,
            ScStart.NoAvoid)));
        Assert.Equal(200, Ratio(env, p, mob, LordKnightSkills.LK_JOINTBEAT, 5));
    }

    [Fact]
    public void PressureAndShieldChainRatios()
    {
        var env = new SkillEnv();
        var p = Paladin(env, 10, 10, out _);
        var mob = env.AddMob("PORING", 12, 10);
        Assert.Equal(100 - 100 + 500 + 750, Ratio(env, p, mob, PaladinSkills.PA_PRESSURE, 5));
        Assert.Equal(-100 + 300 + 1000, Ratio(env, p, mob, PaladinSkills.PA_SHIELDCHAIN, 5)); // no shield
        Assert.Equal(0, PaladinSkills.ShieldChainAdd(p, 5, new ZeroRandom()));
        Assert.Equal(100 + 40, Ratio(env, p, mob, PaladinSkills.PA_SACRIFICE, 5));
    }

    [Fact]
    public void SacrificeTurnsFiveAttacksIntoMartyrsReckoning()
    {
        var env = new SkillEnv();
        var p = Paladin(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        Self(env, p, PaladinSkills.PA_SACRIFICE, 5);
        Assert.Equal(5, p.Sc.Get(PaladinSc.Sacrifice)!.Val2);
        var hp = p.Character.Hp;
        env.Run(() => Combat.BattleWeaponAttack(env.Map, p, mob, env.Clock.NowMs));
        Assert.Equal(4, p.Sc.Get(PaladinSc.Sacrifice)!.Val2);
        Assert.Equal(hp - p.Status.MaxHp * 9 / 100, p.Character.Hp);
        Assert.Contains(client.Of<ZcNotifySkill>(), s => s.SkillId == PaladinSkills.PA_SACRIFICE);
    }

    [Fact]
    public void GospelPlacesItsUnitHoldsTheCasterAndTogglesOff()
    {
        var env = new SkillEnv();
        var p = Paladin(env, 10, 10, out _);
        Self(env, p, PaladinSkills.PA_GOSPEL, 10);
        var e = p.Sc.Get(PaladinSc.Gospel)!;
        Assert.Equal(SkillFlag.BctSelf, e.Val4);
        var g = SkillUnits.Group(env.Map, e.Val3)!;
        Assert.Equal(33, g.Units.Count);
        Assert.False(Combat.CanMove(p, env.Clock.NowMs));
        Assert.True(PaladinSkills.BlocksSkill(p, SkillIds.AL_HEAL));
        // a casting Gospel is not replaced by an enemy's
        Assert.False(env.Run(() => StatusChange.ScStart4(env.Map, p, p, PaladinSc.Gospel, 100, 1, 0, 0, SkillFlag.BctEnemy, 20_000)));
        var sp = p.Character.Sp;
        env.Advance(10_000);
        Assert.Equal(sp - 35, p.Character.Sp);
        Self(env, p, PaladinSkills.PA_GOSPEL, 10); // cast again: ends it
        Assert.False(p.Sc.Has(PaladinSc.Gospel));
        Assert.Null(SkillUnits.Group(env.Map, g.GroupId));
    }

    [Fact]
    public void EnemyGospelSlowsAndGospelBuffsApply()
    {
        var env = new SkillEnv();
        var p = Paladin(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        var speed = mob.Status.Speed;
        Assert.True(env.Run(() => StatusChange.ScStart4(env.Map, p, mob, PaladinSc.Gospel, 100, 1, 0, 0, SkillFlag.BctEnemy, 20_000)));
        Assert.True(mob.Status.Speed > speed);
        var (hit, maxHp, str) = (p.Status.Hit, p.Status.MaxHp, p.Status.Str);
        env.Run(() =>
        {
            StatusChange.ScStart1(env.Map, p, p, PaladinSc.IncHit, 100, 50, 10_000);
            StatusChange.ScStart1(env.Map, p, p, PaladinSc.IncMhpRate, 100, 100, 10_000);
            StatusChange.ScStart1(env.Map, p, p, PaladinSc.IncAllStatus, 100, 20, 10_000);
        });
        Assert.True(p.Status.Hit >= hit + 50); // + INCALLSTATUS DEX adds HIT too
        Assert.True(p.Status.MaxHp >= maxHp * 2);
        Assert.Equal(str + 20, p.Status.Str);
    }
}
