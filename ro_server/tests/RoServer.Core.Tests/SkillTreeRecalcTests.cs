using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// status_calc_pc builds the skill tree again every time (pc_calc_skilltree, status.cpp:3767-3769) and refreshes the
/// client when it changed (4968-4983: clif_deleteskill for each lost skill, then clif_skillinfoblock). Item 217 left this to
/// the job change only (handoff live47); the tree entries with a base or job level (skill_tree.yml LK_BERSERK JobLevel 50,
/// the Summoner's BaseLevel 100 skills) showed up only after the next job change or login.
/// </summary>
public sealed class SkillTreeRecalcTests
{
    private const short JobLordKnight = 4008, JobSummoner = 4218;

    private static Player WithSkills(SkillEnv env, short job, int baseLv, int jobLv, out FakeClient client, params string[] prefixes)
    {
        var p = env.AddPlayer(10, 10, out client, job: job, baseLv: baseLv);
        p.Character.JobLevel = (short)jobLv;
        foreach (var s in env.Data.Skills.All.Where(s => prefixes.Any(s.Name.StartsWith)))
            p.Skills[s.Id] = s.MaxLevel;
        env.Run(() => { SkillTree.Calc(p, env.Data); StatusNotify.Recalc(p, env.Data); });
        client.Clear();
        return p;
    }

    private static int Id(SkillEnv env, string name) => env.Data.Skills.IdOf(name);

    [Fact]
    public void JobLevel50ShowsLordKnightBerserkRightAway()
    {
        var env = new SkillEnv();
        var p = WithSkills(env, JobLordKnight, 99, 49, out var c, "SM_", "KN_", "LK_");
        var berserk = Id(env, "LK_BERSERK");
        Assert.DoesNotContain(berserk, p.SkillState.Tree); // JobLevel: 50
        env.Run(() => PlayerCommands.ChangeJobLevel(p, env.Data, 1));
        Assert.Contains(berserk, p.SkillState.Tree);
        Assert.Contains(c.Of<ZcSkillinfoList>(), l => l.Skills.Any(s => s.Id == berserk)); // clif_skillinfoblock
        Assert.Empty(c.Of<ZcSkillinfoDelete>());
    }

    [Fact]
    public void BaseLevelBelow100TakesTheSummonersLevel100SkillsAway()
    {
        var env = new SkillEnv();
        var p = WithSkills(env, JobSummoner, 100, 50, out var c, "SU_");
        var hiss = Id(env, "SU_HISS");
        var flock = Id(env, "SU_POWEROFFLOCK");
        Assert.Contains(hiss, p.SkillState.Tree);
        env.Run(() => PlayerCommands.ChangeBaseLevel(p, env.Data, -1));
        Assert.DoesNotContain(hiss, p.SkillState.Tree);
        Assert.Equal(0, SkillTree.Check(p, hiss));
        List<IPacket> sent;
        lock (c.Sent) sent = [.. c.Sent];
        var deleted = sent.OfType<ZcSkillinfoDelete>().Select(d => (int)d.SkillId).ToList();
        Assert.Contains(hiss, deleted);
        Assert.Contains(flock, deleted);
        Assert.Equal(deleted.Order(), deleted); // the status.skill[] order (status.cpp:4975-4979)
        // the deletes, then the list without them
        var list = sent.FindIndex(x => x is ZcSkillinfoList);
        Assert.True(list > sent.FindLastIndex(x => x is ZcSkillinfoDelete));
        Assert.DoesNotContain(((ZcSkillinfoList)sent[list]).Skills, s => s.Id == hiss);
    }

    [Fact]
    public void ARecalculationThatLeavesTheTreeAloneSendsNoList()
    {
        var env = new SkillEnv();
        var p = WithSkills(env, JobLordKnight, 99, 50, out var c, "SM_", "KN_", "LK_");
        env.Run(() => StatusNotify.Recalc(p, env.Data));
        Assert.Empty(c.Of<ZcSkillinfoList>());
        Assert.Empty(c.Of<ZcSkillinfoDelete>());
    }
}
