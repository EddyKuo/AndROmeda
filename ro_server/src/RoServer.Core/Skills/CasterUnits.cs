// The status part of map_moveblock (map.cpp:582-613): skill unit groups that follow their caster's step, and the
// Cloaking / Property Walk checks that share the branch. Ported from rathena src/map/map.cpp:582-613 (commit 1c33058),
// GPL-3.0. The guild auras (map.cpp:615-627) are GuildActiveSkills.MoveWithMaster; the group move itself is
// SkillUnits.MoveWithCaster (skill_unit_move_unit_group).
// The Shadow Form target check that comes before this branch (map.cpp:573-580) is ShadowChaserSkills.TargetMoved.
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Skills;

public static class CasterUnits
{
    /// <summary>
    /// After map_moveblock has put the unit on its new cell: a dancer's SC_DANCING group follows and nothing else in the
    /// branch runs (in RENEWAL the only dance unit is the ensemble UNT_MOONLIT, which stays); otherwise Cloaking's wall
    /// check, then SC_WARM, SC_BANDING, and SC_NEUTRALBARRIER_MASTER or else SC_STEALTHFIELD_MASTER take their group along,
    /// a Shadow Form caster too far from its target loses it, then Property Walk leaves a unit on the cell left.
    /// </summary>
    public static void OnMoved(MapInstance map, Unit bl, int x0, int y0)
    {
        int dx = bl.X - x0, dy = bl.Y - y0;
        if (bl.Sc.Get(ClownSc.Dancing) is { } dance)
        {
            Follow(map, dance.Val2, dx, dy);
            return;
        }
        AssassinSkills.OnMoved(map, bl); // SC_CLOAKING below level 3 away from the walls
        if (bl.Sc.Get(TaekwonSc.Warm) is { } warm) Follow(map, warm.Val4, dx, dy);
        if (bl.Sc.Get(RoyalGuardSc.Banding) is { } banding) Follow(map, banding.Val4, dx, dy);
        if (bl.Sc.Get(MechanicSc.NeutralBarrierMaster) is { } barrier) Follow(map, barrier.Val2, dx, dy);
        else if (bl.Sc.Get(MechanicSc.StealthFieldMaster) is { } stealth) Follow(map, stealth.Val2, dx, dy);
        ShadowChaserSkills.CasterMoved(map, bl); // Shadow Form Caster Moving (map.cpp:598-603)
        SorcererSkills.OnMoved(map, bl, x0, y0); // SC_PROPERTYWALK
    }

    /// <summary>skill_unit_move_unit_group(skill_id2group(id), ...): nothing when the group is gone.</summary>
    private static void Follow(MapInstance map, int groupId, int dx, int dy)
    {
        if (groupId != 0 && SkillUnits.Group(map, groupId) is { } g) SkillUnits.MoveWithCaster(map, g, dx, dy);
    }
}
