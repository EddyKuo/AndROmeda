// The Duel service of the Game API (IDuelApi), composed by GameApiFacade. Split out of the GameApiImpl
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

internal sealed partial class DuelApiService : ApiServiceBase, IDuelApi
{
    internal DuelApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Duel

    ApiResult<DuelReply> IDuelApi.Command(CallContext ctx, DuelCommand command, string message, string typed)
    {
        if (Denied(ctx, "Duel.Command")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } sd) return ResultCode.NoSubject;
        var duels = _world.Duels;
        // ACMD_FUNC returns 0 for every duel message except the usage error of @invite (return -1)
        return command switch
        {
            DuelCommand.Duel => duels.CommandDuel(sd, message, typed) is var (dok, dlines) ? ApiResult<DuelReply>.Success(new(dok, dlines)) : ResultCode.InvalidArgument,
            DuelCommand.Invite => duels.CommandInvite(sd, message, typed) is var (ok, lines) ? ApiResult<DuelReply>.Success(new(ok, lines)) : ResultCode.InvalidArgument,
            DuelCommand.Leave => ApiResult<DuelReply>.Success(new(true, duels.CommandLeave(sd))),
            DuelCommand.Accept => ApiResult<DuelReply>.Success(new(true, duels.CommandAccept(sd))),
            DuelCommand.Reject => ApiResult<DuelReply>.Success(new(true, duels.CommandReject(sd))),
            _ => ResultCode.InvalidArgument,
        };
    }

    ApiResult<int> IDuelApi.DuelOf(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Duel.DuelOf")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return ApiResult<int>.Success(PvpState.Of(p).DuelGroup);
    }
}
