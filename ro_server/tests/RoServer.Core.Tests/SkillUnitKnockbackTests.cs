// skill_blown on a skill unit (Skills/Knockback.cs BlownSkillUnit, Skills/SkillUnits.cs MoveUnit). Expected values follow
// rathena (commit 1c33058): skill.cpp:2219-2275 (skill_blown), unit.cpp:1300-1360 (unit_blown), 1376-1418
// (unit_blown_immune: UF_NOKNOCKBACK is UB_TARGET_TRAP), skill.cpp:12630-12653 (skill_unit_move_unit), clif.cpp:2193-2197
// (clif_blown). Before order46 a skill unit was never pushed. unit48: skill_unit_onplace on the new cell at once
// (skill.cpp:6357-6400, 12651) and the ensemble case (skill.cpp:12641-12642 after unit.cpp:1328).
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.Data;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class SkillUnitKnockbackTests
{
    [Fact]
    public void ATrapIsPushedAndItsAreaSeesItMove()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(20, 20, out _);
        var near = env.AddPlayer(24, 18, out var nc); // sees both cells
        var leaving = env.AddPlayer(9, 20, out var lc); // sees 22,20, not 25,20
        var g = env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_SKIDTRAP, 1, 22, 20, env.Clock.NowMs)!);
        var cell = g.Units.Single();
        nc.Clear();
        lc.Clear();
        var moved = env.Run(() =>
        {
            var su = SkillUnitBlocks.Of(env.Map, cell)!;
            return Knockback.Blown(env.Map, hunter, su, 3, -1, BlownFlag.None); // away from the hunter: east
        });
        Assert.Equal(3, moved);
        var now = g.Units.Single();
        Assert.Equal((cell.Id, 25, 20), (now.Id, now.X, now.Y));
        Assert.Equal((uint)cell.Id, lc.Of<ZcSkillDisappear>().Single().Gid); // clif_outsight BL_PC
        Assert.Empty(lc.Of<ZcHighjump>());
        // the area of the new cell: ZC_SKILL_ENTRY (skill_getareachar_skillunit_visibilty), then clif_blown
        var seq = nc.Sent.Where(p => p is ZcSkillEntry or ZcHighjump or ZcStopmove).ToList();
        Assert.Collection(seq,
            p => Assert.Equal((uint)cell.Id, ((ZcSkillEntry)p).Aid),
            p => Assert.Equal(((uint)cell.Id, (ushort)25, (ushort)20), (((ZcHighjump)p).Aid, ((ZcHighjump)p).X, ((ZcHighjump)p).Y)),
            p => Assert.Equal((uint)cell.Id, ((ZcStopmove)p).Aid));
        Assert.Empty(nc.Of<ZcSkillDisappear>());
        // the block went along: a range search at the new cell finds it
        Assert.Contains(env.Run(() => env.Map.UnitsInRange(25, 20, 0, skills: true).Select(u => u.Id).ToList()), id => id == cell.Id);
    }

    [Fact]
    public void AnUfNoKnockbackUnitStaysButCountsAsPushed()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(20, 20, out _);
        var g = env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_ANKLESNARE, 1, 22, 20, env.Clock.NowMs)!);
        var cell = g.Units.Single();
        var moved = env.Run(() => Knockback.Blown(env.Map, hunter, SkillUnitBlocks.Of(env.Map, cell)!, 3, -1, BlownFlag.None));
        Assert.Equal(3, moved); // UB_TARGET_TRAP returns the count
        Assert.Equal((22, 20), (g.Units.Single().X, g.Units.Single().Y));
    }

    // skill_reveal_trap_inarea (skill.cpp:4078-4108): map_foreachinallarea(..., BL_SKILL) walks the 8x8 blocks row by row,
    // each block newest first (map.cpp:442-451, 719-911), and each revealed trap goes to its area at once
    // (skill_getareachar_skillunit_visibilty). A and B share block (1, 1), C is in block (2, 1): B, A, C.
    [Fact]
    public void HiddenTrapsAreRevealedInBlockOrder()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(5, 5, out _);
        var viewer = env.AddPlayer(14, 14, out var vc); // not in the hunter's party: hidden traps show as UNT_DUMMYSKILL
        int Place(int x, int y) => env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_SKIDTRAP, 1, x, y, env.Clock.NowMs)!).Units.Single().Id;
        var a = Place(10, 10);
        var b = Place(12, 12);
        var c = Place(17, 9);
        Assert.All(vc.Of<ZcSkillEntry>(), e => Assert.Equal(0, e.IsVisible));
        vc.Clear();
        env.Run(() => SkillUnits.RevealTraps(env.Map, 10, 13, 10));
        var shown = vc.Of<ZcSkillEntry>().ToList();
        Assert.Equal([(uint)b, (uint)a, (uint)c], shown.Select(e => e.Aid));
        Assert.All(shown, e => Assert.Equal(1, e.IsVisible));
    }
    // skill_unit_move_unit (skill.cpp:12630-12653): map_moveblock, then map_foreachincell(skill_unit_effect, ..., 1) on the
    // new cell, then ZC_SKILL_ENTRY. skill_unit_onplace lets go of a target held by SC_VACUUM_EXTREME that stands on a
    // Land Protector cell (skill.cpp:6395-6396) before its switch, so the trap ends it the moment it lands. Before unit48
    // nothing ran until the next unit timer, whose onplace_timer has no such check.
    [Fact]
    public void ATrapKnockedOntoAVacuumExtremeTargetOnLandProtectorLetsItGoAtOnce()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(20, 20, out _);
        var mob = env.AddMob("ORC_ZOMBIE", 25, 20);
        env.Map.Cells.SetCell(25, 20, MapCells.CellLandProtector, true);
        env.Run(() => StatusChange.ScStart4(env.Map, hunter, mob, SorcererSc.VacuumExtreme, 10000, 5, 0, (25 << 16) | 20, 0, 10000));
        Assert.True(mob.Sc.Has(SorcererSc.VacuumExtreme));
        var g = env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_SKIDTRAP, 1, 22, 20, env.Clock.NowMs)!);
        var cell = g.Units.Single();
        Assert.Equal(3, env.Run(() => Knockback.Blown(env.Map, hunter, SkillUnitBlocks.Of(env.Map, cell)!, 3, -1, BlownFlag.None)));
        Assert.Equal((25, 20), (g.Units.Single().X, g.Units.Single().Y));
        Assert.False(mob.Sc.Has(SorcererSc.VacuumExtreme)); // no unit timer ran
    }

    // Without the Land Protector cell skill_unit_onplace does nothing for a trap (no case in its switch): the target is
    // still held, and only the next unit timer (skill_unit_onplace_timer) springs the trap, as before.
    [Fact]
    public void ATrapKnockedOntoATargetDoesNothingBeforeTheUnitTimer()
    {
        var env = new SkillEnv();
        var hunter = env.AddPlayer(20, 20, out _);
        var mob = env.AddMob("ORC_ZOMBIE", 25, 20);
        env.Run(() => StatusChange.ScStart4(env.Map, hunter, mob, SorcererSc.VacuumExtreme, 10000, 5, 0, (25 << 16) | 20, 0, 10000));
        var g = env.Run(() => SkillUnits.Place(env.Map, hunter, SkillIds.HT_SKIDTRAP, 1, 22, 20, env.Clock.NowMs)!);
        var hp = mob.Hp;
        env.Run(() => Knockback.Blown(env.Map, hunter, SkillUnitBlocks.Of(env.Map, g.Units.Single())!, 3, -1, BlownFlag.None));
        Assert.True(mob.Sc.Has(SorcererSc.VacuumExtreme));
        Assert.Equal((25, 20, hp), (mob.X, mob.Y, mob.Hp));
        Assert.NotEqual(SkillUnits.UntUsedTraps, g.UnitId);
    }

    // unit_blown (unit.cpp:1325-1356) sends clif_outsight before skill_unit_move_unit, which then refuses to move an
    // ensemble cell (skill.cpp:12641-12642); clif_blown still goes out at the cell's own position and the count comes
    // back. So the players at the edge lose the cell (ZC_SKILL_DISAPPEAR) though it stays. In renewal the only UF_ENSEMBLE
    // unit is CG_MOONLIT (db/re/skill_db.yml). Before unit48 nothing was sent and 0 came back.
    [Fact]
    public void AnEnsembleCellStaysButItsEdgeLosesItAndTheAreaGetsTheBlow()
    {
        var env = new SkillEnv();
        var bard = env.AddPlayer(20, 20, out _);
        var near = env.AddPlayer(24, 18, out var nc);
        var leaving = env.AddPlayer(9, 20, out var lc); // sees 22,20, not 25,20
        var g = env.Run(() => SkillUnits.Place(env.Map, bard, ClownSkills.CG_MOONLIT, 1, 22, 20, env.Clock.NowMs)!);
        var cell = g.Units.First(u => u.X == 22 && u.Y == 20);
        nc.Clear();
        lc.Clear();
        var moved = env.Run(() => Knockback.Blown(env.Map, bard, SkillUnitBlocks.Of(env.Map, cell)!, 3, -1, BlownFlag.None));
        Assert.Equal(3, moved);
        Assert.Contains(g.Units, u => u.Id == cell.Id && u.X == 22 && u.Y == 20);
        Assert.Equal((uint)cell.Id, lc.Of<ZcSkillDisappear>().Single().Gid);
        Assert.Empty(nc.Of<ZcSkillDisappear>());
        Assert.Empty(nc.Of<ZcSkillEntry>());
        var seq = nc.Sent.Where(p => p is ZcHighjump or ZcStopmove).ToList();
        Assert.Collection(seq,
            p => Assert.Equal(((uint)cell.Id, (ushort)22, (ushort)20), (((ZcHighjump)p).Aid, ((ZcHighjump)p).X, ((ZcHighjump)p).Y)),
            p => Assert.Equal(((uint)cell.Id, (ushort)22, (ushort)20), (((ZcStopmove)p).Aid, ((ZcStopmove)p).X, ((ZcStopmove)p).Y)));
        Assert.Single(lc.Of<ZcHighjump>()); // the old cell's area still has the leaving player
    }
}
