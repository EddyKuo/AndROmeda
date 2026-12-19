// Getting next to an NPC for the dialog crawler (Crawl.cs) and the walkthroughs (Walk.cs): @warp to the free cells
// around it (MapCells), from outside its OnTouch area, @npcmove for one out of reach, and finding its unit in view.
using System.Text;
using RoServer.Protocol;

namespace RoServer.Diff;

public static partial class Crawl
{
    /// <summary>The NPC unit within range cells of the target's cell (an NPC sprite or a monster-look NPC), the nearest.</summary>
    internal static Unit? NpcAt(Player me, Target t, int range = 1) =>
        me.Units.Values.Where(Player.IsNpc)
            .OrderBy(u => Math.Max(Math.Abs(u.X - t.X), Math.Abs(u.Y - t.Y)))
            // two NPCs on one cell (Knight Windsor and the hidden Windsor Benedict, job_knt 89,106): the one asked for
            .ThenBy(u => me.UnitNames.TryGetValue(u.Id, out var n) && n.Split('#')[0] == t.Name.Split('#')[0] ? 0 : 1)
            .FirstOrDefault(u => Math.Max(Math.Abs(u.X - t.X), Math.Abs(u.Y - t.Y)) <= range);

    /// <summary>
    /// The NPC whose OnTouch dialog the arrival opened, for an NPC the client is not shown (class -1 or HIDDEN_WARP_NPC:
    /// clif_spawn sends no unit, npc_touch_area_allnpc still runs the script): its dialog packets name it.
    /// </summary>
    internal static Unit? TouchedNpc(List<byte[]> arrived, Target t) =>
        arrived.LastOrDefault(Step) is { } d && NpcOf(d) is { } id ? new Unit(id, Player.TypeNpc, 0, t.X, t.Y) : null;

    /// <summary>
    /// Brings an NPC placed out of reach (Target.Move) to a free cell near the middle of its map with @npcmove; the
    /// server keeps it there for the rest of the run (db_restore does not move NPCs back).
    /// </summary>
    internal static async Task<Target> MoveNpcAsync(Player me, Target t, List<string> errors, CancellationToken ct)
    {
        if (MapCells.Size(t.Map) is not { } size) { errors.Add($"@npcmove: no map cache for {t.Map}"); return t; }
        var (x, y) = MapCells.FreeAround(t.Map, size.W / 2, size.H / 2, Math.Max(size.W, size.H) / 2).FirstOrDefault();
        if (x == 0) { errors.Add($"@npcmove: no free cell on {t.Map}"); return t; }
        var before = errors.Count;
        await SeedAsync(me, new Variant("move", [$"@npcmove {x} {y} {t.Move}"]), errors, ct);
        return errors.Count == before ? t with { X = x, Y = y } : t;
    }

