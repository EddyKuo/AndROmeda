// Monster AI. Ported from rathena (commit 1c33058), GPL-3.0:
//  - mob_ai_sub_hard (src/map/mob.cpp:1841-2217), mob_ai_sub_hard_attacktimer (mob.cpp:2228-2248)
//  - mob_can_changetarget (mob.cpp:1215-1252), mob_target (mob.cpp:1290-1309)
//  - mob_ai_sub_hard_activesearch (mob.cpp:1314-1364, ACTIVEPATHSEARCH), mob_ai_sub_hard_changechase (1369-1390)
//  - mob_unlocktarget (mob.cpp:1627-1668), mob_randomwalk (mob.cpp:1673-1768), mob_is_chasing (988-997)
//  - mob_set_attacked_id (mob.cpp:2259-2306) for player attackers
//  - mob_ai_sub_hard_timer, mob_ai_sub_foreachclient, mob_ai_sub_lazy, mob_ai_lazy, mob_ai_hard (mob.cpp:2332-2477)
//  - mob_clean_spotted / mob_add_spotted / mob_is_spotted (mob.cpp:97-148)
// Timers: mob_ai_hard every MIN_MOBTHINKTIME (100 ms) and mob_ai_lazy every 1 s, one pair per map actor
// (rathena runs one global pair, do_init_mob mob.cpp:7363-7364). rathena's mob_ai_hard walks the players
// (map_foreachpc, mob.cpp:2468-2477), so a map without players costs it nothing; here the map's hard timer stops itself
// on a tick that finds no player (and no monster_ai&0x20) and is put back on the same 100 ms grid when one comes
// (MobHardAiTimer below). The ticks the monsters think on are the same as with a timer that never stops.
// Slaves (master_id) run mob_ai_sub_hard_slavemob from Units/MobSummons.cs in the hard and lazy AI. Monster skills
// (mobskill_use before the AI, rude-attacked and idle skills) and looting are in Units/MobSkills.cs.
// Warp chasing (mob_warpchase, monster_ai&0x40) is Units/MobWarp.cs, from the hard and lazy AI.
// Left out: provoke, battleground guardians, the blind view range,
// force-walk script states, idle NPC events, the cell stack limit
// scatter (official_cell_stack_limit with monster_ai&0x8), MD_TARGETWEAK level check is ported, gangster paradise is not.
// The spotted log drops players that are no longer on this map (rathena: no longer online).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.World;

namespace RoServer.Core.Units;

public static class MobAi
{
    public const int MinMobThinkTime = 100;     // mob.hpp:35
    public const int MinRandomWalkTime = 4000;  // mob.hpp:39
    public const int MobSkillInterval = 1000;   // mob.hpp:42
    private const int ActiveAiRange = 4;        // mob.cpp:46
    private const int AreaSize = MapInstance.AreaSize;

    private static BattleConfig Conf(MapInstance map) => Combat.Conf(map);

    /// <summary>Adds the hard (100 ms) and lazy (1 s) AI interval timers to the map's actor.</summary>
    public static void Start(MapInstance map)
    {
        map.Actor.CheckAccess();
        var now = map.Now;
        var hard = map.MobHardAi;
        hard.Handle?.Cancel();
        hard.Anchor = now;
        Volatile.Write(ref hard.Suspended, 0);
        hard.Handle = map.Actor.AddTimer(now + MinMobThinkTime, tick => HardTimer(map, tick), MinMobThinkTime);
        map.Actor.AddTimer(now + MinMobThinkTime * 10, tick => LazyTimer(map, tick), MinMobThinkTime * 10);
    }

    /// <summary>
    /// The map's mob_ai_hard timer while nobody is there to wake monsters. rathena's single timer runs
    /// map_foreachpc(mob_ai_sub_foreachclient) (mob.cpp:2468-2477): only monsters within AREA_SIZE + ACTIVE_AI_RANGE of a
    /// player think, so on a map without players (sd->m is set for a player still loading too, pc.cpp:7121-7124) the
    /// tick does nothing. Here such a tick cancels the map's timer instead of letting it fire ten times a second for
    /// nothing (237 loaded maps, 2026-12-18 load run). A player placed on the map (MapInstance.Add), pointed at it
    /// (Player.PendingMap), added online while pointed at it (GameWorld.TryAddOnline), left on no map while pointed at it
    /// (MapInstance.Remove), or monster_ai changed (setbattleflag) calls Wake, which puts the timer back at the first tick
    /// of the old 100 ms grid (Anchor + k * 100) that is not before the wake. Spawn and respawn timers and the 1 s lazy
    /// timer are not touched: mob_ai_lazy, with mob_active_time / boss_active_time, keeps running on every map.
    /// Suspended is read by other threads (Wake): the actor writes it, then rechecks for players after a full fence, and
    /// Wake writes the player state, then reads it after a full fence, so one of the two always sees the other.
    /// </summary>
    internal sealed class MobHardAiTimer
    {
        internal TimerHandle? Handle;
        /// <summary>The tick the hard timer last ran with (the grid it re-arms on, timer.cpp:400-404).</summary>
        internal long Anchor;
        internal int Suspended;
        /// <summary>How many times the timer stopped itself (tests).</summary>
        internal int Suspends;
        /// <summary>HardTimer's player list, kept between ticks (null while a tick is using it).</summary>
        internal List<Player>? Players = [];
    }

