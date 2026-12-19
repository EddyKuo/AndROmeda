using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>SA_MONOCELL, SA_CLASSCHANGE and SA_TAMINGMONSTER (Skills/SageSkills.cs).</summary>
public sealed class SageGapSkillTests
{
    private const short JobSage = 16;
    private static readonly Lazy<MobSummonDb> Summon = new(() => MobSummonDb.Load(TestData.Paths, TestData.Mobs));

    private static SkillEnv Env()
    {
        var env = new SkillEnv();
        var d = env.Data;
        env.Map.Data = new GameData
        {
            Items = d.Items, Maps = d.Maps, Jobs = d.Jobs, Refine = d.Refine, Battle = d.Battle, Status = d.Status,
            AttrFix = d.AttrFix, SizeFix = d.SizeFix, StatPoints = d.StatPoints, LevelPenalty = d.LevelPenalty, Mobs = d.Mobs,
            Skills = d.Skills, SkillTree = d.SkillTree, StatusChanges = d.StatusChanges, Produce = d.Produce, Abra = d.Abra,
            Spellbook = d.Spellbook, ItemGroups = d.ItemGroups, CreateArrow = d.CreateArrow, MobSummon = Summon.Value,
        };
        return env;
    }

    [Fact]
    public void MonocellTurnsAMonsterIntoAPoring()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out _, job: JobSage, baseLv: 99);
        var mob = env.AddMob("ORC_ZOMBIE", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.SA_MONOCELL, 1, env.Clock.NowMs, 0));
        Assert.Equal(1002, mob.Data.Id); // monocell.cpp: MOBID_PORING
    }

    [Fact]
    public void ClassChangePicksAnotherMonsterButNotOnABoss()
    {
        var env = Env();
        var p = env.AddPlayer(10, 10, out var client, job: JobSage, baseLv: 99);
        var mob = env.AddMob("ORC_ZOMBIE", 12, 10);
        var before = mob.Data.Id;
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.SA_CLASSCHANGE, 1, env.Clock.NowMs, 0));
        Assert.NotEqual(before, mob.Data.Id); // a MOBG_CLASSCHANGE monster
        var boss = env.AddMob("BAPHOMET", 14, 10);
        client.Clear();
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, boss, SkillIds.SA_CLASSCHANGE, 1, env.Clock.NowMs, 0));
        Assert.Equal("BAPHOMET", boss.Data.AegisName); // MD_STATUSIMMUNE: clif_skill_fail
        Assert.NotEmpty(client.Of<ZcAckTouseskill>());
    }

    [Fact]
    public void BeastlyHypnosisOpensTheCaptureCursor()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client, job: JobSage, baseLv: 99);
        var mob = env.AddMob("PORING", 12, 10);
        env.Run(() => UnitSkill.CastEndNoDamageId(env.Map, p, mob, SkillIds.SA_TAMINGMONSTER, 1, env.Clock.NowMs, 0));
        Assert.NotEmpty(client.Of<ZcStartCapture>()); // pet_catch_process_start(PET_CATCH_UNIVERSAL_ALL)
    }
}
