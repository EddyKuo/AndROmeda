// Skill units in rathena's map blocks (Skills/SkillUnits.cs, World/MapInstance.Blocks.cs). The expected orders are worked
// out by hand from upstream/rathena (commit 1c33058):
//   skill.cpp:11728 skill_initunit: map_addblock(unit), a BL_SKILL, so it goes to the head of the normal block list
//     (map.cpp:442-451; only BL_MOB uses block_mob); skill.cpp:11831 skill_delunit: map_delblock;
//   clif.cpp:9885 clif_parse_LoadEndAck: map_foreachinallrange(clif_getareachar, ..., BL_ALL), whose BL_SKILL case is
//     skill_getareachar_skillunit_visibilty_single (clif.cpp:5588-5590); the search walks the normal blocks, then the
//     monster blocks, rows of blocks by y then x (map.cpp:744-773);
//   unit.cpp:620-632 unit_walktoxy_timer: map_foreachinmovearea(clif_outsight, ..., BL_ALL), map_moveblock,
//     map_foreachinmovearea(clif_insight, ..., BL_ALL); the move area walks the blocks once, each block's normal list then
//     its monster list (map.cpp:1126-1180); clif_outsight's BL_SKILL case is clif_clearchar_skillunit (clif.cpp:5636-5638),
//     clif_insight's skill_getareachar_skillunit_visibilty_single (clif.cpp:5671-5673);
//   map_foreachinallarea with BL_CHAR|BL_SKILL (splash on Ice Wall and traps): skill units in the normal pass, so before
//     every monster (map.cpp:868-894).
// SkillEnv's map is 40x40: bxs = 5, the block of (x, y) is x/8 + (y/8)*5.
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillUnitBlockOrderTests
{
    private static SkillUnitCell Wall(SkillEnv env, Unit src, int x, int y) =>
        env.Run(() => SkillUnits.Place(env.Map, src, SkillIds.MG_SAFETYWALL, 1, x, y, env.Clock.NowMs))!.Units.Single();

    private static List<string> Seen(FakeClient c) => [.. c.Sent.Select(p => p switch
    {
        ZcNotifyVanish v => "-" + v.Gid,
        ZcSkillDisappear d => "-" + d.Gid,
        ZcNotifyStandentry s => "+" + s.Aid,
        ZcNotifyMoveentry m => "+" + m.Aid,
        ZcSkillEntry e => "+" + e.Aid,
        _ => null,
    }).OfType<string>()];

    [Fact]
    public void APlayerLoadingTheMapGetsTheSkillUnitsInTheirBlocksAmongTheOthers()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(39, 0, out _); // outside the loader's sight
        var a = env.AddPlayer(20, 20, out _); // block 12
        var s1 = Wall(env, caster, 21, 21); // block 12, after a: ahead of it
        var b = env.AddPlayer(22, 20, out _); // block 12, ahead of s1
        var s2 = Wall(env, caster, 10, 20); // block 11
        var m = env.AddMob("PORING", 20, 22); // block_mob 12
        var loader = env.AddPlayer(16, 16, out var cl); // block 12, sees [2, 30] x [2, 30]
        // normal blocks: 11 (s2), 12 (loader itself skipped, b, s1, a); then the monster blocks: 12 (m)
        Assert.Equal([$"+{s2.Id}", $"+{b.Id}", $"+{s1.Id}", $"+{a.Id}", $"+{m.Id}"], Seen(cl));
        Assert.NotEqual(caster.Id, loader.Id);
    }

    [Fact]
    public void AWalkingPlayerSeesSkillUnitsGoAndComeInBlockOrderAmongTheOthers()
    {
        // a walks one cell east, (20,30) -> (21,30): the outsight strip is x = 6, y 16..39 (blocks 10, 15, 20); the insight
        // strip is x = 35 (blocks 14, 19, 24)
        var env = new SkillEnv();
        var caster = env.AddPlayer(39, 0, out _);
        var b = env.AddPlayer(6, 25, out _); // block 15
        var w1 = Wall(env, caster, 6, 27); // block 15, ahead of b
        var cm = env.AddMob("PORING", 6, 35); // block_mob 20
        var f = env.AddPlayer(6, 38, out _); // block 20
        var w2 = Wall(env, caster, 35, 19); // block 14
        var g = env.AddPlayer(35, 18, out _); // block 14, ahead of w2
        var em = env.AddMob("PORING", 35, 20); // block_mob 14
        var d = env.AddPlayer(35, 28, out _); // block 19
        var a = env.AddPlayer(20, 30, out var ca);
        ca.Clear();
        env.Run(() => Assert.True(env.Map.WalkTo(a, 21, 30)));
        env.Advance(300);
        Assert.Equal((21, 30), (a.X, a.Y));
        // out of sight: block 15 (w1, b), block 20 (f, then the monster cm); into sight: block 14 (g, w2, then em), 19 (d)
        Assert.Equal([$"-{w1.Id}", $"-{b.Id}", $"-{f.Id}", $"-{cm.Id}", $"+{g.Id}", $"+{w2.Id}", $"+{em.Id}", $"+{d.Id}"],
            Seen(ca).Where(s => s != $"+{a.Id}"));
    }

    [Fact]
    public void ADeletedSkillUnitLeavesItsBlockAndAMovedOneGoesToTheHeadOfItsNewBlock()
    {
        var env = new SkillEnv();
        var caster = env.AddPlayer(39, 0, out _);
        var a = env.AddPlayer(20, 20, out _); // block 12
        var s1 = Wall(env, caster, 21, 21); // block 12
        var s2 = Wall(env, caster, 22, 22); // block 12, head
        int[] Order() => env.Run(() => env.Map.UnitsInRange(20, 20, 3, skills: true).Select(u => u.Id).ToArray());
        Assert.Equal([s2.Id, s1.Id, a.Id], Order());
        // skill_delunit: map_delblock
        var g2 = SkillUnits.Groups(env.Map).Single(g => g.Units.Contains(s2));
        env.Run(() => SkillUnits.DelUnit(env.Map, g2, s2));
        Assert.Equal([s1.Id, a.Id], Order());
        // skill_unit_move_unit_group (skill.cpp:12721): map_moveblock into block 6 and back into block 12 puts it at the head
        var g1 = SkillUnits.Groups(env.Map).Single(g => g.Units.Contains(s1));
        env.Run(() => SkillUnits.MoveGroup(env.Map, g1, -5, -5)); // (16, 16): block 12
        env.Run(() => SkillUnits.MoveGroup(env.Map, g1, -1, -1)); // (15, 15): block 6
        env.Run(() => SkillUnits.MoveGroup(env.Map, g1, 2, 2)); // (17, 17): block 12, head
        Assert.Equal((17, 17), (g1.Units[0].X, g1.Units[0].Y));
        Assert.Equal([g1.Units[0].Id, a.Id], env.Run(() => env.Map.UnitsInRange(18, 18, 3, skills: true).Select(u => u.Id).ToArray()));
        // a monster or a plain search never gets the skill units
        Assert.Equal([a.Id], env.Run(() => env.Map.UnitsInRange(18, 18, 3).Select(u => u.Id).ToArray()));
        Assert.DoesNotContain(env.Run(() => env.Map.Units.ToList()), u => u is SkillUnitBl);
    }

    [Fact]
    public void SplashOnMonstersAndSkillUnitsGetsTheSkillUnitsFirstInBlockOrder()
    {
        var env = new SkillEnv();
        var wiz = WizardSkillTests.Wizard(env, 39, 39, out _);
        var m = env.AddMob("PORING", 2, 2); // block_mob 0
        // two Ice Walls, the second in an earlier block row: block order puts it first, the group order would not
        env.Run(() => SkillImpls.Get(SkillIds.WZ_ICEWALL)!.CastEndPos2(env.Map, wiz, 20, 20, 1, env.Clock.NowMs, 0));
        env.Run(() => SkillImpls.Get(SkillIds.WZ_ICEWALL)!.CastEndPos2(env.Map, wiz, 20, 4, 1, env.Clock.NowMs, 0));
        var walls = SkillUnits.Groups(env.Map).Where(g => g.SkillId == SkillIds.WZ_ICEWALL).ToList();
        Assert.Equal(2, walls.Count);
        var hit = new List<int>();
        env.Run(() => SkillAttack.ForEachInArea(env.Map, 0, 0, 39, 39, wiz, SkillFlag.BctEnemy, bl => hit.Add(bl.Id), skillUnits: true));
        // the normal pass: the cells of the wall at y 4 (block row 0), then those at y 20 (row 2); then the monster pass
        var cells = env.Run(() => env.Map.UnitsInArea(0, 0, 39, 39, others: false, mobs: false, skills: true).Select(u => u.Id).ToList());
        Assert.Equal(10, cells.Count);
        Assert.All(cells.Take(5), id => Assert.Contains(walls[1].Units, c => c.Id == id));
        Assert.Equal([.. cells, m.Id], hit);
        Assert.Equal(cells, env.Run(() => SkillUnitBlocks.InArea(env.Map, 0, 0, 39, 39).Select(u => u.Id).ToList()));
    }
}
