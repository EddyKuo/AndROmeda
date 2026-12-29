// The Monster service of the Game API (IMonsterApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M2.cs:
// M2 write operations of the Player group, and the Monster and World groups
// (PRD §5.4, §7 M2-4, M2-6, M2-7). The game rules live in Status/PlayerCommands.cs
// and Battle/Combat.cs; this file checks the caller, finds the subject and runs the
// rule on the right map queue (P3).
//
// From GameApiImpl.Script.cs:
// Game API operations the S3 script commands need (PRD §6.4, M3-7): NPC lookup and view, special effects,
// scripted monster kills and counts, area users, map flags and broadcasts.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:1035-1116 npc_enable_target (MapInstance.Npcs.cs SetNpcView), 1122-1125 npc_name2id
//  - src/map/clif.cpp:9703-9721 clif_specialeffect (ZC_NOTIFY_EFFECT2 0x01f3)
//  - src/map/script.cpp:11446-11519 buildin_killmonster_sub(_strip), 11521-11550 killmonsterall_sub(_strip)
//  - src/map/script.cpp:14353-14400 buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
//  - src/map/script.cpp:12160-12188 BUILDIN_FUNC(getareausers) (map_foreachinallarea, BL_PC)
//  - src/map/clif.cpp:6712-6749 clif_broadcast ("blue"/"ssss" prefixes), 6777-6797 clif_broadcast2
//  - src/map/script.cpp:11957-12062 announce / buildin_announce_sub / mapannounce / areaannounce targets
//
// Left out: the map flags' effects (only the values are kept,
// later systems read them), mapflag-specific setmapflag side effects (pvp, gvg, battleground, noexp...).
//
// From GameApiImpl.ScriptReads.cs:
// Database reads for script commands: getmonsterinfo's mob_db entry and battle_config values (basicskillcheck).
// Ported from rathena src/map/script.cpp:18711-18768 (BUILDIN_FUNC(getmonsterinfo)) and src/map/battle.cpp
// (battle_get_value) (commit 1c33058), GPL-3.0.
//
// From GameApiImpl.Async.cs:
// Game API reads that run on another map's queue without blocking the caller (PRD §5.12). The job runs on the
// map's actor (MapActor.Request); the caller gets a ValueTask and continues on its own queue when the answer comes
// (scripts: NpcCommand.Wait). Same answers as the blocking members; those stay for callers outside any actor.
// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
// 14369-14405, buildin_getareausers_sub / BUILDIN_FUNC(getareausers) 12160-12188, BUILDIN_FUNC(getunitdata)
// 19065-19397 (through ScriptUnits.MobData / NpcData).
using System.Collections.Concurrent;
using RoServer.Core.Battle;
using RoServer.Core.Primitives;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using NpcUnit = RoServer.Core.Units.Npc;

namespace RoServer.Core.Api;

internal sealed partial class MonsterApiService : ApiServiceBase, IMonsterApi
{
    internal MonsterApiService(GameApiFacade api) : base(api) { }

    // ---- Monster ----

    ApiResult<int> IMonsterApi.Find(CallContext ctx, string idOrName)
    {
        if (Denied(ctx, "Monster.Find")) return ResultCode.NotPermitted;
        var id = FindMob(idOrName);
        return id == 0 ? ResultCode.NotFound : ApiResult<int>.Success(id);
    }

    ApiResult<int> IMonsterApi.SearchName(CallContext ctx, string name)
    {
        if (Denied(ctx, "Monster.SearchName")) return ResultCode.NotPermitted;
        var id = SearchMobName(name);
        return id == 0 ? ResultCode.NotFound : ApiResult<int>.Success(id);
    }

