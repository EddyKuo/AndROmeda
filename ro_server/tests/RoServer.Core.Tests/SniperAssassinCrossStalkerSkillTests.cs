using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Sniper, Assassin Cross and Stalker skills (Skills/SniperSkills.cs, AssassinCrossSkills.cs, StalkerSkills.cs).</summary>
public sealed class SniperAssassinCrossStalkerSkillTests
{
    private static Player Job(SkillEnv env, int x, int y, short job, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(x, y, out client, job: job, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(pre => s.Name.StartsWith(pre, StringComparison.Ordinal))))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        p.Status = env.Data.Status.Calc(p);
        p.Character.Sp = p.Character.MaxSp = 2000;
        return p;
    }

    private static void Self(SkillEnv env, Player p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    private static int Ratio(SkillEnv env, Unit src, Unit target, int skillId, int lv)
    {
        var r = 100;
        env.Run(() => SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(src), Combat.Side(target), lv, ref r, 0));
        return r;
    }

    [Fact]
    public void AllSkillsAreRegistered()
    {
        foreach (var id in new[] { SniperSkills.SN_SIGHT, SniperSkills.SN_FALCONASSAULT, SniperSkills.SN_SHARPSHOOTING, SniperSkills.SN_WINDWALK,
                     AssassinCrossSkills.ASC_EDP, AssassinCrossSkills.ASC_BREAKER, AssassinCrossSkills.ASC_METEORASSAULT, AssassinCrossSkills.ASC_CDP,
                     StalkerSkills.ST_CHASEWALK, StalkerSkills.ST_REJECTSWORD, StalkerSkills.ST_PRESERVE, StalkerSkills.ST_FULLSTRIP })
            Assert.NotNull(SkillImpls.Get(id));
    }

    [Fact]
    public void TrueSightRaisesStatsCritHitAndAtk()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4012, out _, "AC_", "HT_", "SN_");
        var (str, luk, cri, hit) = (p.Status.Str, p.Status.Luk, p.Status.Cri, p.Status.Hit);
        Self(env, p, SniperSkills.SN_SIGHT, 10);
        var ts = p.Sc.Get(SniperSc.TrueSight)!;
        Assert.Equal((100, 30), (ts.Val2, ts.Val3));
        Assert.Equal(str + 5, p.Status.Str);
        Assert.Equal(luk + 5, p.Status.Luk);
        Assert.True(p.Status.Cri >= cri + 100);
        Assert.True(p.Status.Hit >= hit + 30);
        Assert.Equal(120, StatusChangeCalc.AtkPercent(p.Sc));
    }

    [Fact]
    public void WindWalkReachesThePartyAndSpeedsUp()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4012, out _, "AC_", "HT_", "SN_");
        var mate = env.AddPlayer(12, 10, out _, job: 4);
        var stranger = env.AddPlayer(11, 11, out _, job: 4);
        p.Character.PartyId = mate.Character.PartyId = 77;
        var (speed, flee) = (mate.Status.Speed, mate.Status.Flee);
        Self(env, p, SniperSkills.SN_WINDWALK, 10);
        Assert.True(p.Sc.Has(SniperSc.WindWalk));
        Assert.Equal(5, mate.Sc.Get(SniperSc.WindWalk)!.Val2);
        Assert.Equal(flee + 5, mate.Status.Flee);
        Assert.True(mate.Status.Speed < speed);
        Assert.False(stranger.Sc.Has(SniperSc.WindWalk));
    }

    [Fact]
    public void SharpShootingRatioAndCrit()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4012, out _, "AC_", "HT_", "SN_");
        var mob = env.AddMob("PORING", 15, 10);
        Assert.Equal(100 - 100 + 300 + 1500, Ratio(env, p, mob, SniperSkills.SN_SHARPSHOOTING, 5)); // 300 + 300*5 at base level 99
        Assert.Equal(300, SniperSkills.CriticalBonus(SniperSkills.SN_SHARPSHOOTING));
        Assert.Equal(0, SniperSkills.CriticalBonus(0));
    }

    [Fact]
    public void FalconAssaultHurts()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4012, out _, "AC_", "HT_", "SN_");
        var mob = env.AddMob("GOLEM", 14, 10);
        var hp = mob.Hp;
        env.Run(() => UnitSkill.CastEndDamageId(env.Map, p, mob, SniperSkills.SN_FALCONASSAULT, 5, env.Clock.NowMs, 0));
        env.Advance(3000);
        Assert.True(mob.Hp < hp);
    }

    [Fact]
    public void EdpTakesAPoisonBottleAndBoostsWeaponAtk()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4013, out var client, "TF_", "AS_", "ASC_");
        // no bottle: the cast does not start
        Assert.False(env.Run(() => SkillImpls.Get(AssassinCrossSkills.ASC_EDP)!.CheckCastBegin(env.Map, p, 5)));
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == AssassinCrossSkills.ASC_EDP);
        env.Run(() => InventoryOps.Add(p, env.Data, new InventoryItem { NameId = AssassinCrossSkills.PoisonBottle, Identify = true }, 2));
        p.Status.WeaponType1 = 16; // a katar in hand
        Assert.True(env.Run(() => SkillImpls.Get(AssassinCrossSkills.ASC_EDP)!.CheckCastBegin(env.Map, p, 5)));
        Self(env, p, AssassinCrossSkills.ASC_EDP, 5);
        Assert.Equal(1, p.Inventory.Where(i => i.NameId == AssassinCrossSkills.PoisonBottle).Sum(i => i.Amount));
        Assert.Equal(5, p.Sc.Get(AssassinCrossSc.Edp)!.Val2); // (5+1)/2+2 % deadly poison
        var swp = p.Sc.Get(Sc.SubWeaponProperty)!;
        Assert.Equal((5, 25, AssassinCrossSkills.ASC_EDP), (swp.Val1, swp.Val2, swp.Val3));
        Assert.Equal(400, AssassinCrossSkills.EdpRate(p, 0));
        Assert.Equal(0, AssassinCrossSkills.EdpRate(p, AssassinCrossSkills.ASC_METEORASSAULT));
    }

    [Fact]
    public void BreakerAndMeteorAssaultRatios()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4013, out _, "TF_", "AS_", "ASC_");
        var mob = env.AddMob("GOLEM", 11, 10);
        var s = p.Status;
        Assert.Equal(1500 + s.Str + s.Int, Ratio(env, p, mob, AssassinCrossSkills.ASC_BREAKER, 10));
        Assert.Equal(100 + 100 + 1200, Ratio(env, p, mob, AssassinCrossSkills.ASC_METEORASSAULT, 10));
    }

    [Fact]
    public void MeteorAssaultHitsAroundTheCaster()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4013, out _, "TF_", "AS_", "ASC_");
        var near = env.AddMob("PORING", 11, 11);
        var far = env.AddMob("PORING", 20, 20);
        var (hpNear, hpFar) = (near.Hp, far.Hp);
        for (var i = 0; i < 5 && near.Hp == hpNear && !near.IsDead; i++)
        {
            Self(env, p, AssassinCrossSkills.ASC_METEORASSAULT, 10);
            env.Advance(2000);
        }
        Assert.True(near.IsDead || near.Hp < hpNear);
        Assert.Equal(hpFar, far.Hp);
    }

    [Fact]
    public void KatarMasteryAndCdpRate()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4013, out var client, "TF_", "AS_", "ASC_");
        p.Status.Weapon = 16;
        Assert.Equal(20, AssassinCrossSkills.KatarRate(Combat.Side(p))); // 10 + 2*5
        p.Status.Weapon = 1;
        Assert.Equal(0, AssassinCrossSkills.KatarRate(Combat.Side(p)));
        Assert.Equal(2000 + 40 * 99 + 20 * 10, AssassinCrossSkills.CdpRate(new StatusData { Dex = 99, Luk = 10 }));
        // no materials: Create Deadly Poison fails
        Self(env, p, AssassinCrossSkills.ASC_CDP, 1);
        Assert.Contains(client.Of<ZcAckTouseskill>(), a => a.SkillId == AssassinCrossSkills.ASC_CDP);
    }

    [Fact]
    public void ChaseWalkDrainsSpAndGivesStr()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4018, out _, "TF_", "RG_", "ST_");
        var (speed, str) = (p.Status.Speed, p.Status.Str);
        Self(env, p, StalkerSkills.ST_CHASEWALK, 5);
        var cw = p.Sc.Get(StalkerSc.ChaseWalk)!;
        Assert.Equal((10000, 10, 20), (cw.Val2, cw.Val3, cw.Val4));
        Assert.True(StatusChange.IsHiding(p));
        Assert.True(p.Status.Speed > speed);
        Assert.False(StalkerSkills.Allows(p, SkillIds.TF_STEAL));
        Assert.True(StalkerSkills.Allows(p, StalkerSkills.ST_CHASEWALK));
        var sp = p.Character.Sp;
        env.Advance(10_100);
        Assert.Equal(sp - 20, p.Character.Sp);
        Assert.Equal(16, p.Sc.Get(StalkerSc.ChaseWalk2)!.Val1);
        Assert.Equal(str + 16, p.Status.Str);
        Self(env, p, StalkerSkills.ST_CHASEWALK, 5); // toggled off
        Assert.False(p.Sc.Has(StalkerSc.ChaseWalk));
        Assert.False(StatusChange.IsHiding(p));
    }

    [Fact]
    public void RejectSwordSendsHitsBack()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4018, out _, "TF_", "RG_", "ST_");
        p.Character.MaxHp = p.Character.Hp = 100_000;
        var mob = env.AddMob("GOLEM", 11, 10);
        Self(env, p, StalkerSkills.ST_REJECTSWORD, 5);
        var rs = p.Sc.Get(StalkerSc.RejectSword)!;
        Assert.Equal((75, 3), (rs.Val2, rs.Val3));
        var hp = mob.Hp;
        var levels = new List<DamageLevel>();
        for (var i = 0; i < 300 && p.Sc.Has(StalkerSc.RejectSword); i++) // the golem misses most swings
        {
            levels.Add(env.Run(() => Combat.BattleWeaponAttack(env.Map, mob, p, env.Clock.NowMs)));
            env.Advance(2000);
        }
        Assert.True(mob.Hp < hp, string.Join(",", levels) + $" rs={p.Sc.Get(StalkerSc.RejectSword)?.Val3}");
        Assert.False(p.Sc.Has(StalkerSc.RejectSword), string.Join(",", levels) + $" rs={p.Sc.Get(StalkerSc.RejectSword)?.Val3} hp={mob.Hp}/{hp}"); // three reflections
    }

    [Fact]
    public void PreserveAndFullStrip()
    {
        var env = new SkillEnv();
        var p = Job(env, 10, 10, 4018, out _, "TF_", "RG_", "ST_");
        Self(env, p, StalkerSkills.ST_PRESERVE, 1);
        Assert.True(p.Sc.Has(RogueSc.Preserve));
        var mob = env.AddMob("GOLEM", 11, 10);
        for (var i = 0; i < 60 && !mob.Sc.Has(StripSc.StripWeapon); i++)
            env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, StalkerSkills.ST_FULLSTRIP, 5, env.Clock.NowMs, 0));
        Assert.True(mob.Sc.Has(StripSc.StripWeapon));
        Assert.True(mob.Sc.Has(StripSc.StripArmor));
        Assert.True(mob.Sc.Has(StripSc.StripShield));
        Assert.True(mob.Sc.Has(StripSc.StripHelm));
    }
}