    /// <summary>True while the map's hard AI timer is stopped because no player is on or entering the map.</summary>
    public static bool HardAiSuspended(MapInstance map) => Volatile.Read(ref map.MobHardAi.Suspended) != 0;

    /// <summary>
    /// Puts the hard AI timer back if it stopped itself; any thread. Callers change the player state first (see
    /// MobHardAiTimer). A wake from another thread is a job on the map's queue, with the clock read here.
    /// </summary>
    public static void Wake(MapInstance map)
    {
        var hard = map.MobHardAi;
        Interlocked.MemoryBarrier();
        if (Volatile.Read(ref hard.Suspended) == 0) return;
        var at = map.Now;
        if (map.Actor.IsCurrent) Resume(map, at);
        else map.Actor.Post(() => Resume(map, at));
    }

    private static void Resume(MapInstance map, long at)
    {
        var hard = map.MobHardAi;
        if (Interlocked.Exchange(ref hard.Suspended, 0) == 0) return;
        // The first tick of the grid the timer would have kept to that is not before the wake.
        var due = hard.Anchor + MinMobThinkTime;
        if (at > due) due += (at - due + MinMobThinkTime - 1) / MinMobThinkTime * MinMobThinkTime;
        hard.Handle = map.Actor.AddTimer(due, tick => HardTimer(map, tick), MinMobThinkTime);
    }

    /// <summary>A player on the map or one loading it (map_foreachpc sees both).</summary>
    private static bool AnyPlayer(MapInstance map)
    {
        foreach (var u in map.ForMap(mobs: false))
            if (u is Player { OnMap: true }) return true;
        return map.World?.Online.Any(p => p.Map is null && p.PendingMap == map) ?? false;
    }

    // Ported from rathena src/map/mob.cpp:2468-2477 and 2332-2355 (commit 1c33058), GPL-3.0
    /// <summary>mob_ai_hard: every monster within AREA_SIZE + ACTIVE_AI_RANGE of a player thinks.</summary>
    public static void HardTimer(MapInstance map, long tick)
    {
        var hard = map.MobHardAi;
        hard.Anchor = tick;
        if ((Conf(map).Get("monster_ai", 0) & 0x20) != 0)
        {
            LazyTimer(map, tick);
            return;
        }
        // map_foreachpc walks every session, also players still loading: pc_setpos has already set sd->m, x and y
        // (pc.cpp:7121-7124), so map_foreachinallrange around them wakes the monsters at the new cell. Live batch 27
        // (mobjump): a Spore hitting the player followed him through a 9-cell @jump on rathena, stood still here.
        var players = hard.Players ?? [];
        hard.Players = null; // a HardTimer run from inside this one (tests) gets a list of its own
        try
        {
            foreach (var u in map.ForMap(mobs: false))
                if (u is Player { OnMap: true } op) players.Add(op);
            if (map.World is { } w)
                foreach (var p in w.Online)
                    if (p.Map is null && p.PendingMap == map) players.Add(p);
            if (players.Count == 0)
            {
                Suspend(map);
                return;
            }
            // map_foreachinallrange(mob_ai_sub_hard, sd, AREA_SIZE + ACTIVE_AI_RANGE, BL_MOB): the monsters around each player,
            // copied per player (a monster's AI may add, remove or move units) in block order
            foreach (var sd in players)
            {
                foreach (var u in map.ForRange(sd.X, sd.Y, AreaSize + ActiveAiRange, others: false))
                {
                    var md = (Mob)u;
                    if (!MapInstance.InArea(sd.X, sd.Y, md.X, md.Y, AreaSize + ActiveAiRange)) continue;
                    AddSpotted(md, sd.CharId);
                    if (SubHard(map, md, tick)) md.LastPcNearTime = tick;
                }
            }
        }
        finally
        {
            players.Clear();
            hard.Players = players;
        }
    }

