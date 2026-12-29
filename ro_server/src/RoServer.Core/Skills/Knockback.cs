// Knockback. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp skill_blown 2219-2283, skill_attack_blow 2618-2678 (MG_FIREWALL pushes backwards, the default
//     pushes away from the attacker, then clif_fixpos);
//   src/map/unit.cpp unit_blown 1300-1360, unit_blown_immune 1376-1418;
//   src/map/path.cpp path_blownpos (path_blown_halt: yes stops at the first wall);
//   src/map/clif.cpp clif_blown 2193-2197 = clif_slide (ZC_HIGHJUMP 0x01ff, as rathena sends it at 20260219)
//     + clif_fixpos (ZC_STOPMOVE).
// A skill unit (trap) is pushed like rathena's BL_SKILL in unit_blown (unit.cpp:1300-1360; order46): unless its skill has
// UF_NOKNOCKBACK (unit_blown_immune UB_TARGET_TRAP, unit.cpp:1407-1412), it goes alone (no renewal skill has
// UF_KNOCKBACKGROUP) through skill_unit_move_unit (skill.cpp:12630-12653, SkillUnits.MoveUnit), which runs
// skill_unit_onplace on the new cell at once (unit48).
// Left out: WoE / battleground maps (map flags are not loaded), SC_SV_ROOTTWIST, unit_stop_stepaction.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Skills;

/// <summary>e_skill_blown.</summary>
[Flags]
public enum BlownFlag
{
    None = 0x00, DontSendPacket = 0x01, IgnoreNoKnockback = 0x02, NoKnockbackMap = 0x04, MdKnockbackImmune = 0x08,
    TargetNoKnockback = 0x10, TargetBasilica = 0x20,
}

public static class Knockback
{
    private const int MaxBlownCells = 25; // path_blownpos cap

    /// <summary>skill_blown: push target count cells away from src (dir -1) or opposite to dir. Returns the cells moved.</summary>
    public static int Blown(MapInstance map, Unit src, Unit target, int count, int dir, BlownFlag flag)
    {
        if (count == 0) return 0;
        if (target is SkillUnitBl su) return BlownSkillUnit(map, src, su, count, dir, flag);
        var checkflag = 0;
        if (src != target) checkflag |= 0x1; // offensive
        if ((flag & BlownFlag.IgnoreNoKnockback) == 0) checkflag |= 0x2; // knockback type
        // unit_blown_immune: a MD_KNOCKBACKIMMUNE monster stays (skill_trap_type&2 only matters for stop-type skills)
        if (target is Mob m && (checkflag & 0x1) != 0 && (m.Mode & MobMode.KnockbackImmune) != 0
            && ((checkflag & 0x2) != 0 || (map.Data!.Battle.Get("skill_trap_type", 0) & 0x2) == 0))
            return (flag & BlownFlag.MdKnockbackImmune) != 0 ? count : 0;
        // the target has special_state.no_knockback (bNoKnockback equipment; unit.cpp:1398-1400)
        if (target is Player tp && (checkflag & 0x3) != 0 && Status.StatusCalcPort.BonusOf(tp).NoKnockback)
            return (flag & BlownFlag.TargetNoKnockback) != 0 ? count : 0;
        if (dir == -1) dir = CalcDir(target, src.X, src.Y); // from target to src; pushed the other way
        int dx = 0, dy = 0;
        if (dir is >= 0 and < 8)
        {
            dx = -PathSearchPort.DirX[dir];
            dy = -PathSearchPort.DirY[dir];
        }
        if (target.Sc.Has(GuillotineCrossSc.RollingCutter)) StatusChange.End(map, target, GuillotineCrossSc.RollingCutter); // skill.cpp:2261-2262
        if (target.Sc.Has(SummonerSc.SuStoop)) StatusChange.End(map, target, SummonerSc.SuStoop); // skill.cpp:2259-2260
        WindhawkSkills.EndCresciveBolt(map, target); // skill.cpp:2263-2264
        SpiritHandlerSkills.Blown(map, target); // SC_KI_SUL_RAMPAGE (skill.cpp:2265-2266)
        return UnitBlown(map, target, dx, dy, count, flag);
    }

