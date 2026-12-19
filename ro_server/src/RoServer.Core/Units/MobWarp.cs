// Monster warps between maps, and the warp chase. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/unit.cpp:1427-1520 unit_warp for BL_MOB (the checks are ScriptUnits.PlanWarp; the same map is
//    MobSkills.UnitWarp)
//  - src/map/npc.cpp:1996-2058 npc_touch_areanpc2 (mob_warp&1: a monster that walks onto an NPC warp)
//  - src/map/skill.cpp:6500-6504 (mob_warp&2: a monster on a Warp Portal; Skills/SkillUnits.cs calls Warp)
//  - src/map/mob.cpp:1435-1527 mob_warpchase_sub, 1776-1812 mob_warpchase (monster_ai&0x40), called from
//    mob_ai_sub_hard (2077-2079), mob_ai_sub_hard_attacktimer (2236, MobAi.AttackTimer), mob_ai_sub_lazy (2410-2411)
//    and unit_walktobl's chase update (unit.cpp:146, Battle/Combat.cs UpdateChase)
//  - src/map/npc.cpp:2005-2014 OnTouchNPC of NPCTYPE_SCRIPT areas for monsters (md->areanpc_id; the script runs
//    with the monster attached, NpcRuntime.UnitEvent)
//
// Hand-off between map actors (rathena has one map server loop; here every map has its own actor, MapActor.cs):
//  1. On the old map's actor: the checks (PlanWarp), unit_stop_attack, the cast cancel, unit_remove_map with the clr
//     type (walk, skill timers and the RemoveOnChangeMap statuses go there), skill_clear_unitgroup when
//     clear_skills_on_warp has BL_MOB. The status change timers are cancelled there (they belong to the old actor),
//     keeping each entry, its due tick and its kind (end or interval).
//  2. The monster is "in transit" (GameWorld.InTransit) and is posted to the old actor's queue and from there to the
//     new map's actor, so the job that warped it finishes with it before the new actor touches it.
//  3. On the new map's actor: the cell is placed (map_addblock + clif_spawn) and each timer is armed again for the
//     same tick (StatusChange.Arm), so an interval status such as poison keeps its phase as in rathena.
// A spawn-line monster keeps its spawn map (Mob.SpawnMap): it respawns there (Spawner.SetDelaySpawn) and
// @reloadnpcfile frees it on whatever map it is (Spawner.ReloadFile, Mob.LineFreed).
// Differences: the skill units of a monster are always cleared with the default clear_skills_on_warp (rathena does
// the same; with BL_MOB off they stay on the old map and lose their caster here). The arrival is never given up for a
// closed cell (rathena's unit_warp has no gap for a setcell to fall into); a monster whose destination map is removed
// first is freed with it (Freed, GameWorld.RemoveInstanceMap), as unit_free on the instance map would. The OnTouchNPC script runs at once on the map's actor (rathena runs it in
// run_script as well); the walk step stops when the script killed or moved the monster.
// A slave whose master went to another map follows it with slave_stick_with_master (unit_warp, mob.cpp:1546-1549),
// else walks toward the master's coordinates on its own map (mob.cpp:1565-1575, MobSummons.SlaveOfFarMaster).
// A slave of a far master also takes the master's target (mob.cpp:1585-1615, MobSummons.LinkFarMasterTarget).
// NPCs with an owner (dynamicnpc.owner_char_id, made by duplicate_dynamic: World/GameWorld.DynamicNpcs.cs) are skipped
// by OnTouchNPC (npc.cpp:2009-2011).
using RoServer.Core.Battle;
using RoServer.Core.Skills;
using RoServer.Core.Status;
using RoServer.Core.World;
using RoServer.Core.Primitives;

namespace RoServer.Core.Units;

public static class MobWarp
{
    private const int AreaSize = MapInstance.AreaSize;
    private const string OnTouchNpcLabel = "OnTouchNPC"; // script_config.ontouchnpc_event_name (script.cpp:275)

