// R7 mount fix: skills and normal attacks on the rental mount (SC_ALL_RIDING) and on a warg. User report 2026-12-21:
// some skills worked on a mount; official RO (and rathena) refuse them.
//   skill_isNotOk: `if (sd.sc.getSCE(SC_ALL_RIDING)) return true;` (rathena src/map/skill.cpp:865-866)
//   status_check_skilluse: SC_ALL_RIDING -> false for skills and normal attacks (src/map/status.cpp:2093-2095)
//   skill_check_condition_castbegin: on a warg only INF2_ALLOWONWARG skills (src/map/skill.cpp:8326-8330)
//   pc_useitem: delayed-consume items (scrolls) not while mounted (src/map/pc.cpp:6492-6504)
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.Primitives;

namespace RoServer.Core.Tests;

public sealed class RentalMountSkillTests
{
    private const short JobSwordman = 1, JobRanger = 4056;

    private static void Mount(SkillEnv env, Player p) =>
        env.Run(() => StatusChange.Start(env.Map, p, p, Sc.AllRiding, 10000, 1, 0, 0, 0, StatusChange.Infinite));

    [Fact]
    public void BashFailsOnTheRentalMount()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobSwordman, baseLv: 50);
        p.SkillState.Temporary[SkillIds.SM_BASH] = 10;
        p.Character.Sp = p.Character.MaxSp = 500;
        var mob = env.AddMob("PORING", 11, 10);
        Mount(env, p);
        Assert.True(p.Sc.Has(Sc.AllRiding));
        var sp = p.Character.Sp;
        Assert.True(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.SM_BASH)));
        Assert.False(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.SM_BASH, 10, mob.Id)));
        env.Advance(2000);
        Assert.Equal(mob.MaxHp, mob.Hp);
        Assert.Equal(sp, p.Character.Sp);

        env.Run(() => StatusChange.End(env.Map, p, Sc.AllRiding));
        Assert.False(env.Run(() => UnitSkill.IsNotOk(env.Map, p, SkillIds.SM_BASH)));
        Assert.True(env.Run(() => UnitSkill.RequestId(env.Map, p, SkillIds.SM_BASH, 10, mob.Id)));
    }

    [Fact]
    public void NormalAttacksFailOnTheRentalMount()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobSwordman, baseLv: 50);
        var mob = env.AddMob("PORING", 11, 10);
        Mount(env, p);
        Assert.False(Combat.CanTarget(p, mob));
        env.Run(() => Combat.ActionRequest(env.Map, p, 7, mob.Id));
        env.Advance(3000);
        Assert.Equal(mob.MaxHp, mob.Hp);
        env.Run(() => StatusChange.End(env.Map, p, Sc.AllRiding));
        Assert.True(Combat.CanTarget(p, mob));
    }

    [Fact]
    public void OnAWargOnlyAllowOnWargSkillsPassCastBegin()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobRanger, baseLv: 150);
        p.Character.Sp = p.Character.MaxSp = 999;
        var concentration = env.Data.Skills.Get(SkillIds.AC_CONCENTRATION)!;
        var strike = env.Data.Skills.Get(RangerSkills.RA_WUGSTRIKE)!;
        Assert.DoesNotContain("AllowOnWarg", concentration.Inf2);
        Assert.Contains("AllowOnWarg", strike.Inf2);
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, concentration, 1)));

        p.Character.Option |= UnitOption.OptionWugRider;
        Assert.False(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, concentration, 1)));
        Assert.True(env.Run(() => UnitSkill.CheckCastBegin(env.Map, p, strike, 1)));
    }
}
