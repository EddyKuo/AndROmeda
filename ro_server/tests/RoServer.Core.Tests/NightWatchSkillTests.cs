using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

/// <summary>
/// Night Watch skills (Skills/NightWatchSkills.cs). Expected values follow rathena src/map/skills/gunslinger/*.cpp,
/// skill.cpp, status.cpp and battle.cpp (commit 1c33058) as cited in that file; the arithmetic is in the comments.
/// </summary>
public sealed class NightWatchSkillTests
{
    private const short JobNightWatch = 4306;
    private const int W = WeaponType.WRevolver, Rifle = WeaponType.WRifle, Gatling = WeaponType.WGatling,
        Shotgun = WeaponType.WShotgun, Grenade = WeaponType.WGrenade;

    private static Player NightWatch(SkillEnv env, int x, int y)
    {
        var p = env.AddPlayer(x, y, out _, job: JobNightWatch, baseLv: 200, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name is ['N', 'W', '_', ..] or ['G', 'S', '_', ..] or ['R', 'L', '_', ..]))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        p.Character.MaxHp = p.Character.Hp = p.Status.MaxHp;
        p.Character.MaxSp = p.Character.Sp = 5000;
        return p;
    }

    /// <summary>A Night Watch side with a weapon type, a CON value and the given level (no status recalc).</summary>
    private static BattleUnit Gunner(Player p, int weapon, int con, int level = 200)
    {
        var s = new StatusData { Con = con, WeaponType1 = weapon, Weapon = weapon };
        return new BattleUnit(p, BlType.Pc, s, level, 0, 0, 1, 1, 0, p);
    }

    private static int Ratio(int skillId, BattleUnit src, BattleUnit target, int lv, int mflag = 0)
    {
        var ratio = 100;
        SkillImpls.Get(skillId)!.CalculateSkillRatio(src, target, lv, ref ratio, mflag);
        return ratio;
    }

    [Fact]
    public void IdsMatchTheDatabases()
    {
        var env = new SkillEnv();
        foreach (var (id, name) in new[]
                 {
                     (NightWatchSkills.NW_P_F_I, "NW_P_F_I"), (NightWatchSkills.NW_GRENADE_MASTERY, "NW_GRENADE_MASTERY"),
                     (NightWatchSkills.NW_INTENSIVE_AIM, "NW_INTENSIVE_AIM"), (NightWatchSkills.NW_GRENADE_FRAGMENT, "NW_GRENADE_FRAGMENT"),
                     (NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT, "NW_THE_VIGILANTE_AT_NIGHT"),
                     (NightWatchSkills.NW_ONLY_ONE_BULLET, "NW_ONLY_ONE_BULLET"), (NightWatchSkills.NW_SPIRAL_SHOOTING, "NW_SPIRAL_SHOOTING"),
                     (NightWatchSkills.NW_MAGAZINE_FOR_ONE, "NW_MAGAZINE_FOR_ONE"), (NightWatchSkills.NW_WILD_FIRE, "NW_WILD_FIRE"),
                     (NightWatchSkills.NW_BASIC_GRENADE, "NW_BASIC_GRENADE"), (NightWatchSkills.NW_HASTY_FIRE_IN_THE_HOLE, "NW_HASTY_FIRE_IN_THE_HOLE"),
                     (NightWatchSkills.NW_GRENADES_DROPPING, "NW_GRENADES_DROPPING"),
                     (NightWatchSkills.NW_AUTO_FIRING_LAUNCHER, "NW_AUTO_FIRING_LAUNCHER"), (NightWatchSkills.NW_HIDDEN_CARD, "NW_HIDDEN_CARD"),
                     (NightWatchSkills.NW_MISSION_BOMBARD, "NW_MISSION_BOMBARD"), (NightWatchSkills.NW_WILD_SHOT, "NW_WILD_SHOT"),
                     (NightWatchSkills.NW_MIDNIGHT_FALLEN, "NW_MIDNIGHT_FALLEN"),
                     (NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT_GUN_GATLING, "NW_THE_VIGILANTE_AT_NIGHT_GUN_GATLING"),
                     (NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT_GUN_SHOTGUN, "NW_THE_VIGILANTE_AT_NIGHT_GUN_SHOTGUN"),
                 })
            Assert.Equal(id, env.Data.Skills.IdOf(name));
        var sc = env.Data.StatusChanges;
        Assert.Equal(NightWatchSc.IntensiveAim, sc.IdOf("INTENSIVE_AIM"));
        Assert.Equal(NightWatchSc.IntensiveAimCount, sc.IdOf("INTENSIVE_AIM_COUNT"));
        Assert.Equal(NightWatchSc.GrenadeFragment1, sc.IdOf("GRENADE_FRAGMENT_1"));
        Assert.Equal(NightWatchSc.GrenadeFragment6, sc.IdOf("GRENADE_FRAGMENT_6"));
        Assert.Equal(NightWatchSc.AutoFiringLauncher, sc.IdOf("AUTO_FIRING_LAUNCHER"));
        Assert.Equal(NightWatchSc.HiddenCard, sc.IdOf("HIDDEN_CARD"));
        foreach (var id in new[] { NightWatchSkills.NW_BASIC_GRENADE, NightWatchSkills.NW_MISSION_BOMBARD, NightWatchSkills.NW_WILD_SHOT })
            Assert.NotNull(SkillImpls.Get(id));
    }

    // Level 200: RE_LVL_DMOD(100) doubles the ratio. CON 20 adds 100; Grenade Mastery is level 10.
    [Theory]
    [InlineData(NightWatchSkills.NW_BASIC_GRENADE, 5, W, 0, false, 25200)] // 1500 + 10500 + 500 + 100
    [InlineData(NightWatchSkills.NW_GRENADES_DROPPING, 5, W, 0, false, 10400)] // 550 + 4250 + 300 + 100
    [InlineData(NightWatchSkills.NW_HASTY_FIRE_IN_THE_HOLE, 5, W, 0, false, 18600)] // 1500 + 7500 + 200 + 100
    [InlineData(NightWatchSkills.NW_MISSION_BOMBARD, 10, W, 0x10, false, 48200)] // SKILL_ALTDMG_FLAG: 5000 + 18000 + 1000 + 100
    [InlineData(NightWatchSkills.NW_MISSION_BOMBARD, 10, W, 0, false, 6400)] // 800 + 2000 + 300 + 100
    [InlineData(NightWatchSkills.NW_MAGAZINE_FOR_ONE, 5, W, 0, false, 8800)] // 250 + 2500 + 100 + revolver 50 + 1500
    [InlineData(NightWatchSkills.NW_MAGAZINE_FOR_ONE, 5, Gatling, 0, false, 5700)] // 250 + 2500 + 100
    [InlineData(NightWatchSkills.NW_MIDNIGHT_FALLEN, 5, Shotgun, 0, true, 17700)] // 2500 + 4250 + Hidden Card 2000 + 100
    [InlineData(NightWatchSkills.NW_MIDNIGHT_FALLEN, 5, Shotgun, 0, false, 13700)] // 2500 + 4250 + 100
    [InlineData(NightWatchSkills.NW_MIDNIGHT_FALLEN, 5, Grenade, 0, true, 17100)] // 2500 + 4250 + 1700 + 100
    [InlineData(NightWatchSkills.NW_ONLY_ONE_BULLET, 5, W, 0, false, 36600)] // 1200 + 15000 + 100 + revolver 2000
    [InlineData(NightWatchSkills.NW_SPIRAL_SHOOTING, 5, Rifle, 0, false, 31000)] // 1200 + 8500 + 100 + rifle 200 + 5500
    [InlineData(NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT, 5, Gatling, 0, false, 3700)] // 1750 + 100
    [InlineData(NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT, 5, Shotgun, 0, false, 9900)] // 850 + 4000 + 100
    [InlineData(NightWatchSkills.NW_WILD_FIRE, 5, Shotgun, 0, false, 38700)] // 1500 + 17250 + 100 + shotgun 500
    [InlineData(NightWatchSkills.NW_WILD_SHOT, 5, Rifle, 0, true, 5700)] // 850 + 1150 + Hidden Card 750 + 100
    [InlineData(NightWatchSkills.NW_WILD_SHOT, 5, Rifle, 0, false, 4200)] // 850 + 1150 + 100
    public void Ratios(int skillId, int lv, int weapon, int mflag, bool hiddenCard, int expected)
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        if (hiddenCard) env.Run(() => StatusChange.ScStart1(env.Map, p, p, NightWatchSc.HiddenCard, 100, 1, 60000));
        var src = Gunner(p, weapon, 20);
        Assert.Equal(expected, Ratio(skillId, src, src, lv, mflag));
    }

    [Fact]
    public void IntensiveAimCountsUpToTenAndRaisesTheAimedSkills()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        var hit = p.Status.Hit;
        var cri = p.Status.Cri;
        var batk = p.Status.Batk;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_INTENSIVE_AIM, 1, env.Clock.NowMs, 0));
        Assert.True(p.Sc.Has(NightWatchSc.IntensiveAim));
        Assert.Equal(hit + 250, p.Status.Hit); // status.cpp:7599-7600
        Assert.Equal(cri + 300, p.Status.Cri); // 7531-7532
        Assert.Equal(batk + 150, p.Status.Batk); // 7326-7327
        Assert.False(p.Sc.Has(NightWatchSc.IntensiveAimCount));
        env.Advance(500);
        Assert.Equal(1, p.Sc.Get(NightWatchSc.IntensiveAimCount)!.Val1);
        env.Advance(10_000);
        Assert.Equal(10, p.Sc.Get(NightWatchSc.IntensiveAimCount)!.Val1); // capped at 10
        // Only One Bullet with a revolver: + 10 * 350 * 5 = 17500 on 18300, doubled at level 200
        var src = Gunner(p, W, 20);
        Assert.Equal(71600, Ratio(NightWatchSkills.NW_ONLY_ONE_BULLET, src, src, 5));
        // a second cast ends both
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_INTENSIVE_AIM, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(NightWatchSc.IntensiveAim));
        Assert.False(p.Sc.Has(NightWatchSc.IntensiveAimCount));
        Assert.Equal(hit, p.Status.Hit);
    }

    [Fact]
    public void AimedShotsUseUpTheCount()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, NightWatchSc.IntensiveAimCount, 100, 4, -1));
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, NightWatchSkills.NW_ONLY_ONE_BULLET, 1, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(NightWatchSc.IntensiveAimCount)); // onlyonebullet.cpp
    }

    [Fact]
    public void GrenadeFragmentPicksTheGrenadeElement()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        Assert.Equal(-1, NightWatchSkills.Element(p, NightWatchSkills.NW_BASIC_GRENADE));
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_GRENADE_FRAGMENT, 4, env.Clock.NowMs, 0));
        Assert.Equal(3, NightWatchSkills.Element(p, NightWatchSkills.NW_BASIC_GRENADE)); // fragment 4: ELE_FIRE
        Assert.Equal(-1, NightWatchSkills.Element(p, NightWatchSkills.NW_WILD_FIRE)); // only the four grenade skills
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_GRENADE_FRAGMENT, 6, env.Clock.NowMs, 0));
        Assert.False(p.Sc.Has(NightWatchSc.GrenadeFragment4)); // EndOnStart
        Assert.Equal(6, NightWatchSkills.Element(p, NightWatchSkills.NW_MISSION_BOMBARD)); // ELE_HOLY
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_GRENADE_FRAGMENT, 7, env.Clock.NowMs, 0));
        Assert.Equal(-1, NightWatchSkills.Element(p, NightWatchSkills.NW_MISSION_BOMBARD)); // level 7 clears it
    }

    [Fact]
    public void HiddenCardAddsPatkAndRangedDamage()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        var patk = p.Status.Patk;
        var longRate = p.Status.Bonus.LongAttackAtkRate;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, NightWatchSkills.NW_HIDDEN_CARD, 10, env.Clock.NowMs, 0));
        Assert.Equal(patk + 30, p.Status.Patk); // val2 = 3 * 10
        Assert.Equal(longRate + 100, p.Status.Bonus.LongAttackAtkRate); // val3 = 10 * 10
        Assert.Equal(100, NightWatchSkills.AtkScBonusRate(p, 0x40)); // BF_LONG
        Assert.Equal(0, NightWatchSkills.AtkScBonusRate(p, 0x10)); // BF_SHORT
    }

    [Fact]
    public void GunRulesForCriticalDefenceRangeAndAmmo()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        p.Status.WeaponType1 = p.Status.Weapon = Rifle;
        Assert.False(NightWatchSkills.NoCritical(p, NightWatchSkills.NW_ONLY_ONE_BULLET));
        Assert.True(NightWatchSkills.NoCritical(p, NightWatchSkills.NW_MAGAZINE_FOR_ONE));
        Assert.False(NightWatchSkills.IgnoresDef(p, NightWatchSkills.NW_ONLY_ONE_BULLET));
        Assert.Equal(0, NightWatchSkills.ExtraAmmo(p, NightWatchSkills.NW_MAGAZINE_FOR_ONE));
        p.Status.WeaponType1 = p.Status.Weapon = W;
        Assert.True(NightWatchSkills.NoCritical(p, NightWatchSkills.NW_SPIRAL_SHOOTING));
        Assert.True(NightWatchSkills.IgnoresDef(p, NightWatchSkills.NW_ONLY_ONE_BULLET));
        p.Status.WeaponType1 = p.Status.Weapon = Gatling;
        Assert.True(NightWatchSkills.IgnoresDef(p, NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT));
        Assert.Equal(4, NightWatchSkills.ExtraAmmo(p, NightWatchSkills.NW_MAGAZINE_FOR_ONE)); // skill.cpp:9845-9846
        Assert.Equal(10, env.Run(() => Ammo.Requirement(env.Map, p, env.Data.Skills.Get(NightWatchSkills.NW_MAGAZINE_FOR_ONE)!, 1).Qty));
        Assert.True(ExpandedJobHooks.IgnoresDef(p, env.Data.Skills.Get(NightWatchSkills.NW_MIDNIGHT_FALLEN))); // NK_IGNOREDEFENSE
        Assert.True(NightWatchSkills.LongRange(NightWatchSkills.NW_THE_VIGILANTE_AT_NIGHT));
    }

    [Fact]
    public void GrenadeMasteryAddsCon()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        var con = p.Status.Con;
        env.Learn(p, NightWatchSkills.NW_GRENADE_MASTERY, 0);
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Equal(con - 10, p.Status.Con); // status.cpp:4329-4330
    }

    [Fact]
    public void HastyFireBlastsThreeTimesWider()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        env.Run(() => SkillImpls.Get(NightWatchSkills.NW_HASTY_FIRE_IN_THE_HOLE)!.CastEndPos2(env.Map, p, 15, 15, 5, env.Clock.NowMs, 0));
        var timers = SkillTimers.Of(p);
        Assert.Equal(2, timers.Count);
        Assert.Equal(1 | 0x20, timers[0].Flag); // splash + 1, SKILL_NOCONSUME_REQ
        Assert.Equal(3 | 0x20, timers[1].Flag); // splash + 2
        // a mob 4 cells away: outside the first blast (splash 2) and the second (3), inside the third (4)
        var mob = env.AddMob("PORING", 19, 15);
        var hp = mob.Hp;
        env.Advance(300);
        Assert.Equal(hp, mob.Hp);
        env.Advance(300);
        env.Advance(1000);
        Assert.True(mob.Hp < hp || mob.IsDead);
    }

    [Fact]
    public void GrenadesDroppingPlacesShortUnitsOverTime()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        env.Run(() => SkillImpls.Get(NightWatchSkills.NW_GRENADES_DROPPING)!.CastEndPos2(env.Map, p, 20, 20, 1, env.Clock.NowMs, 0));
        Assert.Equal(16, SkillTimers.Of(p).Count); // i = 0..4000 / 250 is 17 entries; the one due now already ran
        var group = env.Run(() => SkillUnits.Groups(env.Map).First(g => g.SkillId == NightWatchSkills.NW_GRENADES_DROPPING));
        Assert.Equal(100, group.Limit); // Duration2 (skill.cpp:6154-6156)
        env.Advance(4500);
        Assert.Empty(SkillTimers.Of(p));
    }

    [Fact]
    public void MissionBombardLeavesAUnitAndTimedBlasts()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        env.Run(() => SkillImpls.Get(NightWatchSkills.NW_MISSION_BOMBARD)!.CastEndPos2(env.Map, p, 20, 20, 1, env.Clock.NowMs, 0));
        Assert.Equal(40, SkillTimers.Of(p).Count); // 1..10000 / 250
        Assert.Contains(env.Run(() => SkillUnits.Groups(env.Map).ToList()), g => g.SkillId == NightWatchSkills.NW_MISSION_BOMBARD);
    }

    [Fact]
    public void AutoFiringLauncherThrowsGrenadesAfterNormalAttacks()
    {
        var env = new SkillEnv();
        var p = NightWatch(env, 10, 10);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => StatusChange.ScStart1(env.Map, p, p, NightWatchSc.AutoFiringLauncher, 100, 5, 60000));
        var thrown = 0;
        for (var i = 0; i < 200 && thrown == 0; i++)
        {
            env.Run(() => NightWatchSkills.AfterWeaponHit(env.Map, p, mob, env.Clock.NowMs));
            thrown = SkillTimers.Of(p).Count + env.Run(() => SkillUnits.Groups(env.Map).Count());
            if (mob.IsDead) break;
            if (thrown == 0 && mob.Hp < mob.Status.MaxHp) thrown = 1;
        }
        Assert.True(thrown > 0 || mob.IsDead);
    }
}