    // Ported from rathena src/map/mob.cpp:2460-2466 and 2359-2455 (commit 1c33058), GPL-3.0
    /// <summary>mob_ai_lazy: monsters away from players walk around now and then.</summary>
    public static void LazyTimer(MapInstance map, long tick)
    {
        // monster_ai&0x20 runs the lazy AI from the hard timer on every map, players or not (mob.cpp:2470-2471)
        if ((Conf(map).Get("monster_ai", 0) & 0x20) != 0 && HardAiSuspended(map)) Resume(map, tick);
        foreach (var u in map.ForMap())
            if (u is Mob md) SubLazy(map, md, tick);
    }

    /// <summary>The hard timer found no player: stop it until Wake (MobHardAiTimer). Only the timer Start made stops.</summary>
    private static void Suspend(MapInstance map)
    {
        var hard = map.MobHardAi;
        if (hard.Handle is null || hard.Handle.IsCancelled) return; // HardTimer called by hand (tests)
        Volatile.Write(ref hard.Suspended, 1);
        Interlocked.MemoryBarrier();
        if (AnyPlayer(map))
        {
            Volatile.Write(ref hard.Suspended, 0); // came in after the list above was made: the next tick sees them
            return;
        }
        hard.Handle.Cancel();
        hard.Handle = null;
        hard.Suspends++;
    }

    private static void SubLazy(MapInstance map, Mob md, long tick)
    {
        if (md.Map != map) return;
        var bc = Conf(map);
        if ((bc.Get("monster_ai", 0) & 0x20) != 0 && map.Players.Any())
        {
            SubHard(map, md, tick);
            return;
        }
        if (md.Hp == 0) return;
        var statusImmune = (md.Mode & MobMode.StatusImmune) != 0;
        var activeTime = statusImmune ? bc.Get("boss_active_time", 0) : bc.Get("mob_active_time", 0);
        if (activeTime != 0 && md.LastPcNearTime != 0 && tick - md.NextThinkTime > 0)
        {
            if (tick - md.LastPcNearTime < activeTime)
            {
                SubHard(map, md, tick);
                return;
            }
            md.LastPcNearTime = 0;
        }
        CleanSpotted(map, md);
        // Don't continue if the hard AI was executed recently (twice the hard interval, for lag)
        if (tick - md.NextThinkTime < MinMobThinkTime * 2) return;
        // Don't continue if skills cannot be used yet (mob.cpp:2406-2408; review M3: a fresh spawn waits 1 s)
        if (tick - md.LastSkillCheck < MobSkillInterval) return;
        // Check for warp chase if there's still a target (mob.cpp:2410-2415)
        if (md.TargetId > 0 && MobWarp.FindTarget(map, md.TargetId) is ({ } wt, var wm) && MobWarp.WarpChase(map, md, wt, wm) > 0) return;
        // mob.cpp:2417-2428: slaves follow their master, after the warp chase as in rAthena
        if (md.MasterId != 0)
        {
            if (!IsSpotted(md))
            {
                if (bc.Get("slave_active_with_master", 0) == 0) return;
                // Get mob data of master (map_id2md: on another map's actor its spotted log may be one step behind)
                var mmd = map.Find(md.MasterId) as Mob ?? map.World?.UnitAt(md.MasterId)?.Unit as Mob;
                // If neither master nor slave have been spotted we don't have to execute the slave AI
                if (mmd is not null && !IsSpotted(mmd)) return;
            }
            MobSummons.SlaveAi(map, md, tick);
            return;
        }
        UnlockTarget(map, md, tick);
        if (md.NextWalkTime - tick < 0 && (md.Mode & MobMode.CanMove) != 0 && Combat.CanMove(md, tick))
        {
            var rate = statusImmune ? bc.Get("boss_nopc_move_rate", 100) : bc.Get("mob_nopc_move_rate", 100);
            if (IsSpotted(md) && map.Random.Next(100) < rate) RandomWalk(map, md, tick);
        }
        else if (!md.IsWalking)
        {
            // Probability for monsters far from players to use their idle skill (mob.cpp:2443-2452)
            var rate = statusImmune ? bc.Get("boss_nopc_idleskill_rate", 100) : bc.Get("mob_nopc_idleskill_rate", 100);
            if (IsSpotted(md) && map.Random.Next(100) < rate) MobSkills.Use(map, md, tick, -1);
        }
    }

    // Ported from rathena src/map/mob.cpp:97-148 (commit 1c33058), GPL-3.0
    public static void AddSpotted(Mob md, int charId)
    {
        if (md.Spotted.Count < Mob.DamageLogSize) md.Spotted.Add(charId);
    }

    public static bool IsSpotted(Mob md) => md.Spotted.Count > 0;

