// Status changes kept over logout (sc_data). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/chrif.cpp:1274-1316 chrif_save_scdata (the time left to each status's timer, INFINITE_TICK without one)
//   and 1320-1350 chrif_load_scdata (status_change_start with SCSTART_NOAVOID|NOTICKDEF|LOADED|NORATEDEF);
//   src/map/map.cpp:2266-2292 map_quit (statuses flagged NoSave, NoSaveInfinite when infinite, and the
//   debuff_on_logout ones end before the save); src/char/char_mapif.cpp:282-338, 946-985 (the sc_data rows, at most
//   50 read back).
// Differences: the rows are written with every save (as SkillStore does for cooldowns), not only when the player
// quits, so an autosave keeps the statuses running then; the NoSave filter is applied to the rows instead of ending
// the statuses (the player is leaving anyway). The rows are started when the player is first placed on a map
// (status timers live on map actors here), not on pc_authok. SC_PUSH_CART already comes back with the cart type of
// the char row (Items/Cart.cs), so a saved one is only used when the cart did not set it.
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

/// <summary>struct status_change_data: one saved status; Tick is the ms left, -1 for INFINITE_TICK.</summary>
public readonly record struct ScDataRow(int Type, long Tick, int Val1, int Val2, int Val3, int Val4);

public static class ScData
{
    /// <summary>INFINITE_TICK (timer.hpp:21) as sc_data stores it.</summary>
    public const long InfiniteTick = -1;

    /// <summary>chmapif_parse_askscdata: the char server sends at most 50 rows.</summary>
    public const int MaxLoaded = 50;

    private sealed class PendingBox { public List<ScDataRow> Rows = []; }
    private static readonly ConditionalWeakTable<Player, PendingBox> Pending = new();

    /// <summary>
    /// chrif_save_scdata after map_quit's filter: every status with the time left to its timer. Call on the
    /// player's map queue. Rows read at login but not started yet (the player never reached a map) are kept.
    /// </summary>
    public static List<ScDataRow> Capture(Player p, long now, GameData? data)
    {
        var rows = new List<ScDataRow>();
        var debuffOnLogout = data?.Battle.Get("debuff_on_logout", 0) ?? 0;
        foreach (var e in p.Sc.All)
        {
            var scdb = data?.StatusChanges.Get(e.Type);
            if (scdb is not null)
            {
                // No need to save infinite status
                if (scdb.Flags.Contains("NoSaveInfinite") && (e.Val4 > 0 || e.Timer is null)) continue;
                if (scdb.Flags.Contains("NoSave")) continue; // Status that are not saved
                var debuff = scdb.Flags.Contains("Debuff");
                if ((debuffOnLogout & 1) != 0 && debuff || (debuffOnLogout & 2) != 0 && !debuff) continue; // Removes status by config
            }
            long tick;
            if (e.Timer is { } timer)
            {
                if (timer.IsCancelled) continue; // not the status timer any more
                tick = timer.Due - now > 0 ? timer.Due - now : 0; // Negative tick does not necessarily mean that sc has expired
            }
            else tick = InfiniteTick; // Infinite duration
            rows.Add(new ScDataRow(e.Type, tick, e.Val1, e.Val2, e.Val3, e.Val4));
        }
        if (Pending.TryGetValue(p, out var box))
            lock (box) rows.AddRange(box.Rows.Where(r => rows.All(x => x.Type != r.Type)));
        return rows;
    }

    /// <summary>The rows read at login (chrif_load_scdata), started by ApplyLoaded once the player is on a map.</summary>
    public static void SetPending(Player p, IEnumerable<ScDataRow> rows)
    {
        var box = Pending.GetValue(p, _ => new PendingBox());
        lock (box) box.Rows = rows.Take(MaxLoaded).ToList();
    }

    public static IReadOnlyList<ScDataRow> PendingOf(Player p)
    {
        if (!Pending.TryGetValue(p, out var box)) return [];
        lock (box) return [.. box.Rows];
    }

    /// <summary>
    /// chrif_load_scdata: each saved status starts again as status_change_start(nullptr, sd, type, 10000, val1..4,
    /// tick, SCSTART_NOAVOID|SCSTART_NOTICKDEF|SCSTART_LOADED|SCSTART_NORATEDEF). Map queue, the player on the map.
    /// </summary>
    public static int ApplyLoaded(MapInstance map, Player p)
    {
        List<ScDataRow> rows;
        if (!Pending.TryGetValue(p, out var box)) return 0;
        lock (box)
        {
            rows = box.Rows;
            box.Rows = [];
        }
        var started = 0;
        var loaded = new HashSet<int>();
        foreach (var r in rows)
        {
            if (r.Type == Sc.PushCart && p.Sc.Has(Sc.PushCart)) continue; // the cart of the char row set it (Items/Cart.cs)
            var tick = r.Tick == InfiniteTick ? StatusChange.Infinite : Math.Max(0, r.Tick);
            if (StatusChange.Start(map, null, p, r.Type, 10000, r.Val1, r.Val2, r.Val3, r.Val4, tick,
                    ScStart.NoAvoid | ScStart.NoTickDef | ScStart.Loaded | ScStart.NoRateDef))
            {
                started++;
                loaded.Add(r.Type);
            }
        }
        // rathena has these in sc_display before clif_spawn, whose clif_efst_status_change_sub(sd, sd, AREA) shows them to
        // the player and the area (clif.cpp:1725); here they start after it, so they go out now, in list order
        ScDisplay.ShowLoaded(map, p, loaded);
        return started;
    }
}
