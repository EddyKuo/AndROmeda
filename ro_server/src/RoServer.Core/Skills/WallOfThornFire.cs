// A fire ground unit touching a Wall of Thorn. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/skill.cpp:6774-6785 (skill_unit_onplace_timer: a BL_SKILL target of a fire-element group that is a Wall of Thorn
//     cell puts the wall's Fire Wall (flag 1) on its spot, and both groups end as UNT_USED_TRAPS with limit 0),
//   12163-12192 (skill_unit_timer_sub_onplace: the Land Protector check and battle_check_target before it),
//   15697-15704 (only units with UF_SKILL search BL_SKILL blocks: group->bl_flag).
// In db/re/skill_db.yml only GN_CRAZYWEED_ATK, GN_DEMONIC_FIRE and RL_FIRE_RAIN have Unit Flag Skill, and of those only
// GN_DEMONIC_FIRE has a fire Element; Fire Rain's is Weapon (ELE_WEAPON, not ELE_FIRE), so it never burns the wall here
// either. The rest of what such a unit does to a skill unit (its damage) is not part of this.
using RoServer.Core.Data;
using RoServer.Core.World;
using static RoServer.Core.Primitives.ElementType;

namespace RoServer.Core.Skills;

public static class WallOfThornFire
{
    /// <summary>One unit cell's pass over the skill units in its range. True when the group has turned into a used trap,
    /// so its onplace_timer does nothing for the characters (the switch on UNT_USED_TRAPS has no case).</summary>
    public static bool OnTimer(MapInstance map, SkillUnitGroup g, SkillUnitCell u, long tick)
    {
        if (map.Data is not { } data || data.Skills.Get(g.SkillId) is not { } sk || !sk.UnitFlag.Contains("Skill")) return false;
        if (sk.GetElement(g.SkillLv) != EleFire) return g.UnitId == SkillUnits.UntUsedTraps && Converted(g);
        // skill_unit_timer_sub_onplace: AoE skills are ineffective on Land Protector (land_protector_behavior 0: the unit's cell)
        if (!(sk.Inf2.Contains("IsSong") || sk.Inf2.Contains("IsTrap")) && !sk.Inf2.Contains("IgnoreLandProtector")
            && map.Data.Battle.Get("land_protector_behavior", 0) == 0 && map.Cells.HasCell(u.X, u.Y, MapCells.CellLandProtector))
            return false;
        var flag = SkillUnits.TargetFlag(sk);
        foreach (var wall in SkillUnits.Groups(map).Where(w => w != g && w.UnitId == GeneticSkills.UntWallOfThorn).ToList())
        {
            foreach (var wc in wall.Units.Where(c => c.Alive && u.Covers(c.X, c.Y)).ToList())
            {
                if (SkillUnitBlocks.Of(map, wc) is not { } su || !SkillUnitBlocks.CheckTarget(su, su, flag, g.SkillId)) continue;
                if (map.Find(wall.SrcId) is { } wallSrc)
                    SkillUnits.Place(map, wallSrc, wall.SkillId, wall.SkillLv, wall.Val3 >> 16, wall.Val3 & 0xffff, tick, 1);
                wall.Limit = g.Limit = 0;
                wall.UnitId = g.UnitId = SkillUnits.UntUsedTraps;
                Burned.AddOrUpdate(g, Marker);
                break; // the wall group is no longer UNT_WALLOFTHORN
            }
        }
        return g.UnitId == SkillUnits.UntUsedTraps && Converted(g);
    }

    private static readonly object Marker = new();
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SkillUnitGroup, object> Burned = new();

    private static bool Converted(SkillUnitGroup g) => Burned.TryGetValue(g, out _);
}