    private static void CleanSpotted(MapInstance map, Mob md)
    {
        if (md.Spotted.Count == 0) return;
        // the char ids of Players, kept by MapInstance.Add / Remove: this ran for every spotted monster every second and
        // walked the map's blocks twice each time (perf48)
        md.Spotted.RemoveWhere(id => !map.HasPlayerChar(id));
    }

    // Ported from rathena src/map/mob.cpp:988-997 (commit 1c33058), GPL-3.0
    public static bool IsChasing(MobSkillState s) => s is MobSkillState.Loot or MobSkillState.Rush or MobSkillState.Follow;

    // Ported from rathena src/map/mob.cpp:1215-1252 (commit 1c33058), GPL-3.0
    /// <summary>mob_can_changetarget (provoke is not ported).</summary>
    public static bool CanChangeTarget(MapInstance map, Mob md, Unit target, MobMode mode)
    {
        var ai = Conf(map).Get("monster_ai", 0);
        // Special feature that makes monsters always attack the person that provoked them (mob.cpp:1231-1238)
        if ((ai & 0x800) != 0 && md.ProvokeFlag != 0)
        {
            if (md.ProvokeFlag == target.Id) return true;
            if ((ai & 0x4) == 0) return false;
        }
        switch (md.SkillState)
        {
            case MobSkillState.Berserk:
                if ((mode & MobMode.ChangeTargetMelee) == 0) return false;
                if (md.NormAttackedId == target.Id) return true;
                if ((ai & 0x80) == 0) return false;
                return (ai & 0x4) != 0 || Combat.CheckDistance(md, target, md.Status.Rhw.Range + 1);
            case MobSkillState.Rush:
                return (mode & MobMode.ChangeTargetChase) != 0;
            case MobSkillState.Follow:
            case MobSkillState.Angry:
            case MobSkillState.Idle:
            case MobSkillState.Walk:
            case MobSkillState.Loot:
                return true;
            default:
                return false;
        }
    }

    // Ported from rathena src/map/mob.cpp:1290-1309 (commit 1c33058), GPL-3.0
    /// <summary>mob_target: lock on unless the current target cannot be changed.</summary>
    public static void Target(MapInstance map, Mob md, Unit bl)
    {
        if (md.TargetId != 0 && !CanChangeTarget(map, md, bl, md.Mode)) return;
        if (!Combat.CanTarget(md, bl)) return;
        md.TargetId = bl.Id;
        if (md.ProvokeFlag != 0 && bl.Id != md.ProvokeFlag) md.ProvokeFlag = 0;
        if (md.ProvokeFlag != 0 && md.Aggressive) md.Aggressive = false; // an angry monster that is provoked retaliates
    }

    // Ported from rathena src/map/mob.cpp:1627-1668 (commit 1c33058), GPL-3.0
    /// <summary>mob_unlocktarget: back to idle, next random walk 4-5 s later.</summary>
    public static void UnlockTarget(MapInstance map, Mob md, long tick)
    {
        switch (md.SkillState)
        {
            case MobSkillState.Walk:
                if (md.IsWalking) break;
                md.SetState(MobSkillState.Idle);
                break; // MSS_IDLE: idle NPC events are not ported
            case MobSkillState.Idle:
                break;
            default:
                // Looters that lost their target stop after 0.5-1.5 cells moved (mob.cpp:1642-1644). It stopped at once and
                // without a packet, and the client let it walk on to the item: a player who picks things up beside it then
                // struck at, or cast at, a monster that stood somewhere else for the server (LESSONS 2026-12-29).
                if (md.SkillState == MobSkillState.Loot) map.StopWalkingSoon(md);
                Combat.StopAttack(map, md);
                md.SetState(MobSkillState.Idle);
                md.NextWalkTime = (Conf(map).Get("monster_ai", 0) & 0x8) != 0
                    ? tick + map.Random.Next(1000)
                    : tick + map.Random.Next(1000) + MinRandomWalkTime;
                break;
        }
        if (md.TargetId != 0)
        {
            md.TargetId = 0;
            Combat.SetTarget(map, md, 0);
        }
        md.AttackContinue = false;
        md.TargetTo = 0;
    }

