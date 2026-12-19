// bonus_script: timed item-style scripts on a player, run by every status calculation until they expire.
// Ported from rathena src/map/pc.cpp:15008-15200 (pc_bonus_script, pc_bonus_script_add, pc_bonus_script_free_entry,
// pc_bonus_script_timer, pc_bonus_script_clear) and src/map/script.cpp:23863-23900 (BUILDIN_FUNC(bonus_script))
// and src/map/chrif.cpp:1616-1715 (chrif_bsdata_save, chrif_bsdata_received) (commit 1c33058), GPL-3.0. The scripts
// run in StatusCalcPort before the pet bonus, like status_calc_pc. Saved with the character in table bonus_script
// (Modules.Persistence/BonusScriptStore.cs, at most MAX_PC_BONUS_SCRIPT rows). The removals: death (pc_dead), damage
// (status_damage), Madogear on / off (pc_setoption), logout (BSF_REM_ON_LOGOUT and debuff_on_logout) and
// bonus_script_clear. ClearBuffs is the part of status_change_clear_buffs, and Dispell / Clearance / Banishing Buster
// call Clear with their flag (skills/mage/dispell.cpp:36-38, skills/acolyte/clearance.cpp:35-37,
// skills/gunslinger/banishingbuster.cpp:82-85).
// Left out: the duration icon's tick on map change; the callers of ClearBuffs / the skill flags live in the skill
// files (there is no status_change_clear_buffs in Core yet).
using System.Runtime.CompilerServices;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Status;

/// <summary>One s_bonus_script_entry: the script (as an item for the status calculation) and when it expires.</summary>
public sealed class BonusScriptEntry
{
    public required string Script { get; init; }
    public required ItemData Item { get; init; }
    public int Flag { get; init; }
    public int Icon { get; init; }
    /// <summary>0 none, 1 buff, 2 debuff.</summary>
    public int Type { get; init; }
    /// <summary>The world-clock tick it expires at.</summary>
    public long Tick { get; set; }
    internal TimerHandle? Timer { get; set; }
}

/// <summary>One bonus_script row: the time left in ms (bonus_script_data).</summary>
public sealed record BonusScriptRow(string Script, long Tick, int Flag, int Type, int Icon);

public static class BonusScripts
{
    // e_bonus_script_flags (status.hpp:3187-3207)
    public const int BsfRemAll = 0x0, BsfRemOnDead = 0x001, BsfRemOnDispell = 0x002, BsfRemOnClearance = 0x004,
        BsfRemOnBanishingBuster = 0x010, BsfRemOnRefresh = 0x020, BsfRemOnLuxanima = 0x040, BsfRemOnMadogear = 0x080,
        BsfRemOnDamaged = 0x100, BsfRemOnLogout = 0x008, BsfPermanent = 0x200, BsfForceReplace = 0x400,
        BsfForceDuplicate = 0x800, BsfRemBuff = 0x4000, BsfRemDebuff = 0x8000;
    /// <summary>EFST_BLANK.</summary>
    public const int EfstBlank = -1;
    /// <summary>MAX_BONUS_SCRIPT_LENGTH (mmo.hpp).</summary>
    public const int MaxLength = 512;
    /// <summary>MAX_PC_BONUS_SCRIPT (mmo.hpp:112).</summary>
    public const int MaxSaved = 50;

    private sealed class PendingBox { public List<BonusScriptRow> Rows = []; }
    private static readonly ConditionalWeakTable<Player, PendingBox> Pending = new();

    private static readonly ConditionalWeakTable<Player, List<BonusScriptEntry>> Lists = new();

    private static List<BonusScriptEntry> Of(Player p) => Lists.GetValue(p, _ => []);

    /// <summary>The running entries (a copy).</summary>
    public static IReadOnlyList<BonusScriptEntry> Entries(Player p)
    {
        var list = Of(p);
        lock (list) return [.. list];
    }

    /// <summary>The scripts status_calc_pc runs (pc_bonus_script).</summary>
    internal static IEnumerable<ItemData> Items(Player p) => Entries(p).Select(e => e.Item);

