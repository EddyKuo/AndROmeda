// pc_jail and SC_JAILED: the GM jail commands and the macro detector's "Jail" punishment (macro_detection_punishment 1).
// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/pc.cpp:15671-15701 pc_jail (sec_pri at 49,75 or 24,75, SC_JAILED with a 60 s step),
//   src/map/status.cpp:10779-10784 (a running SC_JAILED keeps its jail data), 11704-11720 (status_change_start: off to jail,
//     val3 / val4 the way back), 13769-13772 (status_change_end: back from jail), 14564-14569 (status_change_timer: one
//     minute less each step, INT_MAX never runs out),
//   src/map/pc.cpp:1372-1384 (pc_makesavestatus: a jailed character keeps its last point in jail; Units/Player.cs SaveTo).
// The status itself (NoWarp, NoRemoveOnDead, NoDispell ...) comes from db/re/status.yml. @jail, @unjail / @discharge,
// @jailfor and @jailtime (jail55) call the same Start through Game API Admin.Jail / JailTime (Api/AdminApiService.Jail.cs,
// Modules.Gm GmCommands.Jail.cs).
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

public static class Jail
{
    /// <summary>MAP_JAIL (map.hpp).</summary>
    public const string MapName = "sec_pri";

    /// <summary>pc_jail: duration in minutes, int.MaxValue for no end, 0 ends the jail.</summary>
    public static void Start(MapInstance map, Player sd, int duration)
    {
        var data = map.Data;
        var mIndex = data?.MapIndex.IndexOf(MapName) ?? 0;
        var (x, y) = map.Random.Next(2) switch // Jail Locations
        {
            0 => (49, 75), // Jail #1
            _ => (24, 75), // Default Jail
        };
        duration = Math.Max(0, duration); // Can't be less than 0 seconds.
        if (duration > 0) StatusChange.ScStart4(map, null, sd, Sc.Jailed, 100, duration, mIndex, x, y, 60000);
        else StatusChange.End(map, sd, Sc.Jailed);
    }

    /// <summary>status_change_start SC_JAILED (status.cpp:11704-11720): into jail with the way back in val3 / val4.</summary>
    internal static void Started(MapInstance map, Unit bl, ref int val2, ref int val3, ref int val4)
    {
        if (bl is not Player sd || map.Data is not { } data) return;
        var here = data.MapIndex.IndexOf(map.Name);
        if (here != val2)
        {
            var pos = (sd.X & 0xFFFF) | (sd.Y << 16); // Current Coordinates
            // 1. Place in Jail (val2 -> Jail Map, val3 -> x, val4 -> y
            if (OnOrLoading(map, sd)) map.World?.WarpNow(sd, data.MapIndex.NameOf(val2), val3, val4, map.Random);
            else LeavingTable.AddOrUpdate(sd, Tuple.Create(data.MapIndex.NameOf(val2), val3, val4)); // pc_setpos on a player leaving the server
            // (pc_macro_detector_disconnect from map_quit): only its position changes, which chrif_save then writes
            // 2. Set restore point (val3 -> return map, val4 return coords
            val3 = here;
            val4 = pos;
        }
        else if (val3 == 0 || val3 == here)
        {
            // Use save point.
            val3 = data.MapIndex.IndexOf(sd.Character.SaveMap);
            val4 = (sd.Character.SaveX & 0xFFFF) | (sd.Character.SaveY << 16);
        }
    }

    /// <summary>
    /// Whether pc_setpos moves the player now: on the map, or still loading it (bl.prev == nullptr: rAthena changes the
    /// destination and tags a rewarp, pc.cpp:7115-7120, GameWorld.Warp does the same). Not a player leaving the server
    /// (map_quit, Player.LeavingServer), whose PendingMap is still the map it was on. jail55.
    /// </summary>
    private static bool OnOrLoading(MapInstance map, Player sd) =>
        !sd.LeavingServer && (sd.Map == map || sd.Map is null && sd.PendingMap == map);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Player, Tuple<string, int, int>> LeavingTable = new();
    /// <summary>
    /// pc_makesavestatus for a jailed character (pc.cpp:1372-1384): the position it is saved at, which is the jail it was
    /// sent to while leaving the server, if any; null to keep the current position.
    /// </summary>
    public static (string Map, int X, int Y)? LastPoint(Player sd) =>
        LeavingTable.TryGetValue(sd, out var t) ? (t.Item1, t.Item2, t.Item3) : null;

    /// <summary>status_change_timer SC_JAILED (status.cpp:14564-14569): true while the jail goes on (next step in 60 s).</summary>
    internal static bool Tick(StatusChangeEntry e) => e.Val1 == int.MaxValue || --e.Val1 > 0;

    /// <summary>status_change_end SC_JAILED (status.cpp:13769-13772): out of jail to val3 / val4 when still there.</summary>
    internal static void Ended(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (bl is not Player sd || map.Data is not { } data || !OnOrLoading(map, sd)) return; // leaving the server
        if (data.MapIndex.IndexOf(map.Name) != e.Val2) return; // Guess hes not in jail :P
        map.World?.WarpNow(sd, data.MapIndex.NameOf(e.Val3), e.Val4 & 0xFFFF, e.Val4 >> 16, map.Random);
    }
}