    // Ported from rathena src/map/mob.cpp:1673-1768 (commit 1c33058), GPL-3.0
    /// <summary>mob_randomwalk: walk to a random passable cell up to 7 cells away.</summary>
    public static bool RandomWalk(MapInstance map, Mob md, long tick)
    {
        const int d = 7;
        if (md.NextWalkTime - tick > 0 || (md.Mode & MobMode.NoRandomWalk) != 0 || !Combat.CanMove(md, tick)
            || (md.Mode & MobMode.CanMove) == 0)
            return false;
        md.AttackContinue = false;
        md.TargetTo = 0;
        var r = map.Random.Next(int.MaxValue);
        var rdir = map.Random.Next(4);
        var dx = r % (d * 2 + 1) - d;
        var dy = r / (d * 2 + 1) % (d * 2 + 1) - d;
        const int max = (d * 2 + 1) * (d * 2 + 1);
        int i;
        for (i = 0; i < max; i++)
        {
            int x = dx + md.X, y = dy + md.Y;
            if ((x != md.X || y != md.Y) && map.Cells.Walkable(x, y) && WalkToXy(map, md, x, y)) break;
            // Could not move to cell, try the 7th cell in the direction decided by rdir
            switch (rdir)
            {
                case 0:
                    dx += d;
                    if (dx > d) { dx -= d * 2 + 1; dy += d; if (dy > d) dy -= d * 2 + 1; }
                    break;
                case 1:
                    dx -= d;
                    if (dx < -d) { dx += d * 2 + 1; dy -= d; if (dy < -d) dy += d * 2 + 1; }
                    break;
                case 2:
                    dy += d;
                    if (dy > d) { dy -= d * 2 + 1; dx += d; if (dx > d) dx -= d * 2 + 1; }
                    break;
                case 3:
                    dy -= d;
                    if (dy < -d) { dy += d * 2 + 1; dx -= d; if (dx < -d) dx += d * 2 + 1; }
                    break;
            }
        }
        if (i == max)
        {
            if (Conf(map).Get("monster_stuck_warning", 0) != 0 /* battle.cpp:8764 config name (review M1) */ && ++md.MoveFailCount > 1000)
            {
                md.MoveFailCount = 0;
                Spawner.Spawn(map, md);
            }
            return false;
        }
        md.SetState(MobSkillState.Walk);
        md.MoveFailCount = 0;
        md.NextWalkTime = tick + map.Random.Next(1000) + MinRandomWalkTime + WalkPathTime(md);
        return true;
    }

    /// <summary>unit_walktoxy for a monster: max_walk_path and OFFICIAL_WALKPATH, then walk.</summary>
    private static bool WalkToXy(MapInstance map, Mob md, int x, int y)
    {
        var path = PathSearchPort.Search(map.Cells, md.X, md.Y, x, y);
        if (path is null || path.Count == 0) return false;
        if (path.Count > Conf(map).Get("max_walk_path", 17)) return false;
        if (path.Count > 14 && !Combat.PathSearchLong(map.Cells, md.X, md.Y, x, y, wallOnly: false)) return false;
        return map.WalkTo(md, x, y);
    }

    /// <summary>unit_get_walkpath_time: the time the remaining path takes.</summary>
    private static int WalkPathTime(Mob md)
    {
        if (md.Path is not { } path) return 0;
        var t = 0;
        for (var i = md.PathPos; i < path.Count; i++)
            t += PathSearchPort.IsDiagonal(path[i]) ? md.Speed * PathSearchPort.MoveDiagonalCost / PathSearchPort.MoveCost : md.Speed;
        return t;
    }

    // Ported from rathena src/map/mob.cpp:2228-2248 (commit 1c33058), GPL-3.0
    /// <summary>mob_ai_sub_hard_attacktimer: at the end of the attack delay the whole AI runs again.</summary>
    public static bool AttackTimer(MapInstance map, Mob md, long tick)
    {
        // map_id2bl: a target that left for another map is still found there (Units/MobWarp.cs)
        var (target, targetMap) = MobWarp.FindTarget(map, md.Target);
        if (target is null) return false; // No target anymore
        if (MobWarp.WarpChase(map, md, target, targetMap) > 0) return true; // Check for warp chase
        // status_check_visibility(&md, target, true): src->m != target->m is not visible (status.cpp:2313)
        if (targetMap != map || !Combat.CheckVisibility(md, target)) return false;
        SubHard(map, md, tick);
        return true;
    }

    // Ported from rathena src/map/mob.cpp:2259-2306 (commit 1c33058), GPL-3.0
    /// <summary>mob_set_attacked_id (mob_attacked / mob_norm_attacked timers): remember the attacker and think now.</summary>
    public static void SetAttackedId(MapInstance map, Mob md, int srcId, long tick, bool isNormAttacked)
    {
        if (map.Find(srcId) is null || md.Map != map) return;
        md.AttackedId = srcId;
        if (isNormAttacked) md.NormAttackedId = md.AttackedId;
        md.Aggressive = false; // as it was attacked, the monster leaves aggressive mode
        SubHard(map, md, tick);
    }