    /// <summary>
    /// unit_warp(md, to, x, y, clr) on the old map's actor: 0 done (the arrival on another map is queued), 1 not on a map
    /// or refused by a map flag, 2 no free cell. x or y below 0 picks a random cell.
    /// </summary>
    public static int Warp(MapInstance from, Mob md, MapInstance? to, int x, int y, VanishType clr)
    {
        from.Actor.CheckAccess();
        if (md.Map != from || from.Data is not { } data) return 1; // bl->prev == nullptr
        to ??= from;
        if (to == from || from.World is not { } world) return MobSkills.UnitWarp(from, md, x, y, clr) ? 0 : 2;
        var plan = ScriptUnits.PlanWarp(world, md, from, to, x, y, from.Random);
        if (plan.Code != 0) return plan.Code;
        Combat.StopAttack(from, md);
        UnitSkill.CastCancel(from, md);
        from.Remove(md, clr); // unit_remove_map(bl, type)
        // if (bl->m != m && battle_config.clear_unit_onwarp & bl->type) skill_clear_unitgroup(bl)
        if ((data.Battle.Get("clear_skills_on_warp", 15) & (int)BlType.Mob) != 0) SkillUnits.ClearOwner(from, md.Id);
        var timers = Detach(md);
        md.X = md.ToX = plan.X;
        md.Y = md.ToY = plan.Y;
        world.BeginTransit(md, to);
        from.Actor.Post(() =>
        {
            // the destination went away meanwhile (an instance map destroyed): the monster would have arrived and been
            // freed with the map in rathena (GameWorld.RemoveInstanceMap drops what is still on its way)
            if (world.LoadedMap(to.Name) != to) { if (world.EndTransit(md)) Freed(md); return; }
            to.Actor.Post(() => Arrive(to, md, timers));
        });
        return 0;
    }

    /// <summary>
    /// unit_free for a monster whose destination map was removed before it arrived (map_instancemap_clean, map.cpp):
    /// status_change_clear(bl, 1). The timers were cancelled on the old actor already, so the entries are only taken
    /// off; the monster is on no map, so nobody sees an icon go. A spawn-line monster leaves its line, as rathena's
    /// unit_free does (md-&gt;spawn-&gt;active--; a non-dynamic spawn loses the monster for good).
    /// </summary>
    internal static void Freed(Mob md)
    {
        foreach (var e in md.Sc.All.ToList())
        {
            e.Timer?.Cancel();
            e.Timer = null;
            md.Sc.Remove(e.Type);
        }
        md.Sc.Opt1 = md.Sc.Opt2 = md.Sc.Opt3 = 0;
    }

    /// <summary>
    /// The status timers leave the old actor: each is cancelled there and remembered with its due time and kind. The
    /// entries stay on the monster as they are (rAthena's timers are not per map, so unit_warp does not touch them).
    /// </summary>
    private static List<(StatusChangeEntry E, long Due, int Kind)> Detach(Mob md)
    {
        var timers = new List<(StatusChangeEntry, long, int)>();
        foreach (var e in md.Sc.All)
        {
            if (e.Timer is not { IsCancelled: false } timer) continue; // INFINITE_TICK: no timer to move
            timers.Add((e, timer.Due, e.TimerKind));
            timer.Cancel();
            e.Timer = null;
        }
        return timers;
    }

