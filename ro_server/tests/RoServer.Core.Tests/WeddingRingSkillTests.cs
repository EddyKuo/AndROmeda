using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// The wedding ring skills (Skills/WeddingRingSkills.cs), equipment-granted skills (SkillTree.AddItemSkill), the
/// WE_CALLPARTNER skill list order, the job change looks and a GM under @hide. Expected values follow rathena
/// (commit 1c33058) and the rAthena traces recorded on 2026-12-14 (docs/4-status/43-testing/438-ro-server-acceptance.md).
/// </summary>
public sealed class WeddingRingSkillTests
{
    [Fact]
    public void RingSkillIdsMatchTheDatabase()
    {
        var env = new SkillEnv();
        Assert.Equal(WeddingRingSkills.WE_MALE, env.Data.Skills.IdOf("WE_MALE"));
        Assert.Equal(WeddingRingSkills.WE_FEMALE, env.Data.Skills.IdOf("WE_FEMALE"));
        Assert.Equal(WeddingRingSkills.WE_CALLALLFAMILY, env.Data.Skills.IdOf("WE_CALLALLFAMILY"));
        Assert.Equal(WeddingRingSkills.WE_ONEFOREVER, env.Data.Skills.IdOf("WE_ONEFOREVER"));
        Assert.Equal(WeddingRingSkills.WE_CHEERUP, env.Data.Skills.IdOf("WE_CHEERUP"));
        Assert.Equal(WeddingRingSkills.WE_BABY, env.Data.Skills.IdOf("WE_BABY"));
        Assert.Equal(WeddingRingSkills.ScProtectExp, env.Data.StatusChanges.IdOf("PROTECTEXP"));
        Assert.Equal(WeddingRingSkills.ScCheerUp, env.Data.StatusChanges.IdOf("CHEERUP"));
    }

    [Fact]
    public void MaleAndFemaleAimAtThePartner()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _);
        // unit.cpp:2158-2168: no partner drops the request; other skills keep their target
        Assert.Equal(0, WeddingRingSkills.Target(env.Map, p, WeddingRingSkills.WE_MALE));
        Assert.Null(WeddingRingSkills.Target(env.Map, p, SkillIds.AL_HEAL));
        // a partner that is not online: clif_skill_fail
        p.Character.PartnerId = 999_999;
        Assert.Equal(-1, WeddingRingSkills.Target(env.Map, p, WeddingRingSkills.WE_FEMALE));
    }

    [Fact]
    public void CheerUpAddsThreeToEveryStat()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 7, baseLv: 50);
        var before = Combat.StatusOf(p);
        var (str, agi, vit, intel, dex, luk) = (before.Str, before.Agi, before.Vit, before.Int, before.Dex, before.Luk);
        env.Run(() => StatusChange.Start(env.Map, p, p, WeddingRingSkills.ScCheerUp, 10000, 1, 60_000, ScStart.NoAvoid));
        var after = Combat.StatusOf(p);
        Assert.Equal((str + 3, agi + 3, vit + 3, intel + 3, dex + 3, luk + 3), (after.Str, after.Agi, after.Vit, after.Int, after.Dex, after.Luk));
    }

    [Fact]
    public void ProtectExpRemovesTheDeathPenalty()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 7, baseLv: 50);
        p.Character.BaseExp = 100_000;
        p.Character.JobExp = 100_000;
        var plain = Experience.DeathPenalty(p, env.Data);
        env.Run(() => StatusChange.Start(env.Map, p, p, WeddingRingSkills.ScProtectExp, 10000, 1, 300_000, ScStart.NoAvoid));
        Assert.True(WeddingRingSkills.NoDeathPenalty(p));
        Assert.Equal((0L, 0L), Experience.DeathPenalty(p, env.Data)); // pc.cpp:10000 sc.cant.deathpenalty
        if (env.Data.Battle.Get("death_penalty_type", 0) != 0) Assert.NotEqual((0L, 0L), plain);
    }

    [Fact]
    public void EquipmentSkillsAreTemporaryAndCallPartnerComesAfterTheList()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: 7, baseLv: 50);
        env.Run(() =>
        {
            SkillTree.AddItemSkill(p, WeddingRingSkills.WE_MALE, 1, false);
            SkillTree.AddItemSkill(p, WeddingSkills.WE_CALLPARTNER, 1, false);
        });
        Assert.Equal(1, SkillTree.Check(p, WeddingRingSkills.WE_MALE));
        client.Clear();
        env.Run(() => SkillTree.SendList(p, env.Data));
        // clif_skillinfoblock (clif.cpp:5712-5716, 5751-5755): WE_CALLPARTNER is not in the list but follows it
        var sent = client.Sent.ToList();
        var list = Assert.IsType<ZcSkillinfoList>(sent[0]);
        Assert.Contains(list.Skills, s => s.Id == WeddingRingSkills.WE_MALE && s.UpFlag == 0);
        Assert.DoesNotContain(list.Skills, s => s.Id == WeddingSkills.WE_CALLPARTNER);
        Assert.Equal(WeddingSkills.WE_CALLPARTNER, Assert.IsType<ZcAddSkill>(sent[1]).Skill.Id);
        Assert.Equal(WeddingSkills.WE_CALLPARTNER, Assert.IsType<ZcSkillinfoUpdate2>(sent[2]).SkillId);
    }

    [Fact]
    public void JobChangeSendsTheEquipmentLooks()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        env.Learn(p, SkillIds.NV_BASIC, 9);
        Assert.True(env.Run(() => SkillTree.JobChange(env.Map, p, env.Data, 2, 0)));
        // pc_equiplookall (pc.cpp:11097-11107): weapon, shoes, the three headgears and the robe, in that order
        var looks = client.Of<ZcSpriteChange2>().Where(s => s.Aid == p.Id).Select(s => (int)s.Type).ToList();
        Assert.Equal([2, 9, 3, 4, 5, 12], looks.SkipWhile(t => t != 2).Take(6));
    }

    [Fact]
    public void AGmUnderHideIsNotATarget()
    {
        var env = new SkillEnv();
        var mob = env.AddMob("PORING", 12, 10);
        var gm = env.AddPlayer(10, 10, out _);
        Assert.True(Combat.CanTarget(mob, gm));
        gm.Character.Option |= 0x40; // OPTION_INVISIBLE (@hide)
        Assert.False(Combat.CanTarget(mob, gm)); // status.cpp:2243-2244
        Assert.False(Combat.IsEnemy(mob, gm)); // battle.cpp:7916
    }
}
