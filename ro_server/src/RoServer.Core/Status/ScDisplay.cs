// The statuses a player or NPC shows to whoever comes to see it (sc_display). Ported from rathena (commit 1c33058), GPL-3.0:
//   src/map/status.cpp:9981-10042 status_display_add (an entry per status, in start order; a status started again keeps
//     its place and takes the new values), 10044-10090 status_display_remove, 13090-13107 (the statuses with DisplayPc or
//     DisplayNpc in status.yml; SC_ALL_RIDING shows 1, SC_CLAN_INFO val1..3, the others val1), 13511-13512 (the end);
//   src/map/clif.cpp:6597-6658 clif_efst_status_change_sub (ZC_EFST_SET_ENTER per entry with the time left to the status
//     timer; Warlock spheres go AREA_WOS once the owner has loaded a map, and so does every entry after them; Hell's Plant
//     sends val4), 6565-6588 clif_efst_status_change (9999 when no time is left), called from clif_spawn 1725 / 1747
//     (AREA from the unit) and clif_getareachar_unit 5082 / 5105 (SELF to the player who now sees it).
// Only players and NPCs keep the list (status_display_add returns for other types), so a monster's statuses are not
// shown to late viewers, as with rathena. clif_refresh sends the player its own list (clif.cpp:9897, Units/Refresh.cs).
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

/// <summary>struct sc_display_entry: the status and the values shown with it.</summary>
public sealed class ScDisplayEntry
{
    public int Type { get; init; }
    public int Val1, Val2, Val3;
}

public static class ScDisplay
{
    /// <summary>The sc_display list of a player or NPC, in the order the statuses started (empty for other units).</summary>
    public static IReadOnlyList<ScDisplayEntry> Of(Unit bl) => bl.Sc.Display;

    /// <summary>status.cpp:13090: statuses flagged DisplayPc or DisplayNpc go into the list, whatever the unit type.</summary>
    public static bool Shown(StatusChangeData scdb) => scdb.Flags.Contains("DisplayPc") || scdb.Flags.Contains("DisplayNpc");

    /// <summary>status.cpp:13090-13107: the values status_change_start puts in the list.</summary>
    internal static void Started(GameData data, Unit bl, StatusChangeData scdb, int val1, int val2, int val3)
    {
        if (!Shown(scdb)) return;
        var type = scdb.Type;
        if (type == data.StatusChanges.IdOf("ALL_RIDING")) Add(bl, type, 1, 0, 0);
        else if (type == data.StatusChanges.IdOf("CLAN_INFO")) Add(bl, type, val1, val2, val3);
        else Add(bl, type, val1, 0, 0); // All others: just copy val1
    }

    /// <summary>status_display_add (status.cpp:9981-10042).</summary>
    public static void Add(Unit bl, int type, int val1, int val2, int val3)
    {
        if (bl is not (Player or Npc)) return;
        var list = bl.Sc.Display;
        foreach (var e in list)
        {
            if (e.Type != type) continue;
            e.Val1 = val1;
            e.Val2 = val2;
            e.Val3 = val3;
            return;
        }
        list.Add(new ScDisplayEntry { Type = type, Val1 = val1, Val2 = val2, Val3 = val3 });
    }

    /// <summary>status_display_remove (status.cpp:10044-10090): the others keep their order.</summary>
    public static void Remove(Unit bl, int type)
    {
        if (bl is not (Player or Npc)) return;
        var list = bl.Sc.Display;
        var i = list.FindIndex(e => e.Type == type);
        if (i >= 0) list.RemoveAt(i);
    }

    /// <summary>clif_spawn (clif.cpp:1725, 1747): clif_efst_status_change_sub(bl, bl, AREA).</summary>
    public static void Spawned(MapInstance map, Unit bl) => Send(map, bl, bl, toArea: true);

    /// <summary>clif_getareachar_unit (clif.cpp:5082, 5105): clif_efst_status_change_sub(viewer, bl, SELF).</summary>
    public static void Seen(MapInstance map, Player viewer, Unit bl) => Send(map, viewer, bl, toArea: false);

    /// <summary>
    /// The statuses ScData.ApplyLoaded started after clif_spawn: the entries of those types, as clif_spawn would have sent
    /// them (AREA from the player, connect_new still on).
    /// </summary>
    internal static void ShowLoaded(MapInstance map, Player p, IReadOnlySet<int> types)
    {
        if (types.Count == 0 || !p.OnMap || MapInstance.GmHidden(p)) return;
        var now = map.Now;
        foreach (var d in p.Sc.Display.ToList())
            if (types.Contains(d.Type) && Packet(map.Data, p, d, now) is { } packet) map.SendArea(p.X, p.Y, packet);
    }

    /// <summary>The ZC_EFST_SET_ENTER of one entry (clif_efst_status_change, clif.cpp:6565-6588); null for EFST_BLANK.</summary>
    internal static ZcEfstSetEnter? Packet(GameData? data, Unit bl, ScDisplayEntry d, long now)
    {
        if (data?.StatusChanges.Get(d.Type) is not { } scdb || scdb.Icon < 0) return null; // EFST_BLANK
        long tick = 0;
        var sce = bl.Sc.Get(d.Type);
        if (sce?.Timer is { IsCancelled: false } timer) tick = timer.Due - now; // DIFF_TICK(td->tick, gettick())
        if (d.Type == Skills.GeneticSc.HellsPlant && sce is not null) tick = sce.Val4;
        if (tick <= 0) tick = 9999;
        var duration = (uint)Math.Min(tick, uint.MaxValue);
        return new ZcEfstSetEnter
        {
            TargetId = (uint)bl.Id, Type = (ushort)scdb.Icon, Duration = duration, Duration2 = duration,
            Val1 = d.Val1, Val2 = d.Val2, Val3 = d.Val3,
        };
    }

    // Ported from rathena src/map/clif.cpp:6597-6658 (commit 1c33058), GPL-3.0
    /// <summary>
    /// clif_efst_status_change_sub(tbl, bl, AREA or SELF). A sphere of a player that has loaded a map (connect_new off)
    /// turns the target into AREA_WOS around tbl, which stays for the entries after it (the target is the function's
    /// parameter); an NPC's spheres always do.
    /// </summary>
    private static void Send(MapInstance map, Unit tbl, Unit bl, bool toArea)
    {
        if (bl is not (Player or Npc)) return;
        var list = bl.Sc.Display;
        if (list.Count == 0) return;
        var spheresSent = bl is not Player sd || !sd.ConnectNew;
        var wos = false;
        var now = map.Now;
        foreach (var d in list.ToList())
        {
            if (d.Type is >= Skills.WarlockSc.Sphere1 and <= Skills.WarlockSc.Sphere5 && spheresSent) wos = true;
            if (Packet(map.Data, bl, d, now) is not { } packet) continue;
            if (wos) map.SendArea(tbl.X, tbl.Y, packet, except: tbl);
            else if (toArea) map.SendArea(tbl.X, tbl.Y, packet);
            else if (tbl is Player tp) tp.Send(packet);
        }
    }
}
