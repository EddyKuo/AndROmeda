// The World service of the Game API (IWorldApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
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
// From GameApiImpl.Async.cs:
// Game API reads that run on another map's queue without blocking the caller (PRD §5.12). The job runs on the
// map's actor (MapActor.Request); the caller gets a ValueTask and continues on its own queue when the answer comes
// (scripts: NpcCommand.Wait). Same answers as the blocking members; those stay for callers outside any actor.
// Ported from rathena src/map/script.cpp (commit 1c33058), GPL-3.0: buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
// 14369-14405, buildin_getareausers_sub / BUILDIN_FUNC(getareausers) 12160-12188, BUILDIN_FUNC(getunitdata)
// 19065-19397 (through ScriptUnits.MobData / NpcData).
//
// From GameApiImpl.Woe.cs:
// Game API for the siege scripts: guardians, maprespawnguildid, getguildalliance, mapwarp and jobcanentermap.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:13840-13893 buildin_maprespawnguildid_sub_pc / _sub_mob / BUILDIN_FUNC(maprespawnguildid),
//    14311-14360 BUILDIN_FUNC(mapwarp), 14597-14631 BUILDIN_FUNC(guardian), 14681-14715 BUILDIN_FUNC(guardianinfo),
//    25007-25036 BUILDIN_FUNC(jobcanentermap), 25048-25090 BUILDIN_FUNC(getguildalliance)
//  - src/map/pc.cpp:15455-15484 pc_job_can_entermap; src/map/map.cpp:4872-4890 (MF_RESTRICTED zone bits)
// Clones are killed only with guild_maprespawn_clones (script.cpp:13861).
//
// From GameApiImpl.M2.cs:
// M2 write operations of the Player group, and the Monster and World groups
// (PRD §5.4, §7 M2-4, M2-6, M2-7). The game rules live in Status/PlayerCommands.cs
// and Battle/Combat.cs; this file checks the caller, finds the subject and runs the
// rule on the right map queue (P3).
//
// From GameApiImpl.ScriptReads.cs:
// Database reads for script commands: getmonsterinfo's mob_db entry and battle_config values (basicskillcheck).
// Ported from rathena src/map/script.cpp:18711-18768 (BUILDIN_FUNC(getmonsterinfo)) and src/map/battle.cpp
// (battle_get_value) (commit 1c33058), GPL-3.0.
//
// From GameApiImpl.Units2.cs:
// Game API: the second part of the Unit group (status changes on any unit, sounds, the minimap, warps of parties,
// guilds and areas, NPC display and walking). The rules are in Units/ScriptUnits.Actions.cs; this file checks the
// caller, finds the unit and runs the rule on the unit's map queue (P3).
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

internal sealed partial class WorldApiService : ApiServiceBase, IWorldApi
{
    internal WorldApiService(GameApiFacade api) : base(api) { }

    /// <summary>MF_MAX of enum e_mapflag (src/map/map.hpp:612-698); flag numbers come from script constants.</summary>
    private const int MapFlagMax = 81;

    // ---------------------------------------------------------------- World

