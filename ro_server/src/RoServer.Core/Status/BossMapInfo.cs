// SC_BOSSMAPINFO, the Convex Mirror (Convex_Mirror 12214 and 12473: "sc_start SC_BOSSMAPINFO,600000,0"). Ported from rathena
// (commit 1c33058), GPL-3.0:
//   src/map/status.cpp:9580-9581 (status_get_sc_interval: 1000), 11234-11250 (status_change_start: the map's boss or
//     BOSS_INFO_NOT and fail; val1 the boss, val4 the time left), 13263-13286 (the first message: alive with the message or
//     dead), 14384-14406 (status_change_timer: the position every second, the death once, the end when the boss is gone
//     or on another map), 15218-15226 (the interval countdown, in StatusChange),
//   src/map/clif.cpp:17653-17698 (clif_bossmapinfo, ZC_BOSS_INFO 0x0293),
//   src/map/map.cpp:2175-2185 and 2203-2209 (bossid_db holds the monsters of boss_monster lines, md->state.boss from
//     npc.cpp:5227 / mob.cpp:475), 2470-2494 (map_getmob_boss, map_id2boss).
// The client shows the messages itself (msgstringtable 1223-1225) and the mark on its minimap.
// Works the same whether ro_server's own map-wide boss marks (World/MapInstance.BossMarks.cs) are on or off.
using System.Text;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class BossMapInfo
{
    /// <summary>e_bossmap_info (clif.hpp).</summary>
    public const byte NotFound = 0, Alive = 1, AliveWithMessage = 2, Dead = 3;

    /// <summary>
    /// map_getmob_boss (map.cpp:2470-2488): a monster of a boss_monster line whose md->m is this map. md->m stays the map
    /// a dead monster died on, and it respawns there; ro_server keeps the dead ones in the map's LineMobs with SpawnMap.
    /// With more than one such boss the first one in bossid_db's iteration wins: an int DB hashes the id into
    /// HASH_SIZE (283) buckets, walked in order, each bucket's tree in key order (db.cpp:112, 997-1000, 1272-1330), so
    /// the smallest (id % 283, id). Live batch 50 cm (gl_cas01_).
    /// </summary>
    // Ported from rathena src/map/map.cpp:2470-2488 and src/common/db.cpp:112, 997-1000, 1272-1330 (commit 1c33058), GPL-3.0
    public static Mob? FindBoss(MapInstance map)
    {
        Mob? best = null;
        foreach (var u in map.Units)
            if (u is Mob { Spawn.Boss: true } md && !md.LineFreed) Pick(ref best, md);
        foreach (var md in map.LineMobs)
            if (md.Spawn is { Boss: true } && !md.LineFreed && md.Map is null && md.SpawnMap == map) Pick(ref best, md);
        return best;
    }

    private const int HashSize = 256 + 27; // db.cpp:112

    private static void Pick(ref Mob? best, Mob md)
    {
        if (best is null || ((uint)md.Id % HashSize, (uint)md.Id).CompareTo(((uint)best.Id % HashSize, (uint)best.Id)) < 0) best = md;
    }

    /// <summary>map_id2boss (map.cpp:2490-2494) seen from this map: the boss if it is still here, alive or waiting to respawn.</summary>
    private static Mob? Boss(MapInstance map, int id)
    {
        if (id <= 0) return null;
        if (map.Find(id) is Mob { Spawn.Boss: true } alive && !alive.LineFreed) return alive;
        foreach (var md in map.LineMobs)
            if (md.Id == id && md.Spawn is { Boss: true } && !md.LineFreed && md.Map is null && md.SpawnMap == map) return md;
        return null; // freed, or alive on another map (sd->m != boss_md->m): either way the status ends
    }

    /// <summary>status_change_start SC_BOSSMAPINFO (status.cpp:11234-11250).</summary>
    internal static bool Started(MapInstance map, Unit bl, ref int val1, ref int val4, long tick, ref int tickTime)
    {
        if (bl is not Player sd) return false;
        // Search for Boss on this Map
        if (FindBoss(map) is not { } boss)
        {
            Send(sd, null, NotFound, map.Now); // No MVP on this map
            return false;
        }
        val1 = boss.Id;
        tickTime = 1000; // status_get_sc_interval
        val4 = (int)Math.Min(tick - tickTime, int.MaxValue); // Remaining time
        return true;
    }

    /// <summary>The first message after the start (status.cpp:13263-13286).</summary>
    internal static void Announce(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (bl is not Player sd || Boss(map, e.Val1) is not { } boss) return;
        if (boss.Map == map)
        {
            e.Val2 = 0; // Boss is alive
            Send(sd, boss, AliveWithMessage, map.Now);
        }
        else if (boss.SpawnPending)
        {
            e.Val2 = 1; // Boss is dead
            Send(sd, boss, Dead, map.Now);
        }
    }

    /// <summary>status_change_timer SC_BOSSMAPINFO (status.cpp:14384-14406); val4 = 0 makes the countdown end it.</summary>
    internal static void Tick(MapInstance map, Unit bl, StatusChangeEntry e)
    {
        if (bl is not Player sd || e.Val4 < 0) return;
        if (Boss(map, e.Val1) is not { } boss)
        {
            e.Val4 = 0;
            return;
        }
        if (boss.Map == map)
        {
            e.Val2 = 0; // Boss is alive - Update X, Y on minimap
            Send(sd, boss, Alive, map.Now);
        }
        else if (boss.SpawnPending && e.Val2 == 0)
        {
            e.Val2 = 1; // Boss is dead
            Send(sd, boss, Dead, map.Now);
        }
    }

    /// <summary>clif_bossmapinfo (clif.cpp:17653-17698).</summary>
    private static void Send(Player sd, Mob? md, byte flag, long now)
    {
        var p = new ZcBossInfo { Type = flag, Name = [] };
        switch (flag)
        {
            case AliveWithMessage or Alive:
                p.X = (uint)md!.X;
                p.Y = (uint)md.Y;
                break;
            case Dead:
            {
                var seconds = (uint)((md!.SpawnTimer!.Due - now) / 1000 + 60);
                var hours = seconds / (60 * 60);
                seconds -= 60 * 60 * hours;
                p.MinHours = (ushort)hours;
                p.MinMinutes = (ushort)(seconds / 60);
                break;
            }
        }
        if (md is not null)
        {
            var name = Encoding.Latin1.GetBytes(md.Data.JapaneseName); // md->db->jname, safestrncpy into 51 bytes
            p.Name = name.Length > 50 ? name[..50] : name;
        }
        sd.Send(p);
    }
}