    /// <summary>The second half of unit_warp on the new map's actor: map_addblock, clif_spawn, the status timers again.</summary>
    private static void Arrive(MapInstance to, Mob md, List<(StatusChangeEntry E, long Due, int Kind)> timers)
    {
        to.Actor.CheckAccess();
        if (to.World is { } world && !world.EndTransit(md)) return; // dropped with its map (Freed)
        if (md.Map is not null) return;
        if (md.LineFreed || md.Hp <= 0) { Freed(md); return; } // freed by @reloadnpcfile meanwhile (unit_free)
        // The cell PlanWarp picked is used even when it closed (setcell) while the monster was on its way: rathena's
        // unit_warp checks the cell and places the monster in one go, so a later setcell finds it already there (推論).
        // Giving the arrival up here would leave the monster on no map with its statuses taken off.
        // If slaves are set to stick with their master they should drop target if recalled at range
        if (to.Data?.Battle.Get("slave_stick_with_master", 0) is > 0 && md.TargetId != 0
            && (to.Find(md.TargetId) is not { } tbl || !Combat.CheckDistance(md, tbl, AreaSize)))
            md.TargetId = 0;
        to.Add(md, spawned: true); // map_addblock + clif_spawn
        // the same due times on this actor: an interval status (poison) keeps its phase and its count in val4
        foreach (var (e, due, kind) in timers)
            if (md.Sc.Get(e.Type) == e) StatusChange.Arm(to, md, e, due, kind);
    }

    /// <summary>
    /// npc_touch_areanpc2 after a monster's step (unit_walktoxy_timer, unit.cpp:694-699): the first NPC whose area covers
    /// the cell decides. An NPC warp takes it with mob_warp&amp;1 (CLR_OUTSIGHT); a script NPC runs its OnTouchNPC once per
    /// stay in the area (md->areanpc_id) with the monster as st->rid. True when it was warped, or killed by the script.
    /// </summary>
    public static bool TouchArea(MapInstance map, Mob md)
    {
        if (map.Data is not { } data) return false;
        int x = md.X, y = md.Y;
        var mobWarp = data.Battle.Get("mob_warp", 0);
        // By index over map_data.npc[] as there (npc.cpp:2001), no copy: every branch that runs something (a warp, an
        // OnTouchNPC script that may add or remove NPCs) leaves the loop right after. RFC optional item, local batch 33.
        var npcs = map.Npcs;
        for (var i = 0; i < npcs.Count; i++)
        {
            var nd = npcs[i];
            if (!nd.HasArea) break; // map_data.npc[] lists the NPCs with an area first (npc_num_area)
            if (nd.IsInvisible || (nd.Option & UnitOption.OptionCloak) != 0) continue;
            if (nd.OwnerCharId != 0) continue; // dynamicnpc.owner_char_id (npc.cpp:2009-2011)
            switch (nd.Subtype)
            {
                case NpcSubtype.Warp:
                    if ((mobWarp & 1) == 0) continue;
                    break;
                case NpcSubtype.Script:
                    break;
                default:
                    continue; // Keep Searching
            }
            if (!nd.InArea(x, y)) continue;
            // In the npc touch area
            if (nd.Subtype == NpcSubtype.Warp)
            {
                if (nd.Spawn.WarpMap is not { } dest || map.World?.Map(dest) is not { } to) break; // Cannot Warp between map servers
                if (Warp(map, md, to, nd.Spawn.WarpX, nd.Spawn.WarpY, VanishType.OutOfSight) == 0) return true; // Warped
            }
            else if (nd.Id != md.AreaNpcId && nd.Spawn.HasOnTouchNpc && map.World?.NpcScripts is { } scripts) // Already touch this NPC / No OnTouchNPC Event
            {
                var old = md.AreaNpcId;
                md.AreaNpcId = nd.Id;
                // run_script(ev->nd->u.scr.script, ev->pos, md->id, ev->nd->id), at once on this actor
                if (!scripts.UnitEvent(nd.Id, md.Id, OnTouchNpcLabel)) md.AreaNpcId = old; // the event is gone
                else if (md.Map != map || md.Hp <= 0 || map.Find(md.Id) != md) return true; // Not Warped, but killed
            }
            return false;
        }
        return false;
    }