    // Ported from rathena src/map/atcommand.cpp:2348-2360 and mob.cpp:262-306 (mobdb_searchname) (commit 1c33058), GPL-3.0
    /// <summary>ACMD_FUNC(monster) lookup: exact AegisName, then a valid id, then mobdb_searchname (full name match).</summary>
    private int FindMob(string s)
    {
        var mobs = _world.Data.Mobs;
        if (mobs.Get(s) is { } byAegis) return byAegis.Id;
        if (int.TryParse(s, out var id) && id > 0 && mobs.Get(id) is { IsClone: false }) return id; // mobdb_checkid: not a clone
        return SearchMobName(s);
    }

    /// <summary>
    /// mobdb_searchname_ (mob.cpp:293-301) with full_cmp: mob_db is walked in its unordered_map order (MobDb.HashOrder;
    /// ro_server walked by id before live batch 27, so "poring" gave 1002 where rathena gives 1973).
    /// </summary>
    private int SearchMobName(string s)
    {
        foreach (var m in _world.Data.Mobs.HashOrder)
        {
            if (m.IsClone) continue; // mobdb_checkid
            if (string.Equals(m.AegisName, s, StringComparison.OrdinalIgnoreCase)) return m.Id;
            // monsters with no exp and no spawn point count as slaves and are skipped
            if (m.BaseExp == 0 && m.JobExp == 0 && !_world.Data.Spawns.Any(sp => sp.MobId == m.Id)) continue;
            if (string.Equals(m.Name, s, StringComparison.OrdinalIgnoreCase) || string.Equals(m.JapaneseName, s, StringComparison.OrdinalIgnoreCase)) return m.Id;
        }
        return 0;
    }