    // Ported from rathena src/map/mob.cpp:1314-1364 (commit 1c33058), GPL-3.0
    /// <summary>mob_ai_sub_hard_activesearch over the view range: lock on the closest reachable enemy.</summary>
    private static Unit? ActiveSearch(MapInstance map, Mob md, int viewRange, MobMode mode, Unit? target)
    {
        foreach (var bl in map.ForRange(md.X, md.Y, viewRange))
        {
            if (bl == md || bl == target || !Combat.CheckDistance(md, bl, viewRange)) continue; // map_foreachinallrange
            if (!Combat.CanTarget(md, bl)) continue;
            if ((mode & MobMode.TargetWeak) != 0 && bl is Player wp && wp.Character.BaseLevel >= md.Level - 5) continue;
            if ((mode & MobMode.TargetWeak) != 0 && bl is Companion wc && wc.Level >= md.Level - 5) continue;
            // mob.cpp:1340-1342 HOMSET_FIRST_TARGET: a homunculus target is never overridden
            if (target is Homunculus && bl is not Homunculus && (Combat.Conf(map).Get("hom_setting", 0x3D) & 0x04) != 0) continue;
            if (!Combat.IsEnemy(md, bl)) continue;
            if (Skills.RogueSkills.Protected(md, bl)) continue; // gangster paradise protection (mob.cpp:1336-1338)
            var dist = Combat.Distance(md, bl);
            if ((target is null || !Combat.CheckDistance(md, target, dist)) && Combat.BattleCheckRange(md, bl, md.Data.ViewRange))
            {
                // ACTIVEPATHSEARCH: count walk path cells; standing monsters use range2, walking ones range3
                var wpd = PathSearchPort.Search(map.Cells, md.X, md.Y, bl.X, bl.Y, false, (x, y) => !map.Cells.Shootable(x, y));
                if (wpd is null) continue;
                if ((!md.IsWalking && wpd.Count > md.Data.ViewRange) || (md.IsWalking && wpd.Count > md.Data.ChaseRange)) continue;
                target = bl;
                md.TargetId = bl.Id;
            }
        }
        return target;
    }

    // Ported from rathena src/map/mob.cpp:1369-1390 (commit 1c33058), GPL-3.0
    private static Unit? ChangeChase(MapInstance map, Mob md, int searchSize, Unit? target)
    {
        foreach (var bl in map.ForRange(md.X, md.Y, searchSize))
        {
            if (bl == target || !Combat.CheckDistance(md, bl, searchSize)) continue;
            if (!Combat.IsEnemy(md, bl) || !Combat.CanTarget(md, bl)) continue;
            if (Combat.BattleCheckRange(md, bl, md.Status.Rhw.Range))
            {
                target = bl;
                md.TargetId = bl.Id;
            }
        }
        return target;
    }

    /// <summary>mob_can_reach: unit_can_reach_bl with a walking range.</summary>
    private static bool CanReach(MapInstance map, Mob md, Unit bl, int range) => map.CanReachBl(md, bl, range, false, out _, out _);