    /// <summary>
    /// pc_bonus_script_add + linkdb_insert + status_calc_pc: adds the script for durationMs. A script already running
    /// is extended with BSF_FORCE_REPLACE, added again with BSF_FORCE_DUPLICATE, else not added. Value = added.
    /// </summary>
    public static bool Add(MapInstance map, Player sd, GameData data, string script, long durationMs, int icon, int flag, int type)
    {
        var list = Of(sd);
        var now = map.Now;
        lock (list)
        {
            // Duplication checks
            foreach (var e in list)
            {
                if (!string.Equals(e.Script, script, StringComparison.OrdinalIgnoreCase)) continue;
                var newdur = now + durationMs;
                if ((flag & BsfForceReplace) != 0 && e.Tick < newdur)
                { // Change duration
                    e.Tick = newdur;
                    e.Timer?.Cancel();
                    e.Timer = Arm(map, sd, data, e);
                    return false;
                }
                if ((flag & BsfForceDuplicate) != 0) break; // Allow duplicate
                return false; // No duplicate bonus
            }
        }
        var entry = new BonusScriptEntry
        {
            Script = script,
            Item = new ItemData { Id = 0, AegisName = "", Name = "bonus_script", Script = script },
            Flag = flag,
            Icon = icon,
            Type = type,
            Tick = now + durationMs,
        };
        lock (list) list.Add(entry);
        // pc_bonus_script: the icon and the timer of a new entry
        if (icon != EfstBlank) StatusChange.Icon(map, sd, icon, true, durationMs, 1, 0, 0);
        entry.Timer = Arm(map, sd, data, entry);
        StatusNotify.Recalc(sd, data); // status_calc_pc(sd, SCO_NONE)
        return true;
    }

    private static TimerHandle Arm(MapInstance map, Player sd, GameData data, BonusScriptEntry e) =>
        map.Actor.AddTimer(e.Tick, _ =>
        {
            // pc_bonus_script_timer; the player may have changed maps since: the removal runs on its map
            if (sd.Map is not { } m) return;
            void Expire()
            {
                if (Remove(m, sd, e)) StatusNotify.Recalc(sd, data);
            }
            if (m == map) Expire();
            else m.Actor.Post(Expire);
        });

    private static bool Remove(MapInstance? map, Player sd, BonusScriptEntry e)
    {
        var list = Of(sd);
        lock (list)
            if (!list.Remove(e)) return false;
        e.Timer?.Cancel();
        if (e.Icon != EfstBlank && map is not null) StatusChange.Icon(map, sd, e.Icon, false, 0, 0, 0, 0); // clif_status_load
        return true;
    }

    /// <summary>
    /// pc_bonus_script_clear: flag BSF_PERMANENT removes all, 0 all but the permanent ones, else those with a matching
    /// flag (BSF_REM_BUFF / BSF_REM_DEBUFF by type). Value = entries removed.
    /// </summary>
    public static int Clear(MapInstance? map, Player sd, GameData? data, int flag)
    {
        if (!Lists.TryGetValue(sd, out var list)) return 0;
        lock (list)
            if (list.Count == 0) return 0;
        var count = 0;
        foreach (var e in Entries(sd))
        {
            if (flag == BsfPermanent // Remove all with permanent bonus
                || flag == 0 && (e.Flag & BsfPermanent) == 0 // Remove all WITHOUT permanent bonus
                || (flag & e.Flag) != 0 // Matched flag
                || (flag & BsfRemBuff) != 0 && e.Type == 1 // Remove buff
                || (flag & BsfRemDebuff) != 0 && e.Type == 2) // Remove debuff
                if (Remove(map, sd, e)) count++;
        }
        if (count > 0 && (flag & BsfRemOnLogout) == 0 && data is not null) StatusNotify.Recalc(sd, data); // Don't need to do this if log out
        return count;
    }

