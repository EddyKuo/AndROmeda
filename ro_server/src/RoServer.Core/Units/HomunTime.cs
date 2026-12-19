// SC_HOMUN_TIME (Renewal): the master's "homunculus summoned" status. It starts for AM_CALLHOMUN's level 1 duration
// whenever the homunculus appears (called, spawned after its creation, resurrected) and ends when it leaves (dead,
// vaporized, deleted); when the time runs out the homunculus rests. Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/homunculus.cpp:1161-1163 (hom_call), 1223-1225 (hom_recv_data), 1326-1328 (hom_ressurect),
//   245-247 (hom_dead), 285-287 (hom_vaporize); src/map/unit.cpp:4145-4151 (unit_free of a deleted homunculus);
//   src/map/status.cpp:13999-14002 (status_change_end: hom_vaporize(sd, HOM_ST_REST)).
// Found in the acceptance run: rAthena shows the 30 minute icon after @makehomun, ro_server showed nothing.
using RoServer.Core.Data;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public static class HomunTime
{
    /// <summary>The SC_HOMUN_TIME id of this data set (-1 when status.hpp does not have it).</summary>
    public static int Type(GameData? data) => data?.StatusChanges.IdOf("SC_HOMUN_TIME") ?? -1;

    /// <summary>sc_start(sd, sd, SC_HOMUN_TIME, 100, 1, skill_get_time(AM_CALLHOMUN, 1)).</summary>
    public static void Start(MapInstance? map, Player sd, GameData? data)
    {
        var type = Type(data);
        if (map is null || type < 0 || sd.Map != map) return;
        var time = data!.Skills.Get(SkillIds.AM_CALLHOMUN)?.GetTime(1) ?? 0;
        if (time <= 0) return;
        StatusChange.ScStart1(map, sd, sd, type, 100, 1, time);
    }

    /// <summary>status_change_end(sd, SC_HOMUN_TIME).</summary>
    public static void End(MapInstance? map, Player sd)
    {
        var type = Type(map?.Data);
        if (map is null || type < 0 || sd.Map != map) return;
        StatusChange.End(map, sd, type);
    }

    /// <summary>status_change_end's SC_HOMUN_TIME case: an active homunculus rests (needs 80 % HP, as AM_REST).</summary>
    public static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (bl is not Player sd || e.Type != Type(map.Data) || e.Type < 0) return;
        if (sd.Homun is { IsActive: true }) HomunculusPort.Vaporize(map, sd, HomState.Rest, map.Data);
    }
}
