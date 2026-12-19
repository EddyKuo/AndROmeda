using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>Crusader skills (Skills/CrusaderSkills.cs), their status changes and Battle/StatusDamage.cs.</summary>
public sealed class CrusaderSkillTests
{
    internal static Player Crusader(SkillEnv env, int x, int y, out FakeClient client)
    {
        var p = env.AddPlayer(x, y, out client, job: 14 /* JOB_CRUSADER */, baseLv: 99, dex: 99);
        foreach (var s in env.Data.Skills.All.Where(s => s.Name.StartsWith("SM_", StringComparison.Ordinal) || s.Name.StartsWith("CR_", StringComparison.Ordinal)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => SkillTree.Calc(p, env.Data));
        Assert.Equal(10, SkillTree.Check(p, SkillIds.CR_AUTOGUARD));
        p.Status = env.Data.Status.Calc(p);
        return p;
    }

    private static void Self(SkillEnv env, Player p, int skillId, int lv) =>
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, p, skillId, lv, env.Clock.NowMs, 0));

    [Fact]
    public void AutoGuardMakesSomeHitsMiss()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        Self(env, p, SkillIds.CR_AUTOGUARD, 10);
        Assert.Equal(30, p.Sc.Get(Sc.AutoGuard)!.Val2); // 5+5+4+4+3+3+2+2+1+1
        var results = Enumerable.Range(0, 40).Select(_ =>
        {
            var r = env.Run(() => Combat.BattleWeaponAttack(env.Map, mob, p, env.Clock.NowMs));
            env.Advance(500);
            return r;
        }).ToList();
        Assert.Contains(DamageLevel.Miss, results);
        Assert.Contains(client.Of<ZcUseSkill>(), u => u.SkillId == SkillIds.CR_AUTOGUARD && u.TargetAid == (uint)p.Id);
        // toggled off
        Self(env, p, SkillIds.CR_AUTOGUARD, 10);
        Assert.False(p.Sc.Has(Sc.AutoGuard));
    }

    [Fact]
    public void DefenderSlowsTheCrusader()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out _);
        var amotion = p.Status.Amotion;
        Self(env, p, SkillIds.CR_DEFENDER, 5);
        var def = p.Sc.Get(Sc.Defender)!;
        Assert.Equal((80, 0), (def.Val2, def.Val4));
        Assert.True(p.Status.Speed >= 200);
        Assert.Equal(amotion, p.Status.Amotion); // level 5 has no ASPD penalty
        Assert.Equal(1000, StatusDamage.Reduce(p, 0x01 | 0x10, 1000, 0)); // short range: untouched
        Assert.Equal(200, StatusDamage.Reduce(p, 0x01 | 0x40, 1000, 0)); // long range weapon: -80%
    }

    [Fact]
    public void ReflectShieldSendsPartOfAMeleeHitBack()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out var client);
        var mob = env.AddMob("GOLEM", 11, 10);
        Self(env, p, SkillIds.CR_REFLECTSHIELD, 10);
        Assert.Equal(40, p.Sc.Get(Sc.ReflectShield)!.Val2);
        var hp = mob.Hp;
        for (var i = 0; i < 5 && mob.Hp == hp; i++)
        {
            env.Run(() => Combat.BattleWeaponAttack(env.Map, mob, p, env.Clock.NowMs));
            env.Advance(2000);
        }
        Assert.True(mob.Hp < hp);
        Assert.Contains(client.Of<ZcNotifyAct>(), a => a.SrcId == mob.Id && a.TargetId == mob.Id && a.Type == (byte)DamageType.Endure);
    }

    [Fact]
    public void ProvidenceResistsHolyAndDemons()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out _);
        var friend = env.AddPlayer(11, 10, out _, job: 4);
        var holy = friend.Status.Bonus.SubEle[6];
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, friend, SkillIds.CR_PROVIDENCE, 5, env.Clock.NowMs, 0));
        Assert.Equal(25, friend.Sc.Get(Sc.Providence)!.Val2);
        Assert.Equal(holy + 25, friend.Status.Bonus.SubEle[6]);
        Assert.Equal(25, friend.Status.Bonus.SubRace[6]);
        // not on another crusader
        var other = env.AddPlayer(9, 10, out _, job: 14);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, other, SkillIds.CR_PROVIDENCE, 5, env.Clock.NowMs, 0));
        Assert.False(other.Sc.Has(Sc.Providence));
    }

    [Fact]
    public void SpearQuickenAddsCritAndFlee()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out _);
        var (cri, flee) = (p.Status.Cri, p.Status.Flee);
        Assert.True(env.Run(() => StatusChange.ScStart1(env.Map, p, p, Sc.SpearQuicken, 100, 10, 30_000)));
        Assert.Equal(cri + 300, p.Status.Cri);
        Assert.Equal(flee + 20, p.Status.Flee);
    }

    [Fact]
    public void HolyCrossAndSmiteRatios()
    {
        var env = new SkillEnv();
        var p = Crusader(env, 10, 10, out _);
        var mob = env.AddMob("GOLEM", 11, 10);
        int Ratio(int skillId, int lv) { var r = 100; env.Run(() => SkillImpls.Get(skillId)!.CalculateSkillRatio(Combat.Side(p), Combat.Side(mob), lv, ref r, 0)); return r; }
        Assert.Equal(100 + 350, Ratio(SkillIds.CR_HOLYCROSS, 10)); // no two-handed spear
        Assert.Equal(100 + 100, Ratio(SkillIds.CR_SHIELDCHARGE, 5));
        Assert.Equal(400, Ratio(SkillIds.CR_SHIELDBOOMERANG, 5));
    }
}