    // Ported from rathena src/map/mob.cpp:640-727 (mob_once_spawn_sub, mob_once_spawn) (commit 1c33058), GPL-3.0
    ApiResult<IReadOnlyList<int>> IMonsterApi.Spawn(CallContext ctx, MonsterSpawn spawn)
    {
        if (Denied(ctx, "Monster.Spawn")) return ResultCode.NotPermitted;
        if (spawn.Amount < 1 || spawn.Range < 0) return ResultCode.InvalidArgument;
        // A negative class is a random monster of a group, -1 - MOBG_* (the Dead Branch): mob_once_spawn, mob.cpp:691
        var group = int.TryParse(spawn.Monster, out var cls) && cls < 0 ? -cls - 1 : -1;
        var mobId = group >= 0 ? 0 : FindMob(spawn.Monster);
        if (mobId == 0 && group < 0) return ResultCode.NotFound;
        if (!_world.HasMap(spawn.Map)) return ResultCode.NotFound;
        var near = spawn.X < 0 || spawn.Y < 0;
        var subject = Subject(ctx);
        if (near && subject is null) return ResultCode.NoSubject;
        var map = _world.Map(spawn.Map)!;
        var data = _world.Data;
        var fixedMob = data.Mobs.Get(mobId);
        if (!map.Actor.IsCurrent && !MayWait(map))
        {
            // From another map's actor (a player's script spawning on another map): no cross-actor wait (review I1, perf48).
            // The ids are taken now and the spawn is posted, as Battleground.SpawnMonster does; setunitdata and the like
            // on them meanwhile go behind the spawn (_pendingSpawns). Deviation: an id whose spawn then fails stays unused.
            var ids = Enumerable.Range(0, spawn.Amount).Select(_ => _world.NewUnitId()).ToList();
            foreach (var id in ids) _pendingSpawns[id] = map;
            var next = 0;
            map.Actor.Post(() =>
            {
                Make(() => ids[next++]);
                foreach (var id in ids) _pendingSpawns.TryRemove(id, out _);
            });
            return ApiResult<IReadOnlyList<int>>.Success(ids);
        }
        var spawned = RunOn(map, () => Make(_world.NewUnitId));
        return ApiResult<IReadOnlyList<int>>.Success(spawned);

        List<int> Make(Func<int> nextId)
        {
            var bc = data.Battle;
            var ids = new List<int>();
            var area = spawn.X1 >= 0 && spawn.Y1 >= 0;
            int ax0 = Math.Min(spawn.X, spawn.X1), ax1 = Math.Max(spawn.X, spawn.X1), ay0 = Math.Min(spawn.Y, spawn.Y1), ay1 = Math.Max(spawn.Y, spawn.Y1);
            int lx = -1, ly = -1;
            for (var i = 0; i < spawn.Amount; i++)
            {
                int x = spawn.X, y = spawn.Y;
                var mob = fixedMob ?? data.Mobs.Get(data.MobSummon.RandomId(group,
                    bc.Get("random_monster_checklv", 0) != 0 ? Data.MobSummonDb.Rmf.DbRate | Data.MobSummonDb.Rmf.CheckMobLv : Data.MobSummonDb.Rmf.DbRate,
                    subject?.Character.BaseLevel ?? 255, map.Random));
                if (mob is null) continue;
                if (area)
                {
                    // mob_once_spawn_area (mob.cpp:732-782): a random passable cell of the rectangle, else the last good one
                    var max = Math.Min((ay1 - ay0 + 1) * (ax1 - ax0 + 1) * 3, 1000);
                    var j = 0;
                    do
                    {
                        x = map.Random.Next(ax1 - ax0 + 1) + ax0;
                        y = map.Random.Next(ay1 - ay0 + 1) + ay0;
                        j++;
                    } while (!map.Cells.Walkable(x, y) && j < max);
                    if (j == max)
                    {
                        if (lx == -1 && ly == -1) break; // total failure
                        (x, y) = (lx, ly);
                    }
                    (lx, ly) = (x, y);
                }
                if (near)
                {
                    (x, y) = subject!.Map == map ? (subject.X, subject.Y) : (0, 0);
                    if (x != 0) Spawner.SearchFreeCell(map, ref x, ref y, 1, 1, 0, 50, bc);
                }
                else if (spawn.Range > 0) Spawner.SearchFreeCell(map, ref x, ref y, spawn.Range, spawn.Range, 0, 50, bc);
                // if none found, pick a random position on the map
                if (x <= 0 || x >= map.Cells.Width || y <= 0 || y >= map.Cells.Height)
                    Spawner.SearchFreeCell(map, ref x, ref y, -1, -1, 1, 50, bc);
                var name = spawn.Name ?? (bc.Get("override_mob_names", 0) == 1 ? "--en--" : "--ja--");
                var md = new Mob(nextId(), mob, null, Spawner.ParseName(name, mob), 0, x, y)
                {
                    HpBars = bc.Get("monster_hp_bars_info", 1) != 0,
                    NpcEvent = spawn.Event ?? "", // mob_once_spawn_sub: safestrncpy(data.eventname, event)
                    // data.state.size = size; mob_spawn_dataset: if (data->state.size) md->special_state.size (mob.cpp:482-483, 644)
                    SpecialSize = spawn.Size is Mob.SizeSmall or Mob.SizeBig ? spawn.Size : 0,
                };
                _world.Guilds.EmperiumSpawned(map, md); // mob.cpp:697-716
                if (Spawner.Spawn(map, md) != 0) continue;
                ids.Add(md.Id);
                if (group >= 0 && bc.Get("dead_branch_active", 1) != 0) // mob.cpp:720-723: what a branch calls attacks whoever is near
                    StatusChange.ScStart4(map, null, md, MobSkills.ScModeChange, 100, 1, 0,
                        (int)(Data.MobMode.Aggressive | Data.MobMode.CanAttack | Data.MobMode.CanMove | Data.MobMode.Angry), 0, 60_000);
            }
            return ids;
        }
    }

