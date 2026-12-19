// Map-wide minimap marks of every MVP and boss (boss55). Not rathena: rathena shows a boss out of sight only to a player
// under the Convex Mirror (SC_BOSSMAPINFO, status.cpp:11234-11250 and 14384-14406; clif_bossmapinfo, clif.cpp:17653-17698),
// and then only the one boss_monster of the map. The user decided on 2026-12-19 that ro_server shows them all, all the
// time (docs/4-status/42-coverage/426-rathena-diff.md §7.2). Written for ro_server.
//
// Which monsters: rathena's e_mob_bosstype MINIBOSS or MVP (mob.cpp:377-395 get_bosstype; Mob.BossType), the same value
// the unit entries send as isBoss. The packet is ro_server's own ZC_ROSERVER_BOSS_MARKS (0x7f00, protocol/packets.yaml,
// docs/2-dev/22-server/226-custom-packets.md); it goes out only while GameData.MinimapBossMarks is on.
//
// When: the whole list to a player whose map load ended (MapInstance.Add of a player, after the area is shown); one
// change to everyone on the map when a boss enters or leaves the map (spawn, death, warp); and every UpdateIntervalMs
// the bosses that moved, in one pass over this map's bosses and one packet, encoded once, for all its players. The
// timer runs only while the map has both players and bosses.
//
// Hidden bosses (2026-12-19, after the npc55 merge): a boss a player could not see in its own area is left out, the same
// test as status_check_visibility for a player (status.cpp:2319-2341: hiding, cloaking, chase walk, camouflage, stealth
// field, SU hide) plus OPTION_INVISIBLE (clif.cpp:4084-4086); Combat.HiddenFromPlayers. Hiding sends boss type 0, showing
// again sends the entry. Statuses starting or ending on a monster check it at once (StatusChange.Start / End call
// BossMarksRefresh); anything else that changes the option (setunitdata UMOB_SCOPTION) is caught by the next update.
// A class change on the map (mob_class_change: NPC_METAMORPHOSIS, NPC_TRANSFORMATION, SA_CLASSCHANGE; Units/MobSkills.cs)
// calls BossMarksRefresh: a monster that becomes a boss is added, one that stops being one is removed, a new class or
// boss type is sent; the update also re-reads the class and boss type of every boss.
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    /// <summary>
    /// How often moved bosses are sent: rathena's own Convex Mirror update interval (status_get_sc_interval
    /// SC_BOSSMAPINFO 1000, status.cpp:9580-9581).
    /// </summary>
    internal const int BossMarkIntervalMs = 1000;

    /// <summary>Entries per packet: 1000 x 35 bytes stays under the 16-bit packet length.</summary>
    private const int BossMarksPerPacket = 1000;

    /// <summary>A boss of this map and what its players were last told (Shown false: nothing, or boss type 0).</summary>
    private sealed class BossMark(Mob mob)
    {
        public Mob Mob { get; } = mob;
        public int X, Y, Class;
        public byte Type;
        public bool Shown;
    }

    /// <summary>The bosses on this map in the order they came (map actor only).</summary>
    private readonly List<BossMark> _bossMarks = [];
    private TimerHandle? _bossMarkTimer;

    /// <summary>Whether the update timer runs (only while the map has players and bosses).</summary>
    public bool BossMarkTimerRunning => _bossMarkTimer is not null;

    private bool BossMarksOn => Data?.MinimapBossMarks == true;

    internal static ZcRoserverBossMarksEntry BossMarkEntry(Mob md, byte type) => new()
    {
        Gid = (uint)md.Id,
        MobClass = (ushort)md.View.Look[RoServer.Core.Data.MobView.LookBase], // the class the unit entries send as job
        BossType = type,
        X = (ushort)md.X,
        Y = (ushort)md.Y,
        Name = System.Text.Encoding.Latin1.GetBytes(md.Name.Length > 23 ? md.Name[..23] : md.Name), // md->name, NAME_LENGTH
    };

    private static int ViewClass(Mob md) => md.View.Look[RoServer.Core.Data.MobView.LookBase];

    /// <summary>MapInstance.Add: a boss entering is told to the map; a player entering gets the whole list.</summary>
    internal void BossMarksAdded(Unit unit)
    {
        if (!BossMarksOn) return;
        if (unit is Mob md && md.BossType != 0)
        {
            if (_bossMarks.Exists(b => b.Mob == md)) return;
            var mark = new BossMark(md);
            _bossMarks.Add(mark);
            if (BossMarkUpdate(mark) is { } entry) SendBossMarks([entry], full: false, to: null);
        }
        else if (unit is Player p)
        {
            // what the others were told, so a move they have not had yet still goes to everyone at the next update
            var all = new List<ZcRoserverBossMarksEntry>(_bossMarks.Count);
            foreach (var b in _bossMarks)
                if (b.Shown)
                    all.Add(new ZcRoserverBossMarksEntry
                    {
                        Gid = (uint)b.Mob.Id, MobClass = (ushort)b.Class, BossType = b.Type, X = (ushort)b.X, Y = (ushort)b.Y,
                        Name = BossMarkEntry(b.Mob, b.Type).Name,
                    });
            SendBossMarks(all, full: true, to: p); // also when empty: the client drops the last map's marks
        }
        StartBossMarkTimer();
    }

    /// <summary>
    /// A monster on this map whose statuses, option or class changed: added when it became a boss, and what changed
    /// (hidden, shown, class, boss type, cell) sent at once.
    /// </summary>
    internal void BossMarksRefresh(Mob md)
    {
        if (!BossMarksOn || md.Map != this) return;
        var i = _bossMarks.FindIndex(b => b.Mob == md);
        if (i < 0)
        {
            if (md.BossType == 0) return;
            _bossMarks.Add(new BossMark(md));
            i = _bossMarks.Count - 1;
        }
        var mark = _bossMarks[i];
        var entry = BossMarkUpdate(mark);
        if (md.BossType == 0) _bossMarks.RemoveAt(i);
        if (entry is not null) SendBossMarks([entry], full: false, to: null);
        StartBossMarkTimer();
    }

    /// <summary>
    /// Compares a boss with what its players were told and returns the entry to send, if any: boss type 0 when it is
    /// hidden or not a boss any more (only when it was shown), else the entry when it is new, moved, or changed class or
    /// boss type.
    /// </summary>
    private static ZcRoserverBossMarksEntry? BossMarkUpdate(BossMark b)
    {
        var md = b.Mob;
        var type = md.BossType;
        if (type == 0 || Battle.Combat.HiddenFromPlayers(md))
        {
            if (!b.Shown) return null;
            b.Shown = false;
            return BossMarkEntry(md, 0);
        }
        var cls = ViewClass(md);
        if (b.Shown && b.X == md.X && b.Y == md.Y && b.Class == cls && b.Type == type) return null;
        (b.Shown, b.X, b.Y, b.Class, b.Type) = (true, md.X, md.Y, cls, type);
        return BossMarkEntry(md, type);
    }

    /// <summary>MapInstance.Remove: a boss leaving (dead, removed, warped away) is told to the map as boss type 0.</summary>
    internal void BossMarksRemoved(Unit unit)
    {
        if (unit is not Mob md) return;
        var i = _bossMarks.FindIndex(b => b.Mob == md);
        if (i < 0) return;
        var shown = _bossMarks[i].Shown;
        _bossMarks.RemoveAt(i);
        if (BossMarksOn && shown) SendBossMarks([BossMarkEntry(md, 0)], full: false, to: null);
    }

    private void StartBossMarkTimer()
    {
        if (_bossMarkTimer is not null || _bossMarks.Count == 0 || Users == 0) return;
        _bossMarkTimer = Actor.AddTimer(Now + BossMarkIntervalMs, BossMarkTick, BossMarkIntervalMs);
    }

    /// <summary>
    /// One pass over this map's bosses: the ones that moved, were hidden or shown, or changed class or boss type since the
    /// last packet, to every player of the map. A monster that is not a boss any more leaves the list.
    /// </summary>
    private void BossMarkTick(long now)
    {
        if (!BossMarksOn || _bossMarks.Count == 0 || Users == 0)
        {
            _bossMarkTimer?.Cancel();
            _bossMarkTimer = null;
            return;
        }
        List<ZcRoserverBossMarksEntry>? changed = null;
        var dropped = false;
        foreach (var b in _bossMarks)
        {
            if (BossMarkUpdate(b) is { } entry) (changed ??= []).Add(entry);
            dropped |= b.Mob.BossType == 0;
        }
        if (dropped) _bossMarks.RemoveAll(b => b.Mob.BossType == 0);
        if (changed is not null) SendBossMarks(changed, full: false, to: null);
    }

    /// <summary>To one player, or to every player on the map (each packet encoded once for all of them).</summary>
    private void SendBossMarks(List<ZcRoserverBossMarksEntry> marks, bool full, Player? to)
    {
        var at = 0;
        do
        {
            var count = Math.Min(BossMarksPerPacket, marks.Count - at);
            var packet = new ZcRoserverBossMarks { Full = (byte)(full && at == 0 ? 1 : 0), Marks = marks.GetRange(at, count) };
            at += count;
            if (to is not null)
            {
                to.Send(packet);
                continue;
            }
            if (Users == 0) return;
            byte[]? encoded = null;
            foreach (var head in _block)
                for (var u = head; u is not null; u = u.BlockNext)
                    if (u is Player p && u.Listed && p.OnMap) p.Send(packet, ref encoded);
        } while (at < marks.Count);
    }
}
