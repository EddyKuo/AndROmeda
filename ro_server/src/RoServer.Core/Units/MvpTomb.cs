// MvP tombs: the tomb (class 565, NPCTYPE_TOMB) a monster of a boss_monster spawn line leaves where it died.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/mob.cpp:147-176 mvptomb_setdelayspawn / mvptomb_delayspawn (clif_spawn after battle_config.mvp_tomb_delay)
//  - src/map/mob.cpp:178-230 mvptomb_create (msg_txt 656 as the name, the monster's cell and direction, kill time, killer)
//  - src/map/mob.cpp:232-257 mvptomb_destroy (clif_clearunit_area CLR_OUTSIGHT, map_delblock, out of map_data.npc[])
//  - src/map/mob.cpp:3647-3649 mob_dead (mvp_tomb_enabled, md->spawn->state.boss, MF_NOTOMB; mvp_sd, else first_sd)
//  - src/map/mob.cpp:1213-1215 mob_spawn and src/map/unit.cpp:4130-4131 unit_free: the old tomb goes
//  - src/map/npc.cpp:2182-2210 run_tomb (msg_txt 657-661, strftime "%H:%M" of localtime), 2272-2273 npc_click
//  - src/map/battle.cpp:8672-8673 mvp_tomb_enabled 1, mvp_tomb_delay 9000 (conf/battle/monster.conf:274-280)
//
// 刻意不同 (docs/2-dev/22-server/227-csharp-server-prd.md): rathena never calls map_addiddb for the tomb, so map_id2bl
// cannot find it. There mvptomb_delayspawn never sends clif_spawn (only players who come into sight later see it),
// clif_parse_NpcClicked ignores a click on it, and mvptomb_destroy leaves it on the map at the respawn (md->tomb_nid
// is cleared, so each death adds another). Here the tomb is on the map's unit list like any NPC: it shows after the
// delay, answers clicks and goes when the monster respawns, as the code above means it to.
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Units;

public static class MvpTomb
{
    /// <summary>The tomb sprite (mob.cpp:205).</summary>
    public const int TombClass = 565;

    /// <summary>nd-&gt;u.tomb (npc.hpp:208-213).</summary>
    public sealed class TombData(Mob md, DateTime killTime, string? killerName)
    {
        /// <summary>u.tomb.md: the monster; its database name is read at each click (run_tomb).</summary>
        public Mob Mob { get; } = md;
        /// <summary>u.tomb.kill_time as localtime of the world's wall clock.</summary>
        public DateTime KillTime { get; } = killTime;
        /// <summary>u.tomb.killer_name; null when no player killed it ("Unknown").</summary>
        public string? KillerName { get; } = killerName;
        /// <summary>u.tomb.spawn_timer.</summary>
        internal TimerHandle? SpawnTimer { get; set; }
    }

    // Ported from rathena src/map/mob.cpp:3647-3649 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mob_dead's tomb for a monster of a permanent spawn line (the caller checked md-&gt;spawn): a boss_monster line,
    /// mvp_tomb_enabled and no MF_NOTOMB. killer is mvp_sd, else first_sd.
    /// </summary>
    public static void OnDead(MapInstance map, Mob md, Player? mvp, Player? first)
    {
        if (md.Spawn is not { Boss: true }) return;
        if (Battle.Combat.Conf(map).Get("mvp_tomb_enabled", 1) == 0) return;
        if (map.World?.MapFlags.Get(map.Name, MapFlags.NoTomb) == 1) return; // map_getmapflag(md->m, MF_NOTOMB) != 1
        Create(map, md, (mvp ?? first)?.Character.Name, WallClock.Of(map).LocalNow());
    }

