// The short invincibility after a player appears on a map (sd->invincible_timer). Ported from rathena (commit 1c33058),
// GPL-3.0:
//   src/map/pc.cpp:818-861 pc_invincible_timer / pc_setinvincibletimer (MF_INVINCIBLE_TIME, else player_invincible_time,
//   conf/battle/player.conf:54, default 3000) / pc_delinvincibletimer;
//   set by clif_parse_LoadEndAck (clif.cpp:10802), pc_revive (pc.cpp:10155) and the Super Novice's death save
//   (pc.cpp:9787); ended by walking (clif.cpp:11414), attacking (11730), using a skill (12964, 12981, 13076), choosing a
//   Warp Portal destination (13173) and unit_free (unit.cpp:3934).
//   While it runs: battle_check_target returns -1 "Cannot be targeted yet." (battle.cpp:7916), a monster drops the player
//   as its target (mob.cpp:1911-1912) and delayed damage is not dealt (battle.cpp:393).
// Differences: the end is a tick instead of a timer, so pc_invincible_timer's and pc_delinvincibletimer's
// skill_unit_move(sd, tick, 1) are not run (ro_server's skill units have no skill_unit_move, Skills/SkillUnits.cs).
using RoServer.Core.Units;
using RoServer.Core.World;

namespace RoServer.Core.Battle;

public static class WarpInvincibility
{
    /// <summary>MF_INVINCIBLE_TIME (map.hpp e_mapflag).</summary>
    public const int MapFlagInvincibleTime = 80;

    /// <summary>pc_setinvincibletimer.</summary>
    public static void Set(MapInstance map, Player sd)
    {
        var flag = map.World?.MapFlags.Get(map.Name, MapFlagInvincibleTime) ?? 0;
        long val = flag > 0 ? flag : map.Data?.Battle.Get("player_invincible_time", 3000) ?? 3000;
        if (val <= 0) return;
        sd.InvincibleUntil = map.Now + val;
    }

    /// <summary>pc_delinvincibletimer.</summary>
    public static void Del(Player sd) => sd.InvincibleUntil = 0;

    /// <summary>sd->invincible_timer != INVALID_TIMER.</summary>
    public static bool Active(Player sd)
    {
        if (sd.InvincibleUntil == 0) return false;
        if (sd.Map is { } m && m.Now >= sd.InvincibleUntil) { sd.InvincibleUntil = 0; return false; } // pc_invincible_timer
        return true;
    }

    /// <summary>The same as a target: true for a player whose invincibility runs.</summary>
    public static bool Active(Unit target) => target is Player sd && Active(sd);
}