    // Ported from rathena src/map/mob.cpp:4585-4792 (mob_clone_spawn) and script.cpp:11544-11592 (BUILDIN_FUNC(clone)) (commit 1c33058), GPL-3.0
    ApiResult<int> IMonsterApi.Clone(CallContext ctx, MonsterClone spec)
    {
        if (Denied(ctx, "Monster.Clone")) return ResultCode.NotPermitted;
        if (!_world.HasMap(spec.Map)) return ResultCode.NotFound;
        if (_world.OnlineByChar(spec.CharId) is not { } sd) return ResultCode.NotFound;
        var masterSd = spec.MasterCharId != 0 ? _world.OnlineByChar(spec.MasterCharId) : null;
        var masterId = masterSd?.Id ?? 0; // map_charid2sd(master_id)->id
        var map = _world.Map(spec.Map)!;
        // status_calc_mob reads the master through map_id2bl, on any map: take its speed and mode on its own actor
        MobSummons.MasterStatus? master = masterSd is null || masterSd.Map == map ? null : OnMapSync(masterSd, () => MobSummons.MasterOf(masterSd));
        var data = _world.Data;
        var built = OnMapSync(sd, () => sd.Map is { } sdMap
            ? (MobClones.Build(sdMap, sd, data, masterId, spec.Mode, spec.Flag), sdMap)
            : ((Data.MobData?)null, (MapInstance?)null));
        if (built.Item1 is not { } db) return ResultCode.Unavailable;
        var sdMapOf = built.Item2;
        if (!map.Actor.IsCurrent && !MayWait(map))
        {
            // From another map's actor (a player's script cloning onto another map): no cross-actor wait (review I1, gm49),
            // as Spawn above. The id is taken now and the spawn posted; setunitdata on it meanwhile goes behind the spawn
            // (_pendingSpawns). Deviation: rAthena returns 0 when the spawn fails; here the id is then unused.
            var id = _world.NewUnitId();
            _pendingSpawns[id] = map;
            map.Actor.Post(() =>
            {
                MobClones.Spawn(map, db, spec.X, spec.Y, null, spec.Event ?? "", masterId, spec.Flag, Math.Max(0, spec.DurationMs), id, master);
                _pendingSpawns.TryRemove(id, out _);
            });
            return ApiResult<int>.Success(id);
        }
        var md = RunOn(map, () => MobClones.Spawn(map, db, spec.X, spec.Y, sdMapOf == map ? sd : null, spec.Event ?? "", masterId,
            spec.Flag, Math.Max(0, spec.DurationMs), _world.NewUnitId(), master));
        return md is null ? ResultCode.Unavailable : ApiResult<int>.Success(md.Id);
    }

    // Ported from rathena src/map/mob.cpp:3931-3949 (mob_countslave) (commit 1c33058), GPL-3.0
    ApiResult<int> IMonsterApi.CountSlaves(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Monster.CountSlaves")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } sd) return ResultCode.NotFound;
        return ApiResult<int>.Success(OnMapSync(sd, () => sd.Map?.Units.OfType<Mob>().Count(m => m.MasterId == sd.Id) ?? 0));
    }

