using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;

namespace RoServer.Core.Tests;

/// <summary>Royal Guard skills and Banishing Buster (Skills/RoyalGuardSkills.cs).</summary>
public sealed class RoyalGuardSkillTests
{
    private const short JobRoyalGuard = 4066;

    private static BattleUnit Side(Unit u, int level) => new(u, BlType.Pc, new StatusData(), level, 0, 0, 1, 1);

    [Theory]
    [InlineData(RoyalGuardSkills.LG_BANISHINGPOINT, 10, 99, 1000)] // 100 * 10
    [InlineData(RoyalGuardSkills.LG_RAYOFGENESIS, 5, 99, 1750)]    // 350 * 5
    [InlineData(RoyalGuardSkills.LG_OVERBRAND, 5, 99, 1750)]       // 350 * 5
    [InlineData(RoyalGuardSkills.LG_EARTHDRIVE, 5, 99, 1900)]      // 380 * 5
    [InlineData(RoyalGuardSkills.LG_CANNONSPEAR, 5, 99, 600)]      // 5 * 120
    [InlineData(RoyalGuardSkills.LG_HESPERUSLIT, 5, 99, 1500)]     // 300 * 5
    [InlineData(RoyalGuardSkills.LG_MOONSLASHER, 5, 150, 900)]     // 120 * 5 * 150 / 100
    [InlineData(RebellionSkills.RL_BANISHING_BUSTER, 10, 99, 3000)] // 1000 + 200 * 10
    public void Ratios(int skillId, int lv, int baseLv, int expected)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: baseLv);
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(Side(p, baseLv), Side(p, baseLv), lv, ref ratio, 0);
        Assert.Equal(expected, ratio);
    }

    [Fact]
    public void ImperialGuardSpearScarAndShieldPowerRaiseTheRoyalGuardSkills()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4258 /* Imperial Guard */, baseLv: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['I', 'G', '_', ..] or ['L', 'G', '_', ..] or ['C', 'R', '_', ..] or ['S', 'M', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel; // with the earlier jobs' skills: player_skillup_limit (pc.cpp:2955-2970)
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(10, SkillTree.Check(p, ImperialGuardSkills.IG_SHIELD_MASTERY));
        int R(int skillId, int lv)
        {
            var ratio = 100;
            var side = Combat.Side(p) with { Status = new StatusData() }; // no STR / VIT
            SkillImpls.Get(skillId)!.CalculateSkillRatio(side, side, lv, ref ratio, 0);
            return ratio;
        }
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ImperialGuardSc.SpearScar, 100, 1, 10000));
        Assert.Equal(1000 + 10 * 70 + 800, R(RoyalGuardSkills.LG_BANISHINGPOINT, 10)); // SM_BASH 10, banishingpoint.cpp:24-26
        Assert.Equal(600 + 400, R(RoyalGuardSkills.LG_CANNONSPEAR, 5)); // cannonspear.cpp:29-31
        Assert.Equal(1900, R(RoyalGuardSkills.LG_EARTHDRIVE, 5));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, ImperialGuardSc.ShieldPower, 100, 1, 10000));
        Assert.Equal(1900 + 5 * 37 * 10, R(RoyalGuardSkills.LG_EARTHDRIVE, 5)); // earthdrive.cpp:34-36
        Assert.Equal(1000 + p.Character.Str + 5 * 15 * 10, R(RoyalGuardSkills.LG_SHIELDPRESS, 5)); // shieldpress.cpp:23-25
    }

    [Fact]
    public void OverbrandReadyRaisesOverbrand()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RoyalGuardSc.OverbrandReady, 100, 5, 10000));
        var ratio = 100;
        SkillImpls.Get(RoyalGuardSkills.LG_OVERBRAND)!.CalculateSkillRatio(Side(p, 99), Side(p, 99), 5, ref ratio, 0);
        Assert.Equal(2500, ratio);
    }

    [Fact]
    public void RageBurstUsesTheRageCounters()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var rage = SkillImpls.Get(RoyalGuardSkills.LG_RAGEBURST)!;
        Assert.False(rage.CheckCastBegin(env.Map, p, 1)); // no counters
        for (var i = 0; i < 5; i++) env.Run(() => SpiritBalls.Add(env.Map, p, 600000, 15));
        Assert.True(rage.CheckCastBegin(env.Map, p, 1));
        Assert.Equal(5, p.SkillState.SpiritBallOld);
        var ratio = 100;
        rage.CalculateSkillRatio(Combat.Side(p), Combat.Side(p), 1, ref ratio, 0);
        Assert.Equal(1000 + (Combat.MaxHp(p) - Combat.Hp(p)) / 100, ratio);
    }

    [Fact]
    public void ForceOfVanguardTogglesAndRaisesMaxHp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var maxHp = Combat.MaxHp(p);
        var fov = SkillImpls.Get(RoyalGuardSkills.LG_FORCEOFVANGUARD)!;
        env.Run(() => fov.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        var sce = p.Sc.Get(RoyalGuardSc.ForceOfVanguard)!;
        Assert.Equal(68, sce.Val2); // 8 + 12 * 5
        Assert.Equal(15, sce.Val3); // 5 + 2 * 5
        Assert.Equal(maxHp + maxHp * 15 / 100, Combat.MaxHp(p));
        Assert.Equal(10, RoyalGuardSkills.DefRate(p));
        env.Run(() => fov.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(RoyalGuardSc.ForceOfVanguard));
        Assert.True(fov.SkipConsume(p));
    }

    [Fact]
    public void ShieldSpellAndInspirationRaiseAttack()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var str = p.Status.Str;
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_SHIELDSPELL)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.Equal(150, p.Sc.Get(RoyalGuardSc.ShieldSpellAtk)!.Val2);
        Assert.Equal(150, RoyalGuardSkills.Watk(p.Sc));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RoyalGuardSc.Inspiration, 100, 5, 60000));
        Assert.Equal(350, RoyalGuardSkills.Watk(p.Sc)); // + 40 * 5
        Assert.Equal(str + 30, p.Status.Str); // + 6 * 5 to every stat
    }

    [Fact]
    public void PrestigeIsBlockedInBanding()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var prestige = env.Data.Skills.Get(RoyalGuardSkills.LG_PRESTIGE)!;
        Assert.True(RoyalGuardSkills.CheckCastBegin(env.Map, p, prestige, 1));
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_BANDING)!.CastEndPos2(env.Map, p, p.X, p.Y, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(RoyalGuardSc.Banding));
        Assert.Single(SkillUnits.Groups(env.Map), g => g.SkillId == RoyalGuardSkills.LG_BANDING);
        Assert.False(RoyalGuardSkills.CheckCastBegin(env.Map, p, prestige, 1));
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_BANDING)!.CastEndPos2(env.Map, p, p.X, p.Y, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(RoyalGuardSc.Banding));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == RoyalGuardSkills.LG_BANDING);
    }

    [Fact]
    public void ExceedBreakOnlyRaisesNormalAttacks()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RoyalGuardSc.ExeedBreak, 100, 5, 60000));
        Assert.True(RoyalGuardSkills.NormalAttackRate(p, 0) >= 750);
        Assert.Equal(0, RoyalGuardSkills.NormalAttackRate(p, RoyalGuardSkills.LG_BANISHINGPOINT));
        env.Run(() => RoyalGuardSkills.AfterNormalAttack(env.Map, p));
        Assert.False(p.Sc.Has(RoyalGuardSc.ExeedBreak));
    }

    [Fact]
    public void PinpointAttackAlwaysCrits() => Assert.True(RoyalGuardSkills.AlwaysCritical(RoyalGuardSkills.LG_PINPOINTATTACK));

    [Fact]
    public void TrampleRemovesTrapsAround()
    {
        var env = new SkillEnv(seed: 3);
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var hunter = env.AddPlayer(20, 20, out _);
        env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_LANDMINE, 1, 11, 10, env.Clock.NowMs));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.HT_LANDMINE);
        // level 3: 100 %
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_TRAMPLE)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.HT_LANDMINE && g.Units.Any(u => u.Alive));
    }

    [Fact]
    public void TrampleSetsOffClaymoreBeforeRemovingIt()
    {
        var env = new SkillEnv(seed: 3);
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var hunter = env.AddPlayer(20, 20, out _, baseLv: 99, dex: 99);
        var mob = env.AddMob("PORING", 12, 10);
        var hp = mob.Hp;
        env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_CLAYMORETRAP, 5, 11, 10, env.Clock.NowMs));
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_TRAMPLE)!.CastEndNoDamageId(env.Map, p, p, 3, env.Clock.NowMs, 0));
        env.Advance(1000);
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.HT_CLAYMORETRAP && g.Units.Any(u => u.Alive));
        Assert.True(mob.IsDead || mob.Hp < hp); // skill_destroy_trap: the Claymore splash hit the Poring
    }

    [Fact]
    public void KingsGracePlayerIsNoEnemyOfMonsters()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        Assert.True(Combat.IsEnemy(mob, p));
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RoyalGuardSc.KingsGrace, 100, 1, 10000));
        Assert.False(Combat.IsEnemy(mob, p)); // battle.cpp:8010
        Assert.True(Combat.IsEnemy(p, mob));
    }

    [Fact]
    public void ExceedBreakCastLetsTheCasterWalkSlower()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        env.Learn(p, RoyalGuardSkills.LG_EXEEDBREAK, 5);
        var speed = p.Status.Speed;
        Assert.True(env.Run(() => UnitSkill.UseId(env.Map, p, p.Id, RoyalGuardSkills.LG_EXEEDBREAK, 5, casttime: 3000)));
        Assert.True(p.Cast.Casting);
        Assert.False(SageSkills.CastBlocksWalk(p)); // unit.cpp:1813
        Assert.True(SageSkills.CastBlocksMove(p));  // still no attacking (unit.cpp:3230)
        Assert.Equal(160 - 10 * 5, SageSkills.CastSpeedRate(p));
        Assert.Equal(speed * 110 / 100, p.Status.Speed); // status.cpp:8040-8044
    }

    [Fact]
    public void ReflectDamageCutsTheDamageReflectedOnTheRoyalGuard()
    {
        var env = new SkillEnv();
        var rg = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var cr = env.AddPlayer(11, 10, out _, job: 14 /* JOB_CRUSADER */, baseLv: 99);
        env.Run(() => StatusChange.Start(env.Map, cr, cr, Sc.ReflectShield, 10000, 10, 60000, ScStart.NoAvoid));
        env.Run(() => StatusChange.ScStart1(env.Map, rg, rg, RoyalGuardSc.ReflectDamage, 100, 5, 60000));
        Assert.True(cr.Sc.Has(Sc.ReflectShield));
        Assert.True(rg.Sc.Has(RoyalGuardSc.ReflectDamage));
        var hp = Combat.Hp(rg);
        env.Run(() => StatusDamage.Reflect(env.Map, BattleFlagType.Weapon, 100, 0x10 | 0x01, 100, rg, cr, 0, env.Clock.NowMs));
        env.Advance(500);
        Assert.Equal(hp - 20, Combat.Hp(rg)); // 40 % reflected, less SC_REFLECTDAMAGE's 50 % (battle.cpp:6893-6894)
    }

    [Fact]
    public void BanishingBusterSkipsImmuneTargets()
    {
        var env = new SkillEnv(seed: 1);
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var t = env.AddPlayer(11, 10, out _, baseLv: 99);
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, Sc.Blessing, 100, 10, 60000));
        env.Run(() => StatusChange.ScStart1(env.Map, t, t, 158 /* SC_HERMODE */, 100, 1, 60000));
        Assert.Equal(100, RebellionSkills.StatusIsImmune(env.Map, t));
        for (var i = 0; i < 20; i++)
            env.Run(() => SkillImpls.Get(RebellionSkills.RL_BANISHING_BUSTER)!.ApplyAdditionalEffects(env.Map, p, t, 10, env.Clock.NowMs, 1, DamageLevel.Def));
        Assert.True(t.Sc.Has(Sc.Blessing));
    }

    [Fact]
    public void HesperusLitFillsTheRageCounters()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var mob = env.AddMob("PORING", 11, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, RoyalGuardSc.ForceOfVanguard, 100, 5, 60000));
        var max = p.Sc.Get(RoyalGuardSc.ForceOfVanguard)!.Val3;
        Assert.True(max > 0);
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_HESPERUSLIT)!.ApplyAdditionalEffects(env.Map, p, mob, 5, env.Clock.NowMs, 1, DamageLevel.Def));
        Assert.Equal(max, p.SkillState.SpiritBall); // hesperuslit.cpp:16-31
    }

    [Fact]
    public void EarthDriveRemovesGroundUnitsAroundTheCaster()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRoyalGuard, baseLv: 99);
        var mage = env.AddPlayer(20, 20, out _, baseLv: 99);
        env.Run(() => SkillUnits.Place(env.Map, mage, SkillIds.MG_SAFETYWALL, 1, 11, 10, env.Clock.NowMs));
        Assert.Contains(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.MG_SAFETYWALL && g.Units.Any(u => u.Alive));
        env.Run(() => SkillImpls.Get(RoyalGuardSkills.LG_EARTHDRIVE)!.CastEndNoDamageId(env.Map, p, p, 5, env.Clock.NowMs, 0));
        Assert.DoesNotContain(SkillUnits.Groups(env.Map), g => g.SkillId == SkillIds.MG_SAFETYWALL && g.Units.Any(u => u.Alive));
    }
}
