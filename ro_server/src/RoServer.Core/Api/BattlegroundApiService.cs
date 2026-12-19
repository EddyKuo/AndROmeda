// The Battleground service of the Game API (IBattlegroundApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Pvp.cs:
// Game API: duels, battlegrounds and NPC waiting rooms (GameApi/PvpBattle.cs).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/atcommand.cpp:9214-9371 (ACMD_FUNC invite / duel / leave / accept / reject: Battle/Duels.cs)
//  - src/map/script.cpp:21211-21590 (waitingroom2bg, waitingroom2bg_single, bg_create, bg_join, bg_team_setxy, bg_warp,
//    bg_monster, bg_monster_set_team, bg_leave / bg_desert, bg_destroy, bg_getareausers, bg_updatescore, bg_get_data,
//    bg_reserve, bg_unbook), 21592-21641 bg_info
//  - src/map/script.cpp:13089-13325 (waitingroom, delwaitingroom, waitingroomkick, getwaitingroomusers,
//    kickwaitingroomall, enablewaitingroomevent, disablewaitingroomevent, getwaitingroomstate, warpwaitingpc)
// Left out: bg_monster_set_team's clif_name_area (the name does not change here).
using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class BattlegroundApiService : ApiServiceBase, IBattlegroundApi
{
    internal BattlegroundApiService(GameApiFacade api) : base(api) { }

    private static BattlegroundTeamInfo TeamInfo(int x, int y, string quit, string death) => new(x, y, quit, death, "", "");

    ApiResult<int> IBattlegroundApi.Create(CallContext ctx, string map, int x, int y, string quitEvent, string deathEvent)
    {
        if (Denied(ctx, "Battleground.Create")) return ResultCode.NotPermitted;
        var index = "";
        if (map != "-" && (index = MapIndex(map)).Length == 0) return ApiResult<int>.Success(0); // Invalid Map
        return ApiResult<int>.Success(_world.Battlegrounds.Create(index, TeamInfo(x, y, quitEvent, deathEvent)));
    }

    /// <summary>bg_team_join + pc_setpos(CLR_TELEPORT) == SETPOS_OK (the warp is started; its result is not awaited).</summary>
    private bool JoinAndWarp(int bgId, Player sd, string map, int x, int y)
    {
        if (!_world.Battlegrounds.Join(bgId, sd, false)) return false;
        _ = _world.WarpNow(sd, map, x, y); // pc_setpos at once: the map change goes out before the script's next packet
        return true;
    }

    /// <summary>The target map of bg_join / waitingroom2bg_single: the given map or the team's respawn point.</summary>
    private (bool Ok, string Map, int X, int Y) BgTarget(BattlegroundTeamView team, string? map, int x, int y)
    {
        if (map is not null)
        {
            var index = MapIndex(map);
            return index.Length == 0 ? (false, "", 0, 0) : (true, index, x, y);
        }
        return (true, team.CemeteryMap, team.CemeteryX, team.CemeteryY);
    }

    ApiResult<bool> IBattlegroundApi.Join(CallContext ctx, int bgId, int charId, string? map, int x, int y)
    {
        if (Denied(ctx, "Battleground.Join")) return ResultCode.NotPermitted;
        if (_world.Battlegrounds.Team(bgId) is not { } team) return ApiResult<bool>.Success(false);
        var (ok, m, tx, ty) = BgTarget(team, map, x, y);
        if (!ok) return ApiResult<bool>.Success(false); // Invalid Map
        if (_world.OnlineByChar(charId) is not { } sd) return ResultCode.NotFound;
        if (!_world.MapFlags.On(m, MapFlags.Battleground)) return ResultCode.InvalidArgument; // requires the mapflag MF_BATTLEGROUND
        return ApiResult<bool>.Success(JoinAndWarp(bgId, sd, m, tx, ty));
    }

    ApiResult IBattlegroundApi.Leave(CallContext ctx, int charId, bool deserter)
    {
        if (Denied(ctx, "Battleground.Leave")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } sd) return ResultCode.NotFound;
        if (Battlegrounds.BgIdOf(sd) != 0) _world.Battlegrounds.Leave(sd, false, deserter);
        return ApiResult.Success;
    }

    ApiResult IBattlegroundApi.Destroy(CallContext ctx, int bgId)
    {
        if (Denied(ctx, "Battleground.Destroy")) return ResultCode.NotPermitted;
        _world.Battlegrounds.Delete(bgId);
        return ApiResult.Success;
    }

    ApiResult IBattlegroundApi.Warp(CallContext ctx, int bgId, string map, int x, int y)
    {
        if (Denied(ctx, "Battleground.Warp")) return ResultCode.NotPermitted;
        var index = MapIndex(map);
        if (index.Length == 0) return ResultCode.NotFound; // Invalid Map
        _world.Battlegrounds.Warp(bgId, index, x, y);
        return ApiResult.Success;
    }

    ApiResult IBattlegroundApi.SetRespawn(CallContext ctx, int bgId, int x, int y)
    {
        if (Denied(ctx, "Battleground.SetRespawn")) return ResultCode.NotPermitted;
        _world.Battlegrounds.SetCemeteryXy(bgId, x, y);
        return ApiResult.Success;
    }

    ApiResult<int> IBattlegroundApi.SpawnMonster(CallContext ctx, int bgId, string map, int x, int y, string name, int mobId, string eventLabel)
    {
        if (Denied(ctx, "Battleground.SpawnMonster")) return ResultCode.NotPermitted;
        if (!_world.HasMap(map) || _world.Map(map) is not { } m)
        {
            Warn($"mob_spawn_bg: Map [{map}] not found.");
            return ApiResult<int>.Success(0);
        }
        if (m.Actor.IsCurrent || !MapActor.InAnyActor)
            return ApiResult<int>.Success(RunOn(m, () => _world.Battlegrounds.SpawnMob(m, x, y, name, mobId, eventLabel, bgId, Warn)));
        // From another actor (a script on npc-events): the id is taken now and the spawn is posted (no cross-actor wait).
        // Deviation: a spawn that then finds no free cell leaves the returned id unused.
        if (mobId > 0 && _world.Data.Mobs.Get(mobId) is null) return ApiResult<int>.Success(0);
        var id = _world.NewUnitId();
        _pendingSpawns[id] = m;
        m.Actor.Post(() =>
        {
            _world.Battlegrounds.SpawnMob(m, x, y, name, mobId, eventLabel, bgId, Warn, id);
            _pendingSpawns.TryRemove(id, out _);
        });
        return ApiResult<int>.Success(id);
    }

    ApiResult IBattlegroundApi.SetMonsterTeam(CallContext ctx, int unitId, int bgId)
    {
        if (Denied(ctx, "Battleground.SetMonsterTeam")) return ResultCode.NotPermitted;
        if (unitId == 0) return ApiResult.Success;
        void SetTeam(MapInstance map)
        {
            if (map.Find(unitId) is not Mob md) return;
            Battlegrounds.SetBgId(md, bgId);
            Combat.StopAttack(map, md); // unit_stop_attack
            Combat.StopWalking(map, md, StopFlag.None); // unit_stop_walking(md, USW_NONE)
            md.TargetId = md.AttackedId = 0;
        }
        // The map of a bg_monster is known; any other unit is looked for on every map. Posted, never waited for.
        IEnumerable<MapInstance> maps = _world.Battlegrounds.MobMap(unitId) is { } known && _world.Map(known) is { } km ? [km] : _world.LoadedMaps;
        foreach (var map in maps)
        {
            if (map.Actor.IsCurrent) SetTeam(map);
            else map.Actor.Post(() => SetTeam(map));
        }
        return ApiResult.Success;
    }

    ApiResult<int> IBattlegroundApi.AreaUsers(CallContext ctx, int bgId, string map, int x0, int y0, int x1, int y1)
    {
        if (Denied(ctx, "Battleground.AreaUsers")) return ResultCode.NotPermitted;
        if (!_world.Battlegrounds.Exists(bgId) || !_world.HasMap(map)) return ApiResult<int>.Success(0);
        return ApiResult<int>.Success(_world.Battlegrounds.AreaUsers(bgId, GameWorld.MapName(map), x0, y0, x1, y1));
    }

    ApiResult IBattlegroundApi.UpdateScore(CallContext ctx, string map, int lion, int eagle)
    {
        if (Denied(ctx, "Battleground.UpdateScore")) return ResultCode.NotPermitted;
        if (!_world.HasMap(map)) return ResultCode.NotFound;
        _world.Battlegrounds.UpdateScore(map, lion, eagle);
        return ApiResult.Success;
    }

    ApiResult<IReadOnlyList<int>> IBattlegroundApi.Members(CallContext ctx, int bgId)
    {
        if (Denied(ctx, "Battleground.Members")) return ResultCode.NotPermitted;
        if (!_world.Battlegrounds.Exists(bgId)) return ResultCode.NotFound;
        return ApiResult<IReadOnlyList<int>>.Success(_world.Battlegrounds.MemberIds(bgId));
    }

    ApiResult<bool> IBattlegroundApi.Reserve(CallContext ctx, string map, bool reserve, bool ended)
    {
        if (Denied(ctx, "Battleground.Reserve")) return ResultCode.NotPermitted;
        return ApiResult<bool>.Success(_world.Battlegrounds.Reservation(map, reserve, ended));
    }

    ApiResult<BattlegroundInfo> IBattlegroundApi.Info(CallContext ctx, string name)
    {
        if (Denied(ctx, "Battleground.Info")) return ResultCode.NotPermitted;
        if (_world.Data.Battlegrounds.ByName(name) is not { } bg) return ResultCode.NotFound;
        return ApiResult<BattlegroundInfo>.Success(new(bg.Id, bg.Name, bg.RequiredPlayers, bg.MaxPlayers, bg.MinLevel, bg.MaxLevel,
            bg.Maps.Select(m => m.Map).ToList(), bg.DeserterTime));
    }

    ApiResult<int> IBattlegroundApi.TeamOf(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Battleground.TeamOf")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<int>.Success(Battlegrounds.BgIdOf(p));
    }

    ApiResult<WaitingRoomTeam> IBattlegroundApi.FromWaitingRoom(CallContext ctx, int npcId, string map, int x, int y, string quitEvent, string deathEvent)
    {
        if (Denied(ctx, "Battleground.FromWaitingRoom")) return ResultCode.NotPermitted;
        var none = ApiResult<WaitingRoomTeam>.Success(new(0, []));
        if (NpcAndMap(npcId) is not var (nd, m)) return none;
        if (ChatRooms.OfNpc(m, nd)?.UsersSnapshot() is not { } users) return none; // no cross-actor wait: read under the room's lock
        var index = "";
        if (map != "-" && (index = MapIndex(map)).Length == 0) return none; // Invalid Map
        var bgId = _world.Battlegrounds.Create(index, TeamInfo(x, y, quitEvent, deathEvent));
        if (bgId == 0) return none; // Creation failed
        var joined = new List<int>();
        foreach (var sd in users) // Only add those who are in the chat room
            if (_world.Battlegrounds.Join(bgId, sd, false)) joined.Add(sd.Id);
        return ApiResult<WaitingRoomTeam>.Success(new(bgId, joined));
    }

    ApiResult<bool> IBattlegroundApi.JoinFirstWaiting(CallContext ctx, int bgId, int npcId, string? map, int x, int y)
    {
        if (Denied(ctx, "Battleground.JoinFirstWaiting")) return ResultCode.NotPermitted;
        if (_world.Battlegrounds.Team(bgId) is not { } team) return ApiResult<bool>.Success(false);
        var (ok, tm, tx, ty) = BgTarget(team, map, x, y);
        if (!ok) return ApiResult<bool>.Success(false); // Invalid Map
        if (!_world.MapFlags.On(tm, MapFlags.Battleground)) return ResultCode.InvalidArgument;
        if (NpcAndMap(npcId) is not var (nd, m)) return ApiResult<bool>.Success(false);
        if (ChatRooms.OfNpc(m, nd)?.UsersSnapshot() is not [var first, ..]) return ApiResult<bool>.Success(false);
        return ApiResult<bool>.Success(JoinAndWarp(bgId, first, tm, tx, ty));
    }
}