    /// <summary>
    /// skill_blown on a BL_SKILL target: unit_blown_immune returns UB_TARGET_TRAP (the full count, nothing moves) for a
    /// UF_NOKNOCKBACK skill; a skill unit has no status (tsc null). Then unit_blown: no unit_stop_walking, clif_outsight
    /// (BL_PC: ZC_SKILL_DISAPPEAR to the players that lose sight of it), skill_unit_move_unit (map_moveblock,
    /// skill_unit_effect(flag 1) on the new cell, then skill_getareachar_skillunit_visibilty: ZC_SKILL_ENTRY to the area),
    /// clif_insight (nothing: a skill unit has no view data for clif_getareachar_unit, clif.cpp:5038-5040), clif_blown
    /// (ZC_HIGHJUMP and ZC_STOPMOVE with the unit's id). An ensemble cell does not move in skill_unit_move_unit, yet the
    /// ZC_SKILL_DISAPPEAR before it and clif_blown at its old cell still go out and the count is returned (unit48).
    /// </summary>
    // Ported from rathena src/map/skill.cpp:2219-2275 and 12630-12653, src/map/unit.cpp:1300-1360 and 1376-1418
    // (commit 1c33058), GPL-3.0
    private static int BlownSkillUnit(MapInstance map, Unit src, SkillUnitBl su, int count, int dir, BlownFlag flag)
    {
        if (su.Group is not { } g || !su.Cell.Alive) return 0;
        if (map.Data!.Skills.Get(g.SkillId)?.UnitFlag.Contains("NoKnockback") == true) return count; // UB_TARGET_TRAP
        if (dir == -1) dir = CalcDir(su, src.X, src.Y);
        int dx = 0, dy = 0;
        if (dir is >= 0 and < 8)
        {
            dx = -PathSearchPort.DirX[dir];
            dy = -PathSearchPort.DirY[dir];
        }
        var (nx, ny) = BlownPos(map, su.Cell.X, su.Cell.Y, dx, dy, count);
        dx = nx - su.Cell.X;
        dy = ny - su.Cell.Y;
        if (dx != 0 || dy != 0)
        {
            if (SkillUnits.MoveUnit(map, g, su.Cell, nx, ny) is not { } moved) return 0;
            if ((flag & BlownFlag.DontSendPacket) == 0) // clif_blown(bl) at bl->x, bl->y: an ensemble cell did not move
            {
                map.SendArea(moved.X, moved.Y, new ZcHighjump { Aid = (uint)moved.Id, X = (ushort)moved.X, Y = (ushort)moved.Y }); // clif_slide
                map.SendArea(moved.X, moved.Y, new ZcStopmove { Aid = (uint)moved.Id, X = (ushort)moved.X, Y = (ushort)moved.Y }); // clif_fixpos
            }
        }
        return Math.Max(Math.Abs(dx), Math.Abs(dy));
    }

    /// <summary>map_calc_dir: the unit's own direction when the point is its own cell.</summary>
    private static int CalcDir(Unit bl, int x, int y) =>
        bl.X == x && bl.Y == y ? (int)bl.Dir : SkillUnits.CalcDir(bl.X, bl.Y, x, y);

    /// <summary>unit_blown: no path check, only the cells; sends clif_blown unless told not to.</summary>
    public static int UnitBlown(MapInstance map, Unit bl, int dx, int dy, int count, BlownFlag flag)
    {
        if (count == 0) return 0;
        var (nx, ny) = BlownPos(map, bl.X, bl.Y, dx, dy, count);
        Combat.StopWalking(map, bl, StopFlag.None);
        if (bl is Player)
        {
            UnitSkill.StopStepAction(bl); // unit.cpp:1318-1319
            bl.ToX = nx;
            bl.ToY = ny;
        }
        dx = nx - bl.X;
        dy = ny - bl.Y;
        if (dx != 0 || dy != 0)
        {
            var warped = map.MoveBlock(bl, nx, ny);
            if (!warped && (flag & BlownFlag.DontSendPacket) == 0) Blown(map, bl);
        }
        return Math.Max(Math.Abs(dx), Math.Abs(dy)); // distance()
    }

    /// <summary>clif_blown: clif_slide (ZC_HIGHJUMP) and clif_fixpos (ZC_STOPMOVE) to the area.</summary>
    public static void Blown(MapInstance map, Unit bl)
    {
        var slide = new ZcHighjump { Aid = (uint)bl.Id, X = (ushort)bl.X, Y = (ushort)bl.Y };
        map.SendArea(bl.X, bl.Y, slide);
        Units.Disguise.SendCopy(bl, slide, c => c.Aid = Units.Disguise.SelfId(bl)); // clif_slide: the copy (clif.cpp:10111-10115)
        Combat.FixPos(map, bl);
    }

    /// <summary>path_blownpos: step one cell at a time until count runs out or (path_blown_halt) a wall stops it.</summary>
    public static (int X, int Y) BlownPos(MapInstance map, int x0, int y0, int dx, int dy, int count)
    {
        count = Math.Min(count, MaxBlownCells);
        dx = Math.Sign(dx);
        dy = Math.Sign(dy);
        var halt = map.Data?.Battle.Get("path_blown_halt", 1) ?? 1;
        while (count > 0 && (dx != 0 || dy != 0))
        {
            if (!map.Cells.Walkable(x0 + dx, y0 + dy))
            {
                if (halt != 0) break;
                // attempt partial movement
                var fx = dx != 0 && map.Cells.Walkable(x0 + dx, y0);
                var fy = dy != 0 && map.Cells.Walkable(x0, y0 + dy);
                if (fx && fy)
                {
                    if (map.Random.Between(0, 99) < 50) dx = 0;
                    else dy = 0;
                }
                if (!fx) dx = 0;
                if (!fy) dy = 0;
            }
            x0 += dx;
            y0 += dy;
            count--;
        }
        return (x0, y0);
    }

