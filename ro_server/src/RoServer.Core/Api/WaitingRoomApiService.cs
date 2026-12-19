// The WaitingRoom service of the Game API (IWaitingRoomApi), composed by GameApiFacade. Split out of the GameApiImpl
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

internal sealed partial class WaitingRoomApiService : ApiServiceBase, IWaitingRoomApi
{
    internal WaitingRoomApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Waiting rooms

    // Scripts call these from the npc-events actor, so nothing here waits for a map actor (review I1): reads take the
    // room's lock, and changes go through Apply (inline on the room's map, posted from another actor, else waited for).

    /// <summary>The NPC's room and its map; null when the NPC or its room is missing.</summary>
    private (Npc Nd, MapInstance Map, ChatRoom Room)? RoomOf(int npcId) =>
        NpcAndMap(npcId) is var (nd, m) && ChatRooms.OfNpc(m, nd) is { } cd ? (nd, m, cd) : null;

    /// <summary>Runs job on the room's map queue (see Apply); NotFound when the NPC or its room is missing.</summary>
    private ApiResult OnRoom(int npcId, Action<MapInstance, Npc, ChatRoom> job)
    {
        if (RoomOf(npcId) is not var (nd, m, cd)) return ResultCode.NotFound;
        return Apply(m, () =>
        {
            if (ChatRooms.OfNpc(nd) == cd) job(m, nd, cd); // still the NPC's room when the job runs
            return ApiResult.Success;
        });
    }

    ApiResult IWaitingRoomApi.Create(CallContext ctx, int npcId, byte[] title, int limit, string eventLabel, int trigger, int zeny, int minLevel, int maxLevel)
    {
        if (Denied(ctx, "WaitingRoom.Create")) return ResultCode.NotPermitted;
        if (NpcAndMap(npcId) is not var (nd, m)) return ResultCode.NotFound;
        var error = ChatRooms.NewNpc(m, nd, title, limit, true, trigger, eventLabel, zeny, minLevel, maxLevel, _world.NewUnitId(), nd.ExName, out var cd);
        if (error is not null)
        {
            Warn(error);
            return ResultCode.InvalidArgument;
        }
        return Apply(m, () => { ChatRooms.PlaceNpc(cd!); return ApiResult.Success; });
    }

    ApiResult IWaitingRoomApi.Delete(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "WaitingRoom.Delete")) return ResultCode.NotPermitted;
        if (NpcAndMap(npcId) is not var (nd, m) || ChatRooms.OfNpc(m, nd) is null || ChatRooms.DetachNpc(nd) is not { } cd) return ResultCode.NotFound;
        return Apply(m, () => { ChatRooms.RemoveNpc(cd); return ApiResult.Success; });
    }

    ApiResult IWaitingRoomApi.Kick(CallContext ctx, int npcId, byte[] name)
    {
        if (Denied(ctx, "WaitingRoom.Kick")) return ResultCode.NotPermitted;
        return OnRoom(npcId, (_, _, cd) => ChatRooms.NpcKick(cd, name));
    }

    ApiResult IWaitingRoomApi.KickAll(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "WaitingRoom.KickAll")) return ResultCode.NotPermitted;
        return OnRoom(npcId, (_, _, cd) => ChatRooms.NpcKickAll(cd));
    }

    ApiResult<IReadOnlyList<int>> IWaitingRoomApi.Users(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "WaitingRoom.Users")) return ResultCode.NotPermitted;
        if (RoomOf(npcId) is not var (_, _, cd)) return ResultCode.NotFound;
        return ApiResult<IReadOnlyList<int>>.Success(cd.UsersSnapshot().Select(p => p.AccountId).ToList());
    }

    ApiResult IWaitingRoomApi.SetEvent(CallContext ctx, int npcId, bool enabled)
    {
        if (Denied(ctx, "WaitingRoom.SetEvent")) return ResultCode.NotPermitted;
        return OnRoom(npcId, (_, _, cd) =>
        {
            if (enabled) ChatRooms.EnableEvent(cd); else ChatRooms.DisableEvent(cd);
        });
    }

    ApiResult<WaitingRoomState> IWaitingRoomApi.State(CallContext ctx, int npcId)
    {
        if (Denied(ctx, "WaitingRoom.State")) return ResultCode.NotPermitted;
        if (RoomOf(npcId) is not var (_, _, cd)) return ResultCode.NotFound;
        return ApiResult<WaitingRoomState>.Success(new WaitingRoomState(cd.UsersSnapshot().Count, cd.Limit, cd.Trigger, cd.Title, cd.Password, cd.NpcEvent));
    }

    /// <summary>
    /// warpwaitingpc. The players are chosen now from the room as it is (the result is $@warpwaitingpc); the fee, the
    /// leave and the warp run on the room's map queue. Deviation: a chosen player who left or spent the zeny in between
    /// is skipped there but still listed.
    /// </summary>
    ApiResult<IReadOnlyList<int>> IWaitingRoomApi.WarpUsers(CallContext ctx, int npcId, string map, int x, int y, int? count)
    {
        if (Denied(ctx, "WaitingRoom.WarpUsers")) return ResultCode.NotPermitted;
        if (RoomOf(npcId) is not var (_, m, cd)) return ResultCode.NotFound;
        var users = cd.UsersSnapshot();
        var n = count ?? (cd.Trigger & 0x7f);
        var chosen = new List<Player>();
        foreach (var sd in users)
        {
            if (chosen.Count >= n) break;
            if (map == "SavePoint" && _world.MapFlags.On(m.Name, MapFlags.NoTeleport)) break; // can't teleport on this map
            if (cd.Zeny != 0 && (uint)sd.Character.Zeny < (uint)cd.Zeny) break; // no zeny to cover set fee
            chosen.Add(sd);
        }
        var r = Apply(m, () =>
        {
            foreach (var sd in chosen)
            {
                if (!cd.UsersSnapshot().Contains(sd)) continue;
                if (cd.Zeny != 0)
                {
                    if ((uint)sd.Character.Zeny < (uint)cd.Zeny) continue;
                    RoServer.Core.Status.Experience.PayZeny(sd, cd.Zeny);
                }
                ChatRooms.Leave(sd); // pc_setpos -> unit_remove_map -> chat_leavechat, before the next user is taken
                var c = sd.Character;
                if (map == "Random") Items.ItemUse.RandomWarp(_world, m, sd);
                else if (map == "SavePoint") _ = _world.WarpAsync(sd, c.SaveMap, c.SaveX, c.SaveY);
                else _ = _world.WarpAsync(sd, MapIndex(map) is { Length: > 0 } idx ? idx : map, x, y);
            }
            return ApiResult.Success;
        });
        if (!r.Ok) return r.Code;
        return ApiResult<IReadOnlyList<int>>.Success(chosen.Select(p => p.Id).ToList());
    }
}