    /// <summary>
    /// Warps to a free cell outside the NPC's OnTouch area (more than xs or ys cells away) but within the reach of a
    /// click (npc_checknear: AREA_SIZE + 1 = 15 cells), nearest first.
    /// </summary>
    internal static async Task<(bool Ok, List<byte[]> Arrived)> WarpOutsideAsync(Player me, Target t, (int Xs, int Ys) area, CancellationToken ct)
    {
        var cells = MapCells.FreeAround(t.Map, t.X, t.Y, 12)
            .Where(c => Math.Abs(c.X - t.X) > area.Xs || Math.Abs(c.Y - t.Y) > area.Ys).Take(4).ToList();
        foreach (var (x, y) in cells)
        {
            var got = await me.SayAsync("warp", $"@warp {t.Map} {x} {y}", p => Player.IdOf(p) == ZcNpcackMapmove.PacketId
                || (Player.IdOf(p) == ZcNotifyPlayerchat.PacketId && !Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).StartsWith("Invalid coordinates", StringComparison.Ordinal)), ct, quietMs: TalkQuietMs);
            var arrived = got;
            if (got.Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId))
                arrived = await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 200, ct: ct);
            if (arrived.Any(Step)) { await CloseAsync(me, arrived, ct); continue; } // walked into some other NPC's area
            if (me.MapName == t.Map && me.X == x && me.Y == y) return (true, arrived);
        }
        return (false, []);
    }

    /// <summary>Runs a dialog that opened by itself (another NPC's OnTouch) to its end, every menu cancelled.</summary>
    private static async Task CloseAsync(Player me, List<byte[]> arrived, CancellationToken ct)
    {
        if (arrived.LastOrDefault(Step) is { } d && NpcOf(d) is { } id)
            await TalkAsync(me, new Unit(id, Player.TypeNpc, 0, 0, 0), [], arrived, ct);
    }

    /// <summary>
    /// Warps next to the NPC: to the free cells nearest to it (MapCells, from the map cache; an NPC behind a counter can
    /// be 3 or more cells from the nearest one), or, without the map cache, to the cells around it in turn. A touch
    /// target is tried on its own cell first. A blocked cell makes @warp pick a random one ("Invalid coordinates").
    /// </summary>
    /// <returns>Whether the character is near the NPC, and the packets of the last arrival (an OnTouch dialog starts there).</returns>
    internal static async Task<(bool Ok, List<byte[]> Arrived)> WarpAsync(Player me, Target t, bool force, CancellationToken ct) =>
        await WarpAsync(me, t, force, null, ct);

    /// <param name="replies">Gets the chat lines @warp answered with (why a warp did not happen).</param>
    internal static async Task<(bool Ok, List<byte[]> Arrived)> WarpAsync(Player me, Target t, bool force, List<string>? replies, CancellationToken ct)
    {
        static int Dist(Player me, Target t) => Math.Max(Math.Abs(me.X - t.X), Math.Abs(me.Y - t.Y));
        if (!force && me.MapName == t.Map && Dist(me, t) <= 2) return (true, []);
        var cells = MapCells.FreeAround(t.Map, t.X, t.Y, 8).Take(6).ToList();
        if (cells.Count == 0)
            cells = [.. new (int dx, int dy)[] { (0, -1), (0, 1), (-1, 0), (1, 0), (-1, -1), (1, -1), (-1, 1), (1, 1), (0, -2), (0, 2), (-2, 0), (2, 0) }
                .Select(d => (t.X + d.dx, t.Y + d.dy)).Where(c => c.Item1 >= 1 && c.Item2 >= 1)];
        if (force) cells.Insert(0, (t.X, t.Y));
        var arrived = new List<byte[]>();
        foreach (var (x, y) in cells)
        {
            var got = await me.SayAsync("warp", $"@warp {t.Map} {x} {y}", p => Player.IdOf(p) == ZcNpcackMapmove.PacketId
                || (Player.IdOf(p) == ZcNotifyPlayerchat.PacketId && !Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).StartsWith("Invalid coordinates", StringComparison.Ordinal)), ct, quietMs: TalkQuietMs);
            replies?.AddRange(got.Where(p => Player.IdOf(p) == ZcNotifyPlayerchat.PacketId)
                .Select(p => Encoding.Latin1.GetString(ZcNotifyPlayerchat.Decode(p).Message).TrimEnd('\0')));
            // a cell on a portal (or an OnTouch warp) moves the character on as soon as the map is loaded: load that map
            // too, or the server drops every packet after it (clif.cpp:25791-25792) and the next @warp gets no answer
            for (var hop = 0; hop < 4 && (hop == 0 ? got : arrived).Any(p => Player.IdOf(p) == ZcNpcackMapmove.PacketId); hop++)
                arrived = await me.SendAsync("actorinit", new CzNotifyActorinit(), p => Player.IdOf(p) == ZcMappropertyR2.PacketId, timeoutMs: 15000, quietMs: 200, ct: ct);
            if (me.MapName == t.Map && (Dist(me, t) <= 4 || (me.X == x && me.Y == y))) return (true, arrived);
        }
        return (me.MapName == t.Map && Dist(me, t) <= 14, arrived);
    }
}
