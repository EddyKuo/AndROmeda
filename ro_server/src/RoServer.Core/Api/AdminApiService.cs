// The Admin service of the Game API (IAdminApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.cs:
// Core's implementation of the Game API (PRD §5). Every operation checks the
// caller's permission (P8) and runs on the subject's map queue (P3); values
// handed back are immutable copies (P1).
//
// From GameApiImpl.Quests.cs:
// Game API: the Quest and Storage groups and Admin.Hide (PRD §5.4, §7 M3-3, M3-4, M3-6).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:21057-21206 setquest, erasequest, completequest, changequest, checkquest,
//    isbegin_quest, showevent (icon and colour checks); 10959-10968 openstorage
//  - src/map/atcommand.cpp:1037-1053 ACMD_FUNC(storage), 1127-1163 ACMD_FUNC(hide); src/map/clif.cpp:4380-4411 clif_changeoption
//
// @hide itself is Units/GmHide.cs (clif_changeoption, clif_insight, the PvP ranking timer); @refresh / @refreshall
// (atcommand.cpp:7951-7969) are Units/Refresh.cs.
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;

namespace RoServer.Core.Api;

internal sealed partial class AdminApiService : ApiServiceBase, IAdminApi
{
    internal AdminApiService(GameApiFacade api) : base(api) { }

    // ---- Admin ----

    public ApiResult Kick(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Admin.Kick")) return ResultCode.NotPermitted;
        var p = _world.OnlineByChar(charId);
        if (p is null) return ResultCode.NotFound;
        // atcommand_kick (atcommand.cpp:3767): pc_get_group_level(sd) < pc_get_group_level(pl_sd) -> msg 81. Caller.GmLevel
        // is a group id (Math.Max(GroupId, 10) from MapServer), so the levels come from groups.yml; the kicker's own
        // group when it is online, else the group id the caller carries.
        if (ByGm(ctx.Caller))
        {
            var groups = _world.Data.Groups;
            var kickerGroup = _world.OnlineByAccount(ctx.Caller.AccountId)?.GroupId ?? ctx.Caller.GmLevel;
            if (groups.Level(kickerGroup) < groups.Level(p.GroupId)) return ResultCode.NotPermitted;
        }
        p.Client.Disconnect();
        return ApiResult.Success;
    }

    public ApiResult<IReadOnlyList<PlayerInfo>> Who(CallContext ctx)
    {
        if (Denied(ctx, "Admin.Who")) return ResultCode.NotPermitted;
        // Every snapshot is asked for first, then waited for: one at a time, 500 players behind busy map queues took
        // over 15 s (G6 with 500 bots, MCP list_sessions, 2026-12-12).
        var asks = _world.Online.OrderBy(p => p.Character.Name).Select(p => OnMap(p, () => SnapshotOf(p))).ToList();
        return ApiResult<IReadOnlyList<PlayerInfo>>.Success(asks.Select(a => a.GetAwaiter().GetResult()).ToList());
    }

    // ---- Admin.CommandList ----

    public ApiResult<IReadOnlyList<string>> CommandList(CallContext ctx, bool charCommands)
    {
        if (Denied(ctx, "Admin.CommandList")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var data = _world.Data;
        return ApiResult<IReadOnlyList<string>>.Success(Data.AtCommandList.Lines(data.Groups, p.GroupId, charCommands,
            _world.NpcScripts?.AtCommandBindings() ?? [], data.Msg)); // Data/AtCommandList.cs
    }

    // ---- Admin.Hide ----

    public ApiResult<bool> Hide(CallContext ctx, string? noticeHidden = null, string? noticeShown = null) => WithSubject(ctx, "Admin.Hide", p =>
    {
        var hiding = (p.Character.Option & OptionInvisible) == 0;
        var notice = CallerNotice(ctx, hiding ? noticeHidden : noticeShown);
        return ApiResult<bool>.Success(GmHide.Toggle(p.Map, p, notice)); // Units/GmHide.cs
    });

    // ---- Admin.Trade ----

    /// <summary>@trade: trade_traderequest(sd, pl_sd) on the subject's map actor (Items/Trade.Remote.cs RequestByCommand).</summary>
    public ApiResult Trade(CallContext ctx, int charId) => WithSubject(ctx, "Admin.Trade", p =>
    {
        if (_world.OnlineByChar(charId) is not { } target) return ResultCode.NotFound;
        if ((p.Map ?? p.PendingMap) is not { } map) return ResultCode.NoSubject;
        Items.Trade.RequestByCommand(map, p, target);
        return ApiResult.Success;
    });

    // ---- Admin.Refresh ----

    /// <summary>@refresh: clif_refresh on the subject's map actor (Units/Refresh.cs).</summary>
    public ApiResult Refresh(CallContext ctx) => WithSubject(ctx, "Admin.Refresh", p =>
    {
        if (p.Map is not { } map || !p.OnMap) return ResultCode.NoSubject;
        Units.Refresh.Run(map, p);
        return ApiResult.Success;
    });

    /// <summary>
    /// @refreshall: clif_refresh for each online player on its own map actor; from a map actor the other maps get it
    /// posted (map actors never wait for each other). mapit_getallusers walks the id database; here the account order.
    /// </summary>
    public ApiResult<int> RefreshAll(CallContext ctx)
    {
        if (Denied(ctx, "Admin.RefreshAll")) return ResultCode.NotPermitted;
        var count = 0;
        foreach (var p in _world.Online.OrderBy(p => p.AccountId).ToList())
        {
            if (p.Map is not { } map) continue;
            Apply(map, () => { Units.Refresh.Run(map, p); return ApiResult.Success; });
            count++;
        }
        return ApiResult<int>.Success(count);
    }
}
