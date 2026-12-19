// What moves a homunculus or mercenary on the server.
//
// In rathena (commit 1c33058) the AI of homunculi and mercenaries runs in the client (AI/USER_AI .lua
// scripts): the server only carries out the client's CZ_REQUEST_MOVENPC / CZ_REQUEST_ACTNPC /
// CZ_REQUEST_MOVETOOWNER orders (clif.cpp:15698-15762). Two things here are rathena's:
//  - unit_check_start_teleport_timer / unit_teleport_timer (unit.cpp:365-421): a unit farther than
//    AREA_SIZE (homunculus) or MAX_MER_DISTANCE 15 (mercenary) from its master is warped back after 3 s.
//    rathena checks on every step of the master; here it is checked on the 500 ms tick below.
//  - The orders themselves (MoveTo, MoveToOwner, Attack).
// Not in rathena: a fallback AI for clients without AI scripts (tests, bots): follow the master and attack
// what the master attacks; a mercenary also uses its attack skills on that target (Skills/MercenarySkills.ServerAi). It stops for good once the client sends any order for the unit (ClientControlled).
// Configuration: ServerConfig.CompanionServerAi (JSON key "CompanionServerAi", copied to GameData.CompanionServerAi),
// default false, so by default the server only carries out the client's orders, as rathena does. The master
// teleport check runs either way.
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public static class CompanionAi
{
    public const int TickMs = 500;
    private const int MaxMerDistance = 15; // mercenary.hpp MAX_MER_DISTANCE
    private const int FollowDistance = 2;  // unit_calc_pos puts the unit 2 cells behind the master

    internal static void Start(MapInstance map, Companion c, GameData? data)
    {
        Stop(c);
        c.AiTimer = map.Actor.AddTimer(map.Now + TickMs, _ => Tick(map, c), TickMs);
    }

    internal static void Stop(Companion c)
    {
        c.AiTimer?.Cancel();
        c.AiTimer = null;
    }

    private static void Tick(MapInstance map, Companion c)
    {
        if (c.Map != map)
        {
            Stop(c);
            return;
        }
        if (c.IsDead) return;
        var sd = c.Owner;
        CheckTeleportTimer(map, c);
        if (map.Data?.CompanionServerAi != true || c.ClientControlled || sd.Map != map || sd.IsDead) return;
        // Attack what the master attacks
        if (sd.Target != 0 && map.Find(sd.Target) is Mob { IsDead: false } target && Combat.IsEnemy(c, target)
            && Combat.CheckDistance(c, target, MapInstance.AreaSize))
        {
            if (c is Mercenary mer && Skills.MercenarySkills.ServerAi(map, mer, target)) return;
            if (c.Target != target.Id || (!c.IsAttacking && !c.IsWalking))
                Combat.UnitAttack(map, c, target.Id, 1);
            return;
        }
        if (c.Target != 0 && map.Find(c.Target) is not { IsDead: false }) Combat.StopAttack(map, c);
        if (c.IsAttacking || c.Target != 0) return;
        // Follow the master
        if (!Combat.CheckDistance(c, sd, FollowDistance) && !(c.IsWalking && c.TargetTo == sd.Id))
            map.WalkToBl(c, sd, FollowDistance, 1);
    }

    // Ported from rathena src/map/unit.cpp:365-421 (commit 1c33058), GPL-3.0
    /// <summary>unit_check_start_teleport_timer: start (or cancel) the 3 s warp back to the master.</summary>
    public static void CheckTeleportTimer(MapInstance map, Companion c)
    {
        var sd = c.Owner;
        var maxDist = c is Mercenary ? MaxMerDistance : MapInstance.AreaSize;
        if (sd.Map != map || !Combat.CheckDistance(sd, c, maxDist))
        {
            if (c.MasterTeleportTimer is null && sd.Map == map)
                c.MasterTeleportTimer = map.Actor.AddTimer(map.Now + 3000, _ =>
                {
                    c.MasterTeleportTimer = null;
                    if (c.Map == map && sd.Map == map && !Combat.CheckDistance(sd, c, maxDist)) HomunculusPort.WarpToMaster(map, c);
                });
        }
        else
        {
            c.MasterTeleportTimer?.Cancel();
            c.MasterTeleportTimer = null;
        }
    }

    // ---- the client's orders (clif.cpp:15698-15762) ----

    /// <summary>The unit of this player with this id: the mercenary, or an active homunculus.</summary>
    public static Companion? Owned(Player sd, int id)
    {
        if (sd.Merc is { } md && md.Id == id) return md;
        if (sd.Homun is { IsActive: true } hd && hd.Id == id) return hd;
        return null;
    }

    /// <summary>clif_parse_HomMoveToMaster: walk next to the master (unit_calc_pos).</summary>
    public static void MoveToOwner(MapInstance map, Player sd, int id)
    {
        if (Owned(sd, id) is not { } c || c.Map != map) return;
        c.ClientControlled = true;
        var (x, y) = HomunculusPort.CalcPos(map, sd.X, sd.Y, (int)sd.Dir);
        map.WalkTo(c, x, y);
    }

    /// <summary>clif_parse_HomMoveTo: walk to (x, y).</summary>
    public static void MoveTo(MapInstance map, Player sd, int id, int x, int y)
    {
        if (Owned(sd, id) is not { } c || c.Map != map) return;
        c.ClientControlled = true;
        if (x < 0 || y < 0 || (x == c.X && y == c.Y)) return;
        map.WalkTo(c, x, y);
    }

    /// <summary>clif_parse_HomAttack: unit_attack(bl, target, action != 0). The homunculus is checked first here.</summary>
    public static void Attack(MapInstance map, Player sd, int id, int targetId, int action)
    {
        Companion? c = sd.Homun is { IsActive: true } hd && hd.Id == id ? hd : sd.Merc is { } md && md.Id == id ? md : null;
        if (c is null || c.Map != map) return;
        c.ClientControlled = true;
        Combat.UnitAttack(map, c, targetId, action != 0 ? 1 : 0);
    }
}