    /// <summary>
    /// skill_check_unit_movepos: no move on battleground maps (check 1), GvG while WoE runs (2) or GvG-tagged maps (4).
    /// SC_SV_ROOTTWIST is not ported.
    /// </summary>
    // Ported from rathena src/map/skill.cpp skill_check_unit_movepos and map.hpp:962-985 (commit 1c33058), GPL-3.0
    public static bool CheckUnitMovePos(MapInstance map, int checkFlag, Unit bl, int x, int y, bool easy, bool checkpath)
    {
        var flags = map.World?.MapFlags;
        if (flags is not null)
        {
            if ((checkFlag & 1) != 0 && flags.On(map.Name, MapFlags.Battleground)) return false;
            // mapdata_flag_gvg without agit_flag (WoE times are not checked here)
            if ((checkFlag & 2) != 0 && (flags.On(map.Name, MapFlags.Gvg) || flags.On(map.Name, MapFlags.GvgTe))) return false;
            if ((checkFlag & 4) != 0 && (flags.On(map.Name, MapFlags.Gvg) || flags.On(map.Name, MapFlags.GvgTe)
                || flags.On(map.Name, MapFlags.GvgCastle) || flags.On(map.Name, MapFlags.GvgTeCastle))) return false;
        }
        return MovePos(map, bl, x, y, easy, checkpath);
    }

    /// <summary>unit_movepos: stop, check the path (if asked), turn towards the cell and move there at once.</summary>
    // Ported from rathena src/map/unit.cpp unit_movepos (commit 1c33058), GPL-3.0. The pet follow-up is left out.
    public static bool MovePos(MapInstance map, Unit bl, int x, int y, bool easy, bool checkpath)
    {
        Combat.StopWalking(map, bl, StopFlag.FixPos);
        Combat.StopAttack(map, bl);
        if (checkpath && (!map.Cells.Walkable(x, y) || PathSearchPort.Search(map.Cells, bl.X, bl.Y, x, y, easy) is null))
            return false; // unreachable
        bl.ToX = x;
        bl.ToY = y;
        if (bl.X != x || bl.Y != y) bl.Dir = (Dir)SkillUnits.CalcDir(bl.X, bl.Y, x, y);
        map.MoveBlock(bl, x, y);
        return true;
    }

    /// <summary>skill_attack_blow: after a skill hit (damage at least div), unless the target is the source or dead.</summary>
    public static void AttackBlow(MapInstance map, Unit dsrc, Unit target, int blewcount, int skillId, long tick, SkillUnitCell? cell = null)
    {
        if (blewcount == 0 || target == dsrc || target.IsDead) return;
        var dir = skillId == SkillIds.MG_FIREWALL ? (int)target.Dir : -1; // Fire Wall pushes backwards
        // WZ_STORMGUST: a random direction unless stormgust_knockback (skill.cpp:2633-2637)
        if (skillId is SkillIds.WZ_STORMGUST or NpcAttackSkills.NPC_STORMGUST2 && map.Data!.Battle.Get("stormgust_knockback", 1) == 0) dir = map.Random.Next(8);
        if (skillId == ClassicGapSkills.MC_CARTREVOLUTION && map.Data!.Battle.Get("cart_revo_knockback", 1) != 0) dir = 6; // Official servers push target to the West (skill.cpp:2637-2640)
        // Arrow Shower and Crimson Rock push away from the placed cell (skill_area_temp[4] / [5]); Arrow Shower from the caster
        // with arrow_shower_knockback off (skill.cpp:2641-2647)
        if (skillId is SkillIds.AC_SHOWER or WarlockSkills.WL_CRIMSONROCK)
            dir = skillId == SkillIds.AC_SHOWER && map.Data!.Battle.Get("arrow_shower_knockback", 1) == 0
                ? CalcDir(target, dsrc.X, dsrc.Y) : CalcDir(target, SkillAttack.AreaTemp[4], SkillAttack.AreaTemp[5]);
        // a skill unit's hit pushes away from the unit's cell (dsrc is the skill unit in skill_attack_blow)
        if (dir == -1 && cell is not null) dir = CalcDir(target, cell.X, cell.Y);
        Blown(map, dsrc, target, blewcount, dir, BlownFlag.None);
        Combat.FixPos(map, target);
    }
}