    // Ported from rathena src/map/mob.cpp:1841-2217 (commit 1c33058), GPL-3.0
    /// <summary>mob_ai_sub_hard: one think step. True when the AI ran.</summary>
    public static bool SubHard(MapInstance map, Mob md, long tick)
    {
        if (md.Map != map || md.Hp == 0) return false;
        if (tick - md.NextThinkTime < 0) return false;
        md.NextThinkTime = tick; // keeps the lazy AI from running at the same time
        if (md.Cast.Timer is not null) return false; // casting (mob.cpp:1860-1861)
        // Abnormalities: should reset targets (mob.cpp:1863-1867; OPT1_STONEWAIT 6 and OPT1_BURNING 7 do not)
        if ((md.Sc.Opt1 != 0 && md.Sc.Opt1 != 6 && md.Sc.Opt1 != 7) || MobSkills.LosesTarget(map, md))
        {
            md.TargetId = md.AttackedId = md.NormAttackedId = 0;
            return false;
        }
        // Before a monster processes its AI it checks for a skill; one used ends this think (mob.cpp:1869-1888)
        if (!md.IsWalking)
        {
            var skillReady = md.SkillState == MobSkillState.Berserk ? tick - md.AttackableTime >= 0 : tick - md.LastSkillCheck >= MobSkillInterval;
            if (skillReady && MobSkills.Use(map, md, tick, -1)) return true;
        }
        var bc = Conf(map);
        var ai = bc.Get("monster_ai", 0);
        var chaseRefresh = bc.Get("monster_chase_refresh", 32);
        var viewRange = md.Sc.Has(Status.Sc.Blind) ? 1 : md.Data.ViewRange; // mob.cpp:1894-1897
        var mode = md.Mode;
        var range = md.Status.Rhw.Range;
        var canMove = (mode & MobMode.CanMove) != 0 && Combat.CanMove(md, tick);
        if (canMove) md.LastCanMove = tick;

        Unit? tbl = null;
        if (md.TargetId != 0)
        {
            // Check validity of current target. map_id2bl also finds a player between maps, with tbl->m already the map
            // being loaded (pc.cpp:7121-7124): one warped on this map (@jump, Teleport) is still a valid target here,
            // because status_check_skilluse does not look at bl->prev (status.cpp:2040-2260). Local batch 24.
            var (found, foundMap) = MobWarp.FindTarget(map, md.TargetId);
            tbl = found;
            if (tbl is null || foundMap != map || (md.AttackTimer is null && tbl is not Items.FloorItem && !CanTargetLoading(md, tbl))
                || Skills.RogueSkills.Protected(md, tbl) // gangster's paradise (mob.cpp:1911-1912)
                || Battle.WarpInvincibility.Active(tbl)) // invincible_timer (mob.cpp:1912)
            {
                // mob.cpp:1914-1915: chase the target through a warp (map_id2bl finds it on another map too)
                var (far, farMap) = (tbl, foundMap);
                if (MobWarp.WarpChase(map, md, far, farMap) > 0) return true; // Chasing this target.
                // Walk at least "mob_chase_refresh" cells before dropping the target unless it is gone. mob.cpp:1916 tests
                // map_id2bl's result, which is also a player on another map or between maps (live batch 23).
                if (far is not null && md.IsWalking && (!canMove || md.PathPos <= chaseRefresh)) return true;
                UnlockTarget(map, md, tick);
                tbl = null;
            }
            // Chasing monsters that stopped recheck their target; items are handled later
            if (tbl is not null && tbl is not Items.FloorItem && !md.IsWalking && IsChasing(md.SkillState) && !Combat.BattleCheckRange(md, tbl, range)
                && !Combat.CheckVisibility(md, tbl))
            {
                UnlockTarget(map, md, tick);
                return true;
            }
        }

        // Check for target change.
        if (md.AttackedId != 0 && (mode & MobMode.CanAttack) != 0)
        {
            if (md.AttackedId == md.TargetId)
            {
                // Rude attacked check
                if (tbl is not null && !Combat.BattleCheckRange(md, tbl, range)
                    && ((!canMove && tick - md.CanMoveTick > 0 && ((ai & 0x2) != 0 || HeldInPlace(md))) || !CanReach(map, md, tbl, md.Data.ChaseRange))
                    && ++md.AttackedCount > MobSkills.RudeAttackedCount)
                    MobSkills.Use(map, md, tick, (int)MobSkillCond.RudeAttacked);
            }
            else if (map.Find(md.AttackedId) is { } abl && (tbl is null || CanChangeTarget(map, md, abl, mode)))
            {
                var dist = Combat.Distance(md, abl);
                if (abl.Map != map || dist > AreaSize || !Combat.IsEnemy(md, abl)
                    || ((ai & 0x2) != 0 && !Combat.CanTarget(md, abl))
                    || (!Combat.BattleCheckRange(md, abl, range)
                        && ((!canMove && tick - md.CanMoveTick > 0 && ((ai & 0x2) != 0 || HeldInPlace(md))) || !CanReach(map, md, abl, dist + md.Data.ChaseRange))))
                {
                    // rude attacked; self damage does not count
                    if (abl.Id != md.Id && ++md.AttackedCount > MobSkills.RudeAttackedCount) MobSkills.Use(map, md, tick, (int)MobSkillCond.RudeAttacked);
                }
                else if ((ai & 0x2) == 0 && !Combat.CanTarget(md, abl))
                {
                    // can't attack back, but didn't invoke a rude attacked skill
                }
                else
                {
                    md.TargetId = md.AttackedId;
                    if (md.AttackedCount > 0) md.AttackedCount--;
                    tbl = abl;
                }
            }
            md.AttackedId = md.NormAttackedId = 0;
        }

        // Processing of slave monster (mob.cpp:1997-2003)
        if (md.MasterId > 0)
        {
            if (MobSummons.SlaveAi(map, md, tick)) return true;
            if (md.TargetId != 0 && tbl is null) tbl = map.Find(md.TargetId); // the master's target it just locked
        }

        // Scan area for items to loot (mob.cpp:2008-2022), then for targets
        tbl = MobSkills.LootSearch(map, md, tbl, tick, canMove, mode);
        if (((mode & MobMode.Aggressive) != 0 && tbl is null) || md.SkillState == MobSkillState.Follow)
        {
            var prev = md.TargetId;
            tbl = ActiveSearch(map, md, viewRange, mode, tbl);
            // A new target already in attack range: rush mode at once
            if (tbl is not null && prev != md.TargetId && Combat.BattleCheckRange(md, tbl, range))
            {
                md.Aggressive = false;
                md.SetState(MobSkillState.Rush);
            }
        }
        else if ((mode & MobMode.ChangeChase) != 0 && md.SkillState is MobSkillState.Rush or MobSkillState.Follow)
        {
            tbl = ChangeChase(map, md, Math.Min(viewRange, range), tbl);
        }

        if (tbl is null)
        {
            UnlockTarget(map, md, tick);
            if (md.NextWalkTime - tick <= 0 && !RandomWalk(map, md, tick))
            {
                // Delay next random walk when this one failed
                md.NextWalkTime = md.NextWalkTime < md.CanMoveTick ? md.CanMoveTick : tick + map.Random.Next(1000);
            }
            return true;
        }

        // Target exists, loot as applicable (mob.cpp:2077-2140)
        if (tbl is Items.FloorItem fitem)
        {
            MobSkills.LootTarget(map, md, fitem, tick, canMove, mode);
            return true;
        }

        // Normal attack only when the target is in range
        if (Combat.BattleCheckRange(md, tbl, range))
        {
            var stop = StopFlag.FixPos | StopFlag.ReleaseTarget;
            // Hiding prevents normal attacks but allows skill usage: the monster pretends it attacked (mob.cpp:2155-2167)
            if ((Status.StatusChange.Option(md) & 0x2) != 0) md.SetState(MobSkillState.Berserk);
            else if (md.Target != tbl.Id || md.AttackTimer is null) stop = Combat.UnitAttack(map, md, tbl.Id, 1);
            if (stop != StopFlag.None) Combat.StopWalking(map, md, stop);
            return true;
        }

        // Only update target cell / drop target after having moved at least "mob_chase_refresh" cells
        if (md.IsWalking && (!canMove || md.PathPos <= chaseRefresh) && IsChasing(md.SkillState)) return true;

        // Out of range
        if ((mode & MobMode.CanMove) == 0 || (!canMove && tick - md.CanMoveTick > 0))
        {
            // Can't chase: immobile monsters unlock their target after a while
            if (md.AttackTimer is null)
            {
                if (tick - md.LastCanMove > bc.Get("mob_unlock_time", 2000)) UnlockTarget(map, md, tick);
                else md.SetState(MobSkillState.Idle);
            }
            return true;
        }

        // Still chasing: only update the path with monster_ai&0x1 when the target left the end cell's range
        if (md.IsWalking && md.TargetTo == tbl.Id
            && ((ai & 0x1) == 0 || CheckDistanceXy(tbl, md.ToX, md.ToY, range) || !Combat.CheckDistance(md, tbl, md.Data.ChaseRange)))
            return true;

        // Angry monsters only chase when the target is in chase range
        if (md.SkillState == MobSkillState.Angry && !CanReach(map, md, tbl, md.Data.ChaseRange))
        {
            UnlockTarget(map, md, tick);
            return true;
        }

        if (!map.WalkToBl(md, tbl, range, 2)) UnlockTarget(map, md, tick);
        return true;
    }

