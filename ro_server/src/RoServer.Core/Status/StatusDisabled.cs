// Statuses a map type does not allow (db/status_disabled.txt, Data/StatusDb.Disabled). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/status.cpp:15696-15711 status_change_isDisabledOnMap_ (1 normal maps, 2 PvP, 4 GvG without WoE:TE, 8 battlegrounds,
//     16 WoE:TE, then the restricted zones), 15719-15741 status_change_clear_onChangeMap (status_db order; here sc_type order,
//     as Status/StatusMapChange.cs, inference: the same result, only the order of the end packets could differ),
//     10176-10177 (status_change_start fails), 4316-4326 and 9317-9323 (bNoWalkDelay's endless Endure is off where SC_ENDURE is);
//   src/map/clif.cpp:11089 (clif_parse_LoadEndAck on a map change);
//   src/map/map.cpp:4875-4890 (mapdata->zone: (1 << (zone + 1)) << 3 for "restricted <zone>").
//
// On purpose different: rAthena's status_change_isDisabledOnMap macro (status.cpp:127) passes `(m->zone << 3) != 0`, a bool,
// as the zone, so status_change_start and the Endure checks test bit 1 ("normal maps") on any restricted map and never the
// zone bits, while status_change_clear_onChangeMap tests the real zone. Here every check uses the real zone, as
// skill_nocast and job_noenter_map do (Skills/UnitSkill.NoCastHere, Api/WorldApiService.JobCanEnterMap). With rAthena's own
// status_disabled.txt (flags 16 and 28 only) the two give the same result (426-rathena-diff.md §7.2).
// ro_server keeps one restricted zone per map (MapFlags.Restricted), as the other zone checks do.
using RoServer.Core.Battle;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

public static class StatusDisabled
{
    /// <summary>status_change_isDisabledOnMap_ for SCDisabled flags on a map.</summary>
    public static bool OnMap(GameWorld world, string map, int disabled)
    {
        if (disabled == 0) return false;
        var f = world.MapFlags;
        var restricted = f.Get(map, MapFlags.Restricted);
        var zone = restricted > 0 && restricted < 27 ? (1 << (restricted + 1)) << 3 : 0; // map.cpp:4887
        return ((disabled & 1) != 0 && !WoeBattle.FlagVs2(world, map))
            || ((disabled & 2) != 0 && f.On(map, MapFlags.Pvp))
            || ((disabled & 4) != 0 && WoeBattle.FlagGvg2NoTe(world, map))
            || ((disabled & 8) != 0 && f.On(map, MapFlags.Battleground))
            || ((disabled & 16) != 0 && WoeBattle.FlagGvg2Te(world, map))
            || (disabled & zone) != 0;
    }

    /// <summary>status_change_isDisabledOnMap(type, map): the status cannot start on the map.</summary>
    public static bool OnMap(MapInstance map, int type) =>
        map.World is { } w && map.Data is { } data && data.StatusChanges.Get(type) is not null // status_db.validateStatus
        && OnMap(w, map.Name, data.StatusChanges.Disabled(type));

    /// <summary>bNoWalkDelay counts as Endure only where SC_ENDURE is allowed (status.cpp:4322, 9320).</summary>
    public static bool EndureAllowed(Player p) =>
        (p.Map ?? p.PendingMap) is not { } m || !OnMap(m, Sc.Endure);

    /// <summary>status_change_clear_onChangeMap (clif.cpp:11089): ends the statuses the new map does not allow.</summary>
    public static void ClearOnChangeMap(MapInstance map, Unit bl)
    {
        if (bl.Sc.Empty || map.World is not { } w || map.Data is not { } data || !data.StatusChanges.AnyDisabled) return;
        foreach (var e in bl.Sc.All.OrderBy(e => e.Type).ToList())
        {
            var disabled = data.StatusChanges.Disabled(e.Type);
            if (disabled == 0 || bl.Sc.Get(e.Type) != e) continue;
            if (OnMap(w, map.Name, disabled)) StatusChange.End(map, bl, e.Type);
        }
    }
}