    ApiResult<int> IWorldApi.UsersInArea(CallContext ctx, string mapName, int x0, int y0, int x1, int y1)
    {
        if (Denied(ctx, "World.UsersInArea")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (Loaded(mapName) is not { } map) return ApiResult<int>.Success(0);
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        return ApiResult<int>.Success(RunOn(map, () => map.Players.Count(p => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1)));
    }

    ApiResult IWorldApi.SetMapFlag(CallContext ctx, string mapName, int flag, int value)
    {
        if (Denied(ctx, "World.SetMapFlag")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (flag < 0 || flag >= MapFlagMax) return ResultCode.InvalidArgument;
        var name = GameWorld.MapName(mapName).ToLowerInvariant();
        void Put(int f, int v) { if (v == 0 && f is not (MfJexp or MfBexp)) _mapFlags.TryRemove((name, f), out _); else _mapFlags[(name, f)] = v; }
        int Read(int f) => _mapFlags.TryGetValue((name, f), out var v) ? v : f is MfJexp or MfBexp ? 100 : 0;
        // map_setmapflag_sub (map.cpp:4830-4962, commit 1c33058, GPL-3.0): the composite flags set their parts and are
        // not stored themselves; bexp / jexp and nobaseexp / nojobexp clear each other. Live batch 22 (@mapflag listing).
        switch (flag)
        {
            case MfNoLoot: Put(MfNoMobLoot, value != 0 ? 1 : 0); Put(MfNoMvpLoot, value != 0 ? 1 : 0); break;
            case MfNoPenalty: Put(MfNoExpPenalty, value != 0 ? 1 : 0); Put(MfNoZenyPenalty, value != 0 ? 1 : 0); break;
            case MfNoExp: Put(MfNoBaseExp, value != 0 ? 1 : 0); Put(MfNoJobExp, value != 0 ? 1 : 0); break;
            case MfNoBaseExp or MfNoJobExp:
                if (value != 0 && Read(flag == MfNoBaseExp ? MfBexp : MfJexp) != 100) Put(flag == MfNoBaseExp ? MfBexp : MfJexp, 0);
                Put(flag, value);
                break;
            case MfBexp or MfJexp:
                if (value != 0) Put(flag == MfBexp ? MfNoBaseExp : MfNoJobExp, 0);
                Put(flag, value);
                break;
            default: Put(flag, value); break;
        }
        if (flag == MapFlags.SkillDamage && value == 0) // map_setmapflag_sub (map.cpp:4963-4965): damage_adjust = {}, skill_damage.clear()
            SkillDamageAdjust.ParseMapflag(_world.MapFlags, _world.Data.Skills, mapName, "", false);
        Battle.Pvp.FlagChanged(_world, mapName, flag, value != 0); // map_setmapflag_sub side effects: map property, PvP ranking, exclusive flags
        return ApiResult.Success;
    }

    ApiResult<int> IWorldApi.GetMapFlag(CallContext ctx, string mapName, int flag)
    {
        if (Denied(ctx, "World.GetMapFlag")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (flag < 0 || flag >= MapFlagMax) return ResultCode.InvalidArgument;
        var name = GameWorld.MapName(mapName).ToLowerInvariant();
        int Read(int f) => _mapFlags.TryGetValue((name, f), out var v) ? v : f is MfJexp or MfBexp ? 100 : 0;
        // map_getmapflag_sub (map.cpp:4696-4721); bexp / jexp start at 100 on every map (map_flags_init, map.cpp:3773-3779)
        return ApiResult<int>.Success(flag switch
        {
            MfNoLoot => Read(MfNoMobLoot) != 0 && Read(MfNoMvpLoot) != 0 ? 1 : 0,
            MfNoPenalty => Read(MfNoExpPenalty) != 0 && Read(MfNoZenyPenalty) != 0 ? 1 : 0,
            MfNoExp => Read(MfNoBaseExp) != 0 && Read(MfNoJobExp) != 0 ? 1 : 0,
            _ => Read(flag),
        });
    }

    // e_mapflag numbers (map.hpp:614-698) of the flags map_setmapflag_sub / map_getmapflag_sub treat specially
    private const int MfNoPenalty = 4, MfNoZenyPenalty = 5, MfNoBaseExp = 29, MfNoJobExp = 30, MfNoMobLoot = 31, MfNoMvpLoot = 32,
        MfJexp = 39, MfBexp = 40, MfNoExpPenalty = 44, MfNoLoot = 65, MfNoExp = 66;

    ApiResult<int> IWorldApi.GetSkillDamageMapFlag(CallContext ctx, string mapName, int type)
    {
        if (Denied(ctx, "World.GetSkillDamageMapFlag")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        // map_getmapflag_sub MF_SKILL_DAMAGE (map.cpp:4705-4718)
        var all = _world.MapFlags.SkillDamageAll.GetValueOrDefault(GameWorld.MapName(mapName).ToLowerInvariant());
        return ApiResult<int>.Success(type switch
        {
            >= 0 and < Data.SkillDamageEntry.Types => all?.Rate[type] ?? 0, // SKILLDMG_PC .. SKILLDMG_OTHER
            Data.SkillDamageEntry.Types + 1 => all?.Caster ?? 0, // SKILLDMG_CASTER
            _ => _world.MapFlags.Get(mapName, MapFlags.SkillDamage),
        });
    }

    // Ported from rathena src/map/atcommand.cpp:4674-4964 ACMD_FUNC(mapinfo) (commit 1c33058), GPL-3.0: the counts of
    // 4709-4721 (mapit_getallusers, pl_sd->mapindex == m_index), mapdata->skill_damage of 4762-4774, mapdata->save of
    // 4830-4842 and the lists of 4918-4960. The flags themselves are World.GetMapFlag. Since 0.43 (local batch 31).
    ValueTask<ApiResult<MapReport>> IWorldApi.MapReportAsync(CallContext ctx, string mapName)
    {
        if (Denied(ctx, "World.MapReport")) return new(ResultCode.NotPermitted);
        if (!_world.HasMap(mapName)) return new(ResultCode.NotFound);
        var name = GameWorld.MapName(mapName);
        var key = name.ToLowerInvariant();
        var flags = _world.MapFlags;
        var damage = flags.SkillDamageBySkill
            .Where(e => e.Key.Map == key)
            .OrderBy(e => e.Key.SkillId) // an unordered_map in rathena: any order
            .Select(e => new MapReportSkillDamage(_world.Data.Skills.Get(e.Key.SkillId)?.Name ?? "", e.Value.Rate[0], e.Value.Rate[1],
                e.Value.Rate[2], e.Value.Rate[3], e.Value.Caster))
            .ToList();
        var (saveMap, saveX, saveY) = flags.NoSavePoints.TryGetValue(key, out var save) ? (save.Map, save.X, save.Y) : ((string?)null, 0, 0);
        if (Loaded(mapName) is not { } map)
        {
            // not loaded here (rathena loads every map): nobody is on it, the NPCs are the registry's
            var npcs = _world.Npcs.Layout(name).Select(ReportNpc).ToList(); // map_data.npc[] (map_addnpc, npc_remove_map)
            return new(ApiResult<MapReport>.Success(new MapReport(name, 0, npcs.Count, 0, 0, damage, saveMap, saveX, saveY, [], npcs, [])));
        }
        return Succeed(OnMapAsync(map, () =>
        {
            int chats = 0, vends = 0;
            var players = new List<MapReportPlayer>();
            var rooms = new List<MapReportChat>();
            foreach (var pl in _world.Online)
            {
                if ((pl.Map ?? pl.PendingMap) != map) continue; // pl_sd->mapindex == m_index
                var cd = ReferenceEquals(pl.Map, map) ? Social.ChatRooms.Of(pl) : null;
                var owns = cd is { NpcOwner: null } && cd.Members.Count > 0 && cd.Owner == pl;
                if (Items.VendingState.Of(pl).Open) vends++;
                else if (owns) chats++;
                players.Add(new MapReportPlayer(pl.Character.Name, Items.Autotrade.IsOn(pl) ? 0 : pl.AccountId, pl.X, pl.Y));
                if (owns)
                    rooms.Add(new MapReportChat(System.Text.Encoding.Latin1.GetString(cd!.Title), pl.Character.Name, cd.X, cd.Y,
                        cd.UserCount, cd.Limit, System.Text.Encoding.Latin1.GetString(cd.Password), cd.Public));
            }
            var npcs = map.Npcs.Select(ReportNpc).ToList();
            return new MapReport(name, map.Players.Count(), npcs.Count, chats, vends, damage, saveMap, saveX, saveY, players, npcs, rooms);
        }));
    }

    private static MapReportNpc ReportNpc(NpcUnit nd) =>
        new(System.Text.Encoding.Latin1.GetString(nd.Name), nd.ExName, (int)nd.Dir, nd.Class, nd.X, nd.Y);

    ValueTask<ApiResult<int>> IWorldApi.UsersInAreaAsync(CallContext ctx, string mapName, int x0, int y0, int x1, int y1)
    {
        if (Denied(ctx, "World.UsersInArea")) return new(ResultCode.NotPermitted);
        if (!_world.HasMap(mapName)) return new(ResultCode.NotFound);
        if (Loaded(mapName) is not { } map) return new(ApiResult<int>.Success(0));
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        return Succeed(OnMapAsync(map, () => map.Players.Count(p => p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1)));
    }

    ApiResult<bool> IWorldApi.JobCanEnterMap(CallContext ctx, string map, int jobId, int groupLevel)
    {
        if (Denied(ctx, "World.JobCanEnterMap")) return ResultCode.NotPermitted;
        if (!_world.HasMap(map)) return ResultCode.NotFound;
        return ApiResult<bool>.Success(JobCanEnterMap(_world, map, jobId, groupLevel));
    }

    /// <summary>pc_job_can_entermap.</summary>
    public static bool JobCanEnterMap(GameWorld world, string map, int jobId, int groupLevel)
    {
        if (world.Data.Jobs.Get(jobId) is null) return false; // pcdb_checkid
        var (zone, groupLv) = world.Data.NoEnterMap.Get(jobId);
        if (zone == 0 || groupLevel > groupLv) return true;
        var f = world.MapFlags;
        // MF_RESTRICTED keeps the zone number; mapdata->zone holds it as (1 << (zone + 1)) << 3
        var restricted = f.Get(map, MapFlags.Restricted);
        var mapZone = restricted > 0 && restricted < 27 ? (1 << (restricted + 1)) << 3 : 0;
        if (((zone & 1) != 0 && !WoeBattle.FlagVs2(world, map)) // Normal
            || ((zone & 2) != 0 && f.On(map, MapFlags.Pvp)) // PVP
            || ((zone & 4) != 0 && WoeBattle.FlagGvg2NoTe(world, map)) // GVG
            || ((zone & 8) != 0 && f.On(map, MapFlags.Battleground)) // Battleground
            || ((zone & 16) != 0 && WoeBattle.FlagGvg2Te(world, map)) // WOE:TE
            || ((zone & mapZone) != 0 && restricted != 0)) // Zone restriction
            return false;
        return true;
    }

    // ---- World ----

    ApiResult<MapInfo> IWorldApi.GetMap(CallContext ctx, string mapName)
    {
        if (Denied(ctx, "World.GetMap")) return ResultCode.NotPermitted;
        if (_world.Cells(mapName) is not { } cells) return ResultCode.NotFound;
        var map = Loaded(mapName);
        if (map is null) return ApiResult<MapInfo>.Success(new MapInfo(cells.Name, cells.Width, cells.Height, false, 0, 0));
        // A script on another map's actor (getmapusers "job3_arch02" from a player on job3_arch01) may not wait on this
        // map (MapActor review I1): the players are counted from the world's online list instead, as rathena reads
        // map->users; the monsters, which only this map's actor may read, are left at 0 there.
        if (MapActor.Current is { } caller && !ReferenceEquals(caller, map.Actor) && !caller.WaitsOnMaps)
            return ApiResult<MapInfo>.Success(new MapInfo(cells.Name, cells.Width, cells.Height, true,
                _world.Online.Count(p => ReferenceEquals(p.Map, map)), 0));
        var (players, mobs) = RunOn(map, () => (map.Players.Count(), map.Units.OfType<Mob>().Count(m => !m.IsDead)));
        return ApiResult<MapInfo>.Success(new MapInfo(cells.Name, cells.Width, cells.Height, true, players, mobs));
    }

    ApiResult<ServerInfo> IWorldApi.Info(CallContext ctx)
    {
        if (Denied(ctx, "World.Info")) return ResultCode.NotPermitted;
        return ApiResult<ServerInfo>.Success(new ServerInfo(ApiVersion.Current, _world.Clock.NowMs, _world.Online.Count(),
            _world.LoadedMaps.Count(), _world.Data.Items.Count, _world.Data.Mobs.Count));
    }

    async Task<ApiResult> IWorldApi.ReloadBarterDbAsync(CallContext ctx)
    {
        if (Denied(ctx, "World.ReloadBarterDb")) return ResultCode.NotPermitted;
        return await Economy.NpcBarter.ReloadAsync(_world, m => Console.Error.WriteLine(m)).ConfigureAwait(false)
            ? ApiResult.Success : ResultCode.Unavailable;
    }

    ApiResult<int> IWorldApi.BattleFlag(CallContext ctx, string name)
    {
        if (Denied(ctx, "World.BattleFlag")) return ResultCode.NotPermitted;
        var bc = _world.Data.Battle;
        return bc.Has(name) ? ApiResult<int>.Success(bc[name]) : ResultCode.NotFound;
    }

    ApiResult<long> IWorldApi.JobMapId(CallContext ctx, int job)
    {
        if (Denied(ctx, "World.JobMapId")) return ResultCode.NotPermitted;
        return ApiResult<long>.Success(_world.Data.Jobs.Get(job) is { } j ? j.MapId : -1); // default: return (uint64)-1
    }
}
