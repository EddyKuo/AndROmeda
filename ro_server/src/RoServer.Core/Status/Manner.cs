// Ported from rathena src/map/status.cpp (SC_NOCHAT: 11138-11147, 13658-13664, 14516-14526), src/map/clif.cpp:3920-3929
// (clif_changemanner) and 10927-10928 (the login's sc_start) (commit 1c33058), GPL-3.0.
// The manner system (live batch 44): a character logging in with a negative manner gets SC_NOCHAT, whose val1 is
// battle_config.manner_system (conf/battle/misc.conf, default 15). Every 60 seconds the manner goes up by one until it
// is back to 0. While the status runs, the MANNER_* bits in val1 block chat (sc.cant.chat, clif.cpp:10558), every
// chat line and command (is_atcommand, atcommand.cpp:11964-11966), skills (status_check_skilluse, status.cpp:2199),
// picking up, dropping and using items (status_calc_state, status.cpp:5747-5813) and chat rooms / buying stores
// (clif.cpp:12375, 14238; buyingstore.cpp:76, 143).
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Status;

public static class Manner
{
    /// <summary>manner_flags (status.hpp:3067-3074).</summary>
    public const int NoChat = 0x01, NoSkill = 0x02, NoCommand = 0x04, NoItem = 0x08, NoRoom = 0x10;

    /// <summary>The MANNER_* bits of a running SC_NOCHAT, 0 without one.</summary>
    public static int Flags(Unit u) => u.Sc.Get(Sc.NoChat)?.Val1 ?? 0;

    /// <summary>True while SC_NOCHAT runs with any of these MANNER_* bits.</summary>
    public static bool Blocks(Unit u, int flags) => (Flags(u) & flags) != 0;

    /// <summary>clif_changemanner (ZC_PAR_CHANGE_USER to the area but the player) and clif_updatestatus(SP_MANNER).</summary>
    public static void Send(MapInstance? map, Player p)
    {
        map?.SendArea(p.X, p.Y, new ZcParChangeUser { Gid = (uint)p.Id, Type = (short)Sp.Manner, Value = unchecked((uint)p.Character.Manner) }, p);
        EnterSequence.Par(p, Sp.Manner, p.Character.Manner);
    }

    /// <summary>clif_parse_LoadEndAck on the first load (clif.cpp:10927-10928): a negative manner starts SC_NOCHAT.</summary>
    public static void OnLogin(MapInstance map, Player p)
    {
        if (p.Character.Manner < 0) StatusChange.ScStart1(map, p, p, Sc.NoChat, 100, 0, 0);
    }

    /// <summary>status_change_start's SC_NOCHAT values (status.cpp:11138-11147): a fixed 60 s step, val1 the mute filters.</summary>
    internal static void Started(MapInstance map, Unit bl, ref int val1, ref long tick, ref int tickTime)
    {
        tick = 60000;
        tickTime = 60000; // status_change_timer runs at the end of each step (below)
        val1 = map.Data?.Battle.Get("manner_system", 15) ?? 15;
        if (bl is Player p) Send(map, p);
    }

    /// <summary>status_change_timer SC_NOCHAT (status.cpp:14516-14526): the manner goes up by one; true while it is still
    /// negative (the next step in 60 s).</summary>
    internal static bool Tick(MapInstance map, Unit bl)
    {
        if (bl is not Player p) return false;
        p.Character.Manner++;
        Send(map, p);
        return p.Character.Manner < 0;
    }

    /// <summary>status_change_end SC_NOCHAT (status.cpp:13658-13664): a timer end puts a negative manner to 0 (no packet),
    /// any other end sends the manner.</summary>
    internal static void Ended(MapInstance map, Unit bl, bool timed)
    {
        if (bl is not Player p) return;
        if (timed)
        {
            if (p.Character.Manner < 0) p.Character.Manner = 0;
        }
        else Send(map, p);
    }
}