    /// <summary>
    /// status_check_skilluse(md, tbl, 0, 0) for the AI's target check: Combat.CanTarget, except that a player still loading
    /// this map (Combat.MapOf) counts as on it, since rathena's check never reads bl->prev.
    /// </summary>
    private static bool CanTargetLoading(Mob md, Unit tbl) =>
        tbl is Player { Map: null } p
            ? !md.IsDead && !p.IsDead && !Pvp.IsInvisible(p) && !Combat.HiddenFrom(md, p, null, 0)
            : Combat.CanTarget(md, tbl);

    private static bool CheckDistanceXy(Unit bl, int x, int y, int range) => Combat.Distance(bl.X - x, bl.Y - y) <= range;

    /// <summary>
    /// mob_ai_sub_hard's "can't reach back" test (mob.cpp:1943-1946, 1964-1967): with mob_ai 0x2 off, a monster that cannot
    /// move still counts as unable to reach while it is held by SC_SPIDERWEB, SC_BITE, SC_VACUUM_EXTREME, SC_THORNSTRAP or
    /// SC__MANHOLE. md->walktoxy_fail_count is not tracked here.
    /// </summary>
    // Ported from rathena src/map/mob.cpp:1943-1946 (commit 1c33058), GPL-3.0
    public static bool HeldInPlace(Mob md) =>
        md.Sc.Has(Skills.ProfessorSc.SpiderWeb) || md.Sc.Has(Skills.RangerSc.Bite) || md.Sc.Has(Skills.SorcererSc.VacuumExtreme)
        || md.Sc.Has(Skills.GeneticSc.ThornsTrap) || md.Sc.Has(Skills.ShadowChaserSc.Manhole);
}
