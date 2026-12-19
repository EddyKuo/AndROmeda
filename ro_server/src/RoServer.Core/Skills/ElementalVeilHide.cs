// SC_ELEMENTAL_VEIL hiding the fourth-job spirit. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/status.cpp:2262-2272 (status_check_skilluse, BL_HOM / BL_MER / BL_ELEM target: no skill on a veiled unit unless
//     the caster is a boss-class monster or has MD_DETECTOR; players have no MD_DETECTOR, status_calc_pc),
//   2335-2338 (status_check_visibility, BL_ELEM target: not seen by non-boss, non-detector sources).
using RoServer.Core.Data;
using RoServer.Core.Units;

namespace RoServer.Core.Skills;

public static class ElementalVeilHide
{
    /// <summary>True when src cannot see (or, skillTargeted, aim a skill at) the veiled target.</summary>
    public static bool Hides(Unit src, Unit target, bool skillTargeted)
    {
        if (target.Sc.Empty || !target.Sc.Has(ElementalMasterSc.ElementalVeil)) return false;
        if (skillTargeted ? target is not Companion : target is not Elemental || src is Npc) return false; // NPCs don't care (status.cpp:2315)
        var isBoss = src is Mob { Data.Class: MobClass.Boss };
        var isDetector = src is Mob m && (m.Mode & MobMode.Detector) != 0;
        return !isBoss && !isDetector;
    }
}
