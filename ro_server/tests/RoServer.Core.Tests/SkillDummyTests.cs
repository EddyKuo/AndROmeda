using RoServer.Core.Data;
using RoServer.Core.Skills;

namespace RoServer.Core.Tests;

/// <summary>skill_dummy2skill_id (Skills/SkillDummy.cs) and the bonuses that use it.</summary>
public sealed class SkillDummyTests
{
    [Fact]
    public void FollowUpHitsMapToTheirParentSkill()
    {
        var db = SkillData_.Skills;
        Assert.Equal(db.IdOf("EM_ELEMENTAL_BUSTER"), SkillDummy.ToSkillId(db, db.IdOf("EM_ELEMENTAL_BUSTER_POISON")));
        Assert.Equal(db.IdOf("TR_ROSEBLOSSOM"), SkillDummy.ToSkillId(db, db.IdOf("TR_ROSEBLOSSOM_ATK")));
        Assert.Equal(db.IdOf("ABC_FROM_THE_ABYSS"), SkillDummy.ToSkillId(db, db.IdOf("ABC_FROM_THE_ABYSS_ATK")));
        Assert.Equal(db.IdOf("WL_SUMMONSTONE"), SkillDummy.ToSkillId(db, db.IdOf("WL_SUMMON_ATK_GROUND")));
        Assert.Equal(SkillIds.SM_BASH, SkillDummy.ToSkillId(db, SkillIds.SM_BASH)); // not a follow-up
    }

    [Fact]
    public void ItemSkillAtkBonusOfTheParentCountsForTheFollowUp()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: 4262 /* Troubadour */, baseLv: 200);
        var db = env.Data.Skills;
        p.Status.Bonus.SkillAtk.Add(new ItemBonus { Id = db.IdOf("TR_ROSEBLOSSOM"), Val = 15 });
        p.Status.Bonus.SubSkill.Add(new ItemBonus { Id = db.IdOf("TR_ROSEBLOSSOM"), Val = 7 });
        Assert.Equal(15, env.Run(() => ThirdJobExtras.SkillAtkBonus(p, db.IdOf("TR_ROSEBLOSSOM_ATK")))); // pc.cpp:9577
        Assert.Equal(7, env.Run(() => ThirdJobExtras.SubSkillAtkBonus(p, db.IdOf("TR_ROSEBLOSSOM_ATK")))); // pc.cpp:9595
    }
}