    // Ported from rathena src/map/atcommand.cpp:2422-2462 (atkillmonster_sub, ACMD_FUNC(killmonster)) (commit 1c33058), GPL-3.0
    ApiResult<int> IMonsterApi.KillAll(CallContext ctx, string mapName, bool drops)
    {
        if (Denied(ctx, "Monster.KillAll")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        var map = _world.Map(mapName)!;
        return ApiResult<int>.Success(RunOn(map, () =>
        {
            // map_foreachinmap takes the list first; atkillmonster_sub leaves castle guardians alone
            var list = map.Units.OfType<Mob>().Where(m => !m.IsDead && m.Hp > 0 && m.Guardian is null).ToList();
            // status_zap (rewards) for @killmonster, status_kill (mob_dead type 3) for @killmonster2
            KillInTurn(map, list, 0, md => Combat.StatusDamage(map, null, md, md.Hp, 0, drops ? 0 : 3));
            return list.Count;
        }));
    }

    /// <summary>
    /// The kill loop of map_foreachinmap (map.cpp:1601-1641) on the map's queue. rathena runs a killed monster's event
    /// label inside mob_dead (mob.cpp:3592-3609, npc_event_do runs the script at once), so each event sees the monsters
    /// the loop has not reached yet. Here a label without a player goes to the NPC event actor (PRD §6.2 P3); after
    /// such a kill the rest of the list waits until the NPC actor has run that event, then goes on on the map queue.
    /// A monster that died or left the map meanwhile is skipped (the bl->prev check).
    /// </summary>
    internal void KillInTurn(MapInstance map, List<Mob> list, int from, Action<Mob> kill)
    {
        for (var i = from; i < list.Count; i++)
        {
            var md = list[i];
            if (md.IsDead || md.Hp <= 0 || md.Map != map) continue;
            var before = map.MonsterEventsWithoutPlayer;
            kill(md);
            if (map.MonsterEventsWithoutPlayer != before && i + 1 < list.Count && _world.AfterNpcEvents is { } after)
            {
                var next = i + 1;
                after(() => map.Actor.Post(() => KillInTurn(map, list, next, kill)));
                return;
            }
        }
    }

    ApiResult<IReadOnlyList<MonsterInfo>> IMonsterApi.List(CallContext ctx, string mapName)
    {
        if (Denied(ctx, "Monster.List")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        var map = Loaded(mapName);
        if (map is null) return ApiResult<IReadOnlyList<MonsterInfo>>.Success([]);
        var list = RunOn(map, () => map.Units.OfType<Mob>().Where(m => !m.IsDead).OrderBy(m => m.Id)
            .Select(m => new MonsterInfo(m.Id, m.Data.Id, m.Name, map.Name, m.X, m.Y, m.Hp, m.MaxHp, m.Level, m.Spawn is null)).ToList());
        return ApiResult<IReadOnlyList<MonsterInfo>>.Success(list);
    }

    // Ported from rathena src/map/atcommand.cpp:8241-8296 ACMD_FUNC(showmobs) (commit 1c33058), GPL-3.0. Since 0.39.
    // mapit_geteachmob walks rAthena's id_db; ro_server marks the monsters in unit id order. A dead monster here is one
    // waiting for its respawn (spawn_timer) or being removed.
    ApiResult<int> IMonsterApi.ShowOnMinimap(CallContext ctx, int mobId)
    {
        if (Denied(ctx, "Monster.ShowOnMinimap")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            if (p.Map is not { } map) return ApiResult<int>.Success(0);
            var number = 0;
            foreach (var md in map.Units.OfType<Mob>().OrderBy(m => m.Id).ToList())
            {
                if (mobId != -1 && md.Data.Id != mobId) continue;
                if (md.SpecialAi != MobAiType.None || md.MasterId != 0) continue; // hide slaves and player summoned mobs
                if (md.IsDead) continue; // hide mobs waiting for respawn
                ++number;
                p.Send(ScriptUnits.ViewPointPacket(1, 0, md.X, md.Y, number, 0xFFFFFF)); // clif_viewpoint(*sd, 1, 0, x, y, number, 0xFFFFFF)
            }
            return ApiResult<int>.Success(number);
        });
    }

    /// <summary>Apply for a count: -1 when the job was posted and its count is not known yet.</summary>
    private static int ApplyCount(MapInstance map, Func<int> job)
    {
        if (map.Actor.IsCurrent) return job();
        if (MapActor.InAnyActor)
        {
            map.Actor.Post(() => job());
            return -1;
        }
        return map.Actor.Ask(job).GetAwaiter().GetResult();
    }

    // ---------------------------------------------------------------- Monster

    ApiResult<int> IMonsterApi.KillScripted(CallContext ctx, string mapName, string? eventLabel, bool runEvents)
    {
        if (Denied(ctx, "Monster.KillScripted")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (Loaded(mapName) is not { } map) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(ApplyCount(map, () =>
        {
            bool Hit(Mob md) => eventLabel is null ? md.Spawn is null : string.Equals(eventLabel, md.NpcEvent, StringComparison.Ordinal);
            var list = map.Units.OfType<Mob>().Where(m => !m.IsDead && m.Hp > 0 && Hit(m)).ToList();
            KillInTurn(map, list, 0, md =>
            {
                if (!runEvents) md.NpcKillMonster = true; // buildin_killmonster_sub_strip
                Combat.StatusDamage(map, null, md, md.Hp, 0, 3); // status_kill
                md.NpcKillMonster = false;
            });
            return list.Count;
        }));
    }

    ApiResult<int> IMonsterApi.KillEverything(CallContext ctx, string mapName, bool runEvents)
    {
        if (Denied(ctx, "Monster.KillEverything")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (Loaded(mapName) is not { } map) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(ApplyCount(map, () =>
        {
            var list = map.Units.OfType<Mob>().Where(m => !m.IsDead && m.Hp > 0).ToList();
            KillInTurn(map, list, 0, md =>
            {
                if (!runEvents) md.NpcEvent = ""; // buildin_killmonsterall_sub_strip
                Combat.StatusDamage(map, null, md, md.Hp, 0, 3);
            });
            return list.Count;
        }));
    }

    ApiResult<int> IMonsterApi.CountByEvent(CallContext ctx, string mapName, string eventLabel)
    {
        if (Denied(ctx, "Monster.CountByEvent")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (Loaded(mapName) is not { } map) return ApiResult<int>.Success(0);
        var all = eventLabel.Equals("all", StringComparison.OrdinalIgnoreCase);
        return ApiResult<int>.Success(RunOn(map, () => map.Units.OfType<Mob>().Count(md =>
            !md.IsDead && md.Hp > 0 && (all || string.Equals(md.NpcEvent, eventLabel, StringComparison.Ordinal)))));
    }

    ApiResult<MonsterTemplate> IMonsterApi.Template(CallContext ctx, int mobId, string? aegisName)
    {
        if (Denied(ctx, "Monster.Template")) return ResultCode.NotPermitted;
        // mobdb_search_aegisname (strcmpi) for a string, mob_db.find for a number
        var m = aegisName is not null ? _world.Data.Mobs.Get(aegisName) : _world.Data.Mobs.Get(mobId) is { IsClone: false } byId ? byId : null; // !mob_is_clone
        if (m is null) return ResultCode.NotFound;
        var s = m.Status;
        return ApiResult<MonsterTemplate>.Success(new MonsterTemplate(m.Id, m.JapaneseName, m.Level, s.MaxHp, s.MaxSp,
            m.BaseExp, m.JobExp, s.Rhw.Atk, s.Rhw.Atk2, s.Def, s.Mdef, s.Res, s.Mres, s.Str, s.Agi, s.Vit, s.Int, s.Dex, s.Luk,
            s.Speed, s.Rhw.Range, m.ViewRange, m.ChaseRange, s.Size, m.Race, m.Element, m.ElementLevel, (int)m.Mode, m.MvpExp));
    }

    ValueTask<ApiResult<int>> IMonsterApi.CountByEventAsync(CallContext ctx, string mapName, string eventLabel)
    {
        if (Denied(ctx, "Monster.CountByEvent")) return new(ResultCode.NotPermitted);
        if (!_world.HasMap(mapName)) return new(ResultCode.NotFound);
        if (Loaded(mapName) is not { } map) return new(ApiResult<int>.Success(0));
        var all = eventLabel.Equals("all", StringComparison.OrdinalIgnoreCase);
        return Succeed(OnMapAsync(map, () => map.Units.OfType<Mob>().Count(md =>
            !md.IsDead && md.Hp > 0 && (all || string.Equals(md.NpcEvent, eventLabel, StringComparison.Ordinal)))));
    }
}
