// The statuses a unit loses when it leaves its map. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/unit.cpp:3612-3627 (unit_remove_map_: status_db.removeByStatusFlag(SCF_REMOVEONCHANGEMAP), SC_CLOAKING and
//     SC_CLOAKINGEXCEED for non-players, a self-cast SC_GOSPEL, an infinite SC_PROVOKE),
//   src/map/status.cpp:1138-1158 (StatusDatabase::removeByStatusFlag: status_db order, which is the sc_type order).
// Every MapInstance.Remove is a unit_remove_map: warps, logouts, respawns, dead monsters and companions leaving.
// The player's ground skills that end with these statuses (ensembles through SC_DANCING, the Mechanic fields through
// their master statuses) go through skill_delunitgroup, where Skills/SkillUsave.cs keeps the ones skill_usave saves.
// status_change_clear_onChangeMap (status_disabled.txt, the map zones) runs at LoadEnd: Status/StatusDisabled.cs.
// pc_setpos to another map first ends the SCF_REMOVEONMAPWARP statuses and restarts the SCF_RESTARTONMAPWARP ones
// (src/map/pc.cpp:6984-7000, status_db order; ro_server walks sc_type order, 推論 the same for one status): OnMapWarp.
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

public static class StatusMapChange
{
    /// <summary>unit_remove_map_ (unit.cpp:3612-3627): the map-change dispels, before the unit leaves the block list.</summary>
    public static void OnRemove(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty || map.Data is not { } data) return;
        foreach (var e in bl.Sc.All.OrderBy(e => e.Type).ToList())
            if (bl.Sc.Get(e.Type) == e && data.StatusChanges.Get(e.Type) is { } scdb && scdb.Flags.Contains("RemoveOnChangeMap"))
                StatusChange.End(map, bl, e.Type);
        if (bl is not Player)
        {
            StatusChange.End(map, bl, Sc.Cloaking);
            StatusChange.End(map, bl, Skills.GuillotineCrossSc.CloakingExceed);
        }
        if (bl.Sc.Get(Skills.PaladinSc.Gospel) is { Val4: Skills.SkillFlag.BctSelf }) StatusChange.End(map, bl, Skills.PaladinSc.Gospel);
        if (bl.Sc.Get(Sc.Provoke) is { Val4: 1 }) StatusChange.End(map, bl, Sc.Provoke); // End infinite provoke to prevent exploit
    }

    /// <summary>
    /// pc_setpos with state.changemap (pc.cpp:6984-7000), before the player leaves the old map and before
    /// ZC_NPCACK_MAPMOVE: SCF_REMOVEONMAPWARP ends (the Convex Mirror, Warm, Miracle, Cloaking ...), SCF_RESTARTONMAPWARP
    /// with a duration skill starts its timer again (SC_KNOWLEDGE). Runs for a player still loading too (state.changemap
    /// compares sd->mapindex, the map being loaded). Live batch 50 cm.
    /// </summary>
    public static void OnMapWarp(MapInstance map, Player sd)
    {
        if (sd.Sc.Empty || map.Data is not { } data) return;
        foreach (var e in sd.Sc.All.OrderBy(e => e.Type).ToList())
        {
            if (sd.Sc.Get(e.Type) != e || data.StatusChanges.Get(e.Type) is not { } scdb) continue;
            if (scdb.Flags.Contains("RemoveOnMapWarp")) StatusChange.End(map, sd, e.Type);
            if (scdb.Flags.Contains("RestartOnMapWarp") && scdb.Skill > 0 && sd.Sc.Get(e.Type) == e)
                StatusChange.Refresh(map, sd, e, Skills.UnitSkill.Time(map, scdb.Skill, e.Val1));
        }
    }
}