    /// <summary>
    /// mob_warpchase: with monster_ai&amp;0x40, a monster whose target is on another map or out of AREA_SIZE walks to the
    /// warp in its view range (db->range2) whose exit is closest to the target. 0 no chase, 1 walking to a warp now, 2
    /// already walking to one. targetMap is the target's map (GameWorld.UnitAt for a target on another actor; its
    /// position may then be one step behind).
    /// </summary>
    public static int WarpChase(MapInstance map, Mob md, Unit? target, MapInstance? targetMap)
    {
        if (map.Data is not { } data) return 0;
        var bc = data.Battle;
        if ((bc.Get("monster_ai", 0) & 0x40) == 0) return 0; // Warp chase disabled
        if (target is null) return 0; // No target
        if (targetMap is null) return 0; // Target isn't on any map
        var mobWarp = bc.Get("mob_warp", 0);
        bool npcs = (mobWarp & 1) != 0, skills = (mobWarp & 2) != 0;
        if (!npcs && !skills) return 0; // No warp types to search for
        if (targetMap == map && Combat.CheckDistance(md, target, AreaSize)) return 0; // No need to do a warp chase.
        if (md.IsWalking && map.IsNpcCell(md.ToX, md.ToY)) return 2; // Already walking to a warp.

        int tx = target.X, ty = target.Y;
        var range = md.Data.ViewRange;
        var distance = AreaSize;
        Unit? warp = null;
        bool InRange(int x, int y) => Math.Abs(x - md.X) <= range && Math.Abs(y - md.Y) <= range; // map_foreachinallrange
        bool NoBranch(string dest) => (mobWarp & 4) != 0 && !string.Equals(dest, map.Name, StringComparison.OrdinalIgnoreCase)
                                      && map.World?.MapFlags.On(dest, MapFlags.NoBranch) == true;
        if (npcs)
            foreach (var nd in map.Npcs)
            {
                // NPC Warp: not a warp, or does not lead to the same map as target
                if (nd.Subtype != NpcSubtype.Warp || nd.Spawn.WarpMap is not { } dest || !InRange(nd.X, nd.Y)) continue;
                if (!string.Equals(dest, targetMap.Name, StringComparison.OrdinalIgnoreCase)) continue;
                if (NoBranch(dest)) continue; // Leads to a different map that is set to not be accessible through warp chase
                var d = Combat.Distance(tx - nd.Spawn.WarpX, ty - nd.Spawn.WarpY); // Get distance from warp exit to target
                if (d < distance) { warp = nd; distance = d; } // Pick warp that leads closest to target
            }
        if (skills)
            foreach (var g in SkillUnits.Groups(map))
            {
                if (g.UnitId != SkillUnits.UntWarpWaiting || g.WarpMap is not { } dest) continue; // UNT_DIMENSIONDOOR and others: no
                if (!string.Equals(dest, targetMap.Name, StringComparison.OrdinalIgnoreCase) || NoBranch(dest)) continue;
                var d = Combat.Distance(tx - (g.Val2 >> 16), ty - (g.Val2 & 0xffff));
                foreach (var u in g.Units)
                    if (u.Alive && InRange(u.X, u.Y) && d < distance && SkillUnitBlocks.Of(map, u) is { } su) { warp = su; distance = d; }
            }
        // unit_walktobl(md, warp, 0, 0): to_x/to_y become the warp's cell and target_to the warp, also while walking
        return warp is not null && map.WalkToBl(md, warp, 0, 0) ? 1 : 0;
    }

    /// <summary>The target of a monster wherever it is: this map first, then another map's actor (map_id2bl).</summary>
    public static (Unit? Unit, MapInstance? Map) FindTarget(MapInstance map, int id)
    {
        if (id == 0) return (null, null);
        if (map.Find(id) is { } here) return (here, map);
        if (map.World is not { } world) return (null, null);
        if (world.UnitAt(id) is { } at) return (at.Unit, at.Map);
        // A player between maps: pc_setpos has already set sd->m, x and y (pc.cpp:7121-7124) and map_id2bl still finds
        // them before clif_parse_LoadEndAck puts them back on a map. Live batch 23: rathena's Deviace followed through
        // the prontera -> prt_fild08 warp; here it dropped the player while the client was loading.
        if (world.OnlineByAccount(id) is { Map: null, PendingMap: { } pending } p) return (p, pending);
        return (null, null);
    }
}