    // Ported from rathena src/map/mob.cpp:186-230 (commit 1c33058), GPL-3.0
    /// <summary>mvptomb_create: a new tomb where the monster stands, shown after mvp_tomb_delay.</summary>
    public static Npc Create(MapInstance map, Mob md, string? killer, DateTime time)
    {
        map.Actor.CheckAccess();
        if (md.TombNpc is not null) Destroy(md);
        var name = Encoding.Latin1.GetBytes(Messages(map).Msg(656)); // msg_txt 656: Tomb
        var spawn = new NpcSpawn
        {
            Subtype = NpcSubtype.Tomb, Map = map.Name, X = md.X, Y = md.Y, Dir = (int)md.Dir, Name = name, ExName = "",
            Class = TombClass, Source = "MVPTOMB",
        };
        var nd = new Npc(spawn, map.World?.NewUnitId() ?? NextLocalId()) // npc_get_new_npc_id; speed DEFAULT_NPC_WALK_SPEED
        {
            Tomb = new TombData(md, time, string.IsNullOrEmpty(killer) ? null : killer),
        };
        md.TombNpc = nd;
        map.PlaceTomb(nd); // map_addnpc + map_addblock
        SetDelaySpawn(map, nd);
        return nd;
    }

    private static int _localId = 120_000_000;
    private static int NextLocalId() => Interlocked.Increment(ref _localId); // a map outside a world (tests)

    // Ported from rathena src/map/mob.cpp:151-176 (commit 1c33058), GPL-3.0
    /// <summary>mvptomb_setdelayspawn + mvptomb_delayspawn: clif_spawn after mvp_tomb_delay.</summary>
    private static void SetDelaySpawn(MapInstance map, Npc nd)
    {
        var tomb = nd.Tomb!;
        tomb.SpawnTimer?.Cancel();
        tomb.SpawnTimer = map.Actor.AddTimer(map.Now + Battle.Combat.Conf(map).Get("mvp_tomb_delay", 9000), _ =>
        {
            tomb.SpawnTimer = null;
            if (nd.Map == map) map.ShowSpawned(nd); // clif_spawn(nd)
        });
    }

    // Ported from rathena src/map/mob.cpp:236-257 (commit 1c33058), GPL-3.0
    /// <summary>
    /// mvptomb_destroy: the monster's tomb leaves its map (clif_clearunit_area CLR_OUTSIGHT) and md-&gt;tomb_nid is cleared.
    /// Runs on the tomb's map actor; a tomb on another map (the monster warped away and died there) is posted to it.
    /// </summary>
    public static void Destroy(Mob md)
    {
        if (md.TombNpc is not { } nd) return;
        md.TombNpc = null;
        nd.Tomb?.SpawnTimer?.Cancel(); // the timer finds no NPC in rathena (map_deliddb)
        if (nd.Tomb is not null) nd.Tomb.SpawnTimer = null;
        if (nd.Map is not { } map) return;
        if (map.Actor.IsCurrent) map.RemoveTomb(nd);
        else map.Actor.Post(() => { if (nd.Map == map) map.RemoveTomb(nd); });
    }

    // Ported from rathena src/map/npc.cpp:2182-2210 (commit 1c33058), GPL-3.0
    /// <summary>run_tomb: the monster, the time of death and its killer in a dialog that closes (no script runs).</summary>
    public static void Run(MapInstance map, Player sd, Npc nd)
    {
        if (nd.Tomb is not { } tomb) return;
        var time = tomb.KillTime.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture); // strftime "%H:%M"
        var msg = Messages(map);
        // TODO: Find exact color?
        Say(sd, nd, msg.Format(657, tomb.Mob.Data.Name)); // [ ^EE0000%s^000000 ]
        Say(sd, nd, msg.Msg(658)); // Has met its demise
        Say(sd, nd, msg.Format(659, time)); // Time of death : ^EE0000%s^000000
        Say(sd, nd, msg.Msg(660)); // Defeated by
        Say(sd, nd, msg.Format(661, tomb.KillerName ?? "Unknown")); // [^EE0000%s^000000]
        sd.Send(new ZcCloseDialog { NpcId = (uint)nd.Id }); // clif_scriptclose
    }

    private static MsgTable Messages(MapInstance map) => map.Data?.Messages ?? MsgTable.Empty;

    /// <summary>clif_scriptmes into char buffer[200] (snprintf keeps 199 bytes).</summary>
    private static void Say(Player sd, Npc nd, string text)
    {
        var bytes = Encoding.Latin1.GetBytes(text);
        if (bytes.Length > 199) bytes = bytes[..199];
        sd.Send(new ZcSayDialog { NpcId = (uint)nd.Id, Message = bytes });
    }
}
