using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// map_moveblock's following groups (map.cpp:582-613, Skills/CasterUnits.cs) through skill_unit_move_unit_group
/// (skill.cpp:12663-12753, SkillUnits.MoveWithCaster). Before rules47b these groups stayed where they were cast.
/// </summary>
public sealed class CasterUnitsTests
{
    private static SkillUnitGroup Cast(SkillEnv env, Player caster, int skillId, int sc, bool groupInVal2)
    {
        SkillUnitGroup g = null!;
        env.Run(() =>
        {
            g = SkillUnits.Place(env.Map, caster, skillId, 1, caster.X, caster.Y, env.Clock.NowMs)!;
            if (groupInVal2) StatusChange.Start(env.Map, null, caster, sc, 10000, 1, g.GroupId, 0, 0, StatusChange.Infinite);
            else StatusChange.Start(env.Map, null, caster, sc, 10000, 1, 0, 0, g.GroupId, StatusChange.Infinite);
        });
        return g;
    }

    // SC_WARM and SC_BANDING keep their group in val4 (map.cpp:589-592). The single cell moves with the caster's step:
    // clif_outsight's ZC_SKILL_DISAPPEAR to whoever loses sight of it, then ZC_SKILL_ENTRY to the new area
    // (skill_getareachar_skillunit_visibilty).
    [Theory]
    [InlineData(TaekwonSkills.SG_SUN_WARM, TaekwonSc.Warm)]
    [InlineData(RoyalGuardSkills.LG_BANDING, RoyalGuardSc.Banding)]
    public void TheSingleCellGroupsFollowTheCastersStep(int skillId, int sc)
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(20, 20, out _);
        var east = env.AddPlayer(34, 20, out var ec); // sees 20, not 19
        var west = env.AddPlayer(5, 20, out var wc); // sees 19, not 20
        var g = Cast(env, caster, skillId, sc, groupInVal2: false);
        var id = (uint)g.Units.Single().Id;
        ec.Clear();
        wc.Clear();
        env.Run(() => env.Map.MoveBlock(caster, 19, 20));
        var u = g.Units.Single();
        Assert.Equal((19, 20), (u.X, u.Y));
        Assert.Contains(ec.Of<ZcSkillDisappear>(), d => d.Gid == id);
        Assert.Contains(wc.Of<ZcSkillEntry>(), e => e.Aid == id && e.X == 19 && e.Y == 20);
        Assert.NotNull(east);
        Assert.NotNull(west);
    }

    // SC_NEUTRALBARRIER_MASTER keeps its 5x5 group in val2 (map.cpp:594-595). The column left behind ends the barrier on
    // whoever stands there (skill_unit_effect flag 4 into skill_unit_onleft, skill.cpp:7743-7746) and the new column
    // starts it at once (flag 1 into skill_unit_onplace, skill.cpp:6668-6671), before any unit timer runs.
    [Fact]
    public void TheNeutralBarrierMovesAndItsStatusFollowsAtOnce()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(20, 20, out _);
        var behind = env.AddPlayer(18, 20, out _); // west column of the 5x5
        var ahead = env.AddPlayer(23, 20, out _); // one column east of it
        var g = Cast(env, caster, MechanicSkills.NC_NEUTRALBARRIER, MechanicSc.NeutralBarrierMaster, groupInVal2: true);
        env.Advance(300);
        Assert.True(behind.Sc.Has(MechanicSc.NeutralBarrier));
        Assert.False(ahead.Sc.Has(MechanicSc.NeutralBarrier));
        var westColumn = g.Units.Where(u => u.X == 18).Select(u => u.Id).ToHashSet();
        env.Run(() =>
        {
            env.Map.MoveBlock(caster, 21, 20);
            Assert.False(behind.Sc.Has(MechanicSc.NeutralBarrier));
            Assert.True(ahead.Sc.Has(MechanicSc.NeutralBarrier));
        });
        Assert.Equal(Enumerable.Range(19, 5), g.Units.Select(u => u.X).Distinct().Order());
        // m_flag 1: the west column takes the place the east one would have moved to
        Assert.All(g.Units.Where(u => westColumn.Contains(u.Id)), u => Assert.Equal(23, u.X));
    }

    // SC_STEALTHFIELD_MASTER only when there is no SC_NEUTRALBARRIER_MASTER (map.cpp:594-597).
    [Fact]
    public void TheStealthFieldFollowsToo()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(20, 20, out _);
        var g = Cast(env, caster, MechanicSkills.NC_STEALTHFIELD, MechanicSc.StealthFieldMaster, groupInVal2: true);
        env.Run(() => env.Map.MoveBlock(caster, 20, 21));
        Assert.Equal(Enumerable.Range(19, 5), g.Units.Select(u => u.Y).Distinct().Order());
    }

    // While SC_DANCING is on, map_moveblock moves only the dance's group (an ensemble, which stays) and skips the rest of
    // the branch (map.cpp:582-584): a Warm group stays where it is.
    [Fact]
    public void ADancerTakesNothingElseAlong()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(20, 20, out _);
        var g = Cast(env, caster, TaekwonSkills.SG_SUN_WARM, TaekwonSc.Warm, groupInVal2: false);
        env.Run(() =>
        {
            StatusChange.Start(env.Map, null, caster, ClownSc.Dancing, 10000, ClownSkills.CG_MOONLIT, 0, 1, 0, StatusChange.Infinite);
            env.Map.MoveBlock(caster, 21, 20);
        });
        Assert.Equal(20, g.Units.Single().X);
    }
}