    /// <summary>
    /// unit_free: pc_bonus_script_clear(sd, BSF_REM_ALL) once the player is saved and gone. The timers of what is left
    /// (BSF_PERMANENT entries, already saved) are cancelled too: rathena's pc_bonus_script_timer finds no player then
    /// (map_id2sd) and does nothing, here the timer would keep the Player alive until it is due (G6, 2026-12-12).
    /// </summary>
    // Ported from rathena src/map/unit.cpp:4035-4036 (commit 1c33058), GPL-3.0
    public static void Free(Player sd)
    {
        if (!Lists.TryGetValue(sd, out var list)) return;
        Clear(null, sd, null, BsfRemAll);
        lock (list)
        {
            foreach (var e in list) e.Timer?.Cancel();
            list.Clear();
        }
    }

    /// <summary>
    /// The removal flags of a quit (chrif_bsdata_save with quit): BSF_REM_ON_LOGOUT, and by debuff_on_logout
    /// BSF_REM_DEBUFF (&amp;1) / BSF_REM_BUFF (&amp;2).
    /// </summary>
    public static int LogoutFlag(GameData? data)
    {
        var flag = BsfRemOnLogout; // Remove bonus when logout
        var debuffOnLogout = data?.Battle.Get("debuff_on_logout", 0) ?? 0;
        if ((debuffOnLogout & 1) != 0) flag |= BsfRemDebuff; // Remove negative buffs
        if ((debuffOnLogout & 2) != 0) flag |= BsfRemBuff; // Remove positive buffs
        return flag;
    }

    /// <summary>
    /// chrif_bsdata_save: the entries to save with the time they have left (expired ones are not saved), at most
    /// MAX_PC_BONUS_SCRIPT; quit first removes those LogoutFlag matches (no status calculation). Rows loaded but not
    /// started yet are kept.
    /// </summary>
    public static List<BonusScriptRow> Capture(Player p, long now, GameData? data, bool quit)
    {
        if (quit && Entries(p).Count > 0) Clear(null, p, data, LogoutFlag(data));
        var rows = new List<BonusScriptRow>();
        foreach (var e in Entries(p))
        {
            if (rows.Count >= MaxSaved) break;
            if (e.Timer is null || e.Timer.IsCancelled || e.Tick - now < 0) continue;
            rows.Add(new BonusScriptRow(e.Script, e.Tick - now, e.Flag, e.Type, e.Icon));
        }
        if (Pending.TryGetValue(p, out var box))
            lock (box) rows.AddRange(box.Rows.Take(MaxSaved - rows.Count));
        return rows;
    }

    /// <summary>The rows read at login, started by ApplyLoaded once the player is on a map.</summary>
    public static void SetPending(Player p, IEnumerable<BonusScriptRow> rows)
    {
        var box = Pending.GetValue(p, _ => new PendingBox());
        lock (box) box.Rows = rows.Take(MaxSaved).ToList();
    }

    /// <summary>chrif_bsdata_received: adds the loaded rows (empty or timeless ones skipped). Value = entries added.</summary>
    public static int ApplyLoaded(MapInstance map, Player p, GameData data)
    {
        if (!Pending.TryGetValue(p, out var box)) return 0;
        List<BonusScriptRow> rows;
        lock (box)
        {
            rows = box.Rows;
            box.Rows = [];
        }
        var n = 0;
        foreach (var r in rows)
        {
            if (r.Script.Length == 0 || r.Tick == 0) continue;
            if (Add(map, p, data, r.Script, r.Tick, r.Icon, r.Flag, r.Type)) n++;
        }
        return n;
    }

    /// <summary>SCCB_* of status_change_clear_buffs (status.hpp).</summary>
    public const int SccbBuffs = 0x01, SccbDebuffs = 0x02, SccbRefresh = 0x04, SccbLuxanima = 0x10;

    /// <summary>The bonus_script part of status_change_clear_buffs (status.cpp:15366-15374).</summary>
    public static int ClearBuffs(MapInstance? map, Player sd, GameData? data, int sccb)
    {
        var i = 0;
        if ((sccb & SccbBuffs) != 0) i |= BsfRemBuff;
        if ((sccb & SccbDebuffs) != 0) i |= BsfRemDebuff;
        if ((sccb & SccbRefresh) != 0) i |= BsfRemOnRefresh;
        if ((sccb & SccbLuxanima) != 0) i |= BsfRemOnLuxanima;
        return Clear(map, sd, data, i);
    }
}
