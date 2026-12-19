// The Movement service of the Game API (IMovementApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.cs:
// Core's implementation of the Game API (PRD §5). Every operation checks the
// caller's permission (P8) and runs on the subject's map queue (P3); values
// handed back are immutable copies (P1).
//
// From GameApiImpl.Woe.cs:
// Game API for the siege scripts: guardians, maprespawnguildid, getguildalliance, mapwarp and jobcanentermap.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:13840-13893 buildin_maprespawnguildid_sub_pc / _sub_mob / BUILDIN_FUNC(maprespawnguildid),
//    14311-14360 BUILDIN_FUNC(mapwarp), 14597-14631 BUILDIN_FUNC(guardian), 14681-14715 BUILDIN_FUNC(guardianinfo),
//    25007-25036 BUILDIN_FUNC(jobcanentermap), 25048-25090 BUILDIN_FUNC(getguildalliance)
//  - src/map/pc.cpp:15455-15484 pc_job_can_entermap; src/map/map.cpp:4872-4890 (MF_RESTRICTED zone bits)
// Clones are killed only with guild_maprespawn_clones (script.cpp:13861).
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class MovementApiService : ApiServiceBase, IMovementApi
{
    internal MovementApiService(GameApiFacade api) : base(api) { }

    // ---- Movement ----

    public async ValueTask<ApiResult> Warp(CallContext ctx, MapPosition to)
    {
        if (Denied(ctx, "Movement.Warp")) return ResultCode.NotPermitted;
        if (to.X < 0 || to.Y < 0 || (to.X == 0) != (to.Y == 0)) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var map = _world.Map(to.Map);
        if (map is null) return ResultCode.NotFound;
        // pc_setpos places the player on the cell a script names even when it cannot be walked on; the others are refused
        if (ctx.Caller.Kind != CallerKind.NpcScript && to.X != 0 && !map.Cells.Walkable(to.X, to.Y)) return ResultCode.Unavailable;
        // rathena pc_setpos (src/map/pc.cpp:7039-7083, commit 1c33058) ends the player's script only when the player
        // moves to another map-server; a script that warps its own player goes on with the same dialog, so the
        // "close2; warp ...; end;" pattern still sends ZC_CLOSE_DIALOG from end (V3 case warp.txt). Other callers
        // (GM, content, MCP), or a call while the dialog waits for the player, cancel it as PRD §5.7 says.
        if (!(ctx.Caller.Kind == CallerKind.NpcScript && Dialogs.Current(p.CharId) is { Step: DialogStep.Running } own && own.NpcId == ctx.Caller.NpcId))
            Dialogs.Cancel(p.CharId, CancelReason.Warped, clear: false);
        return await WarpOf(p, to.Map, to.X, to.Y, VanishType.Teleport) ? ApiResult.Success : ResultCode.Unavailable;
    }

    /// <summary>
    /// GameWorld.WarpAsync, or WarpPost when the call comes from another map's actor: warpchar from a dialog on one map
    /// for a player on another (rathena moves the player at once, pc_setpos) Asked the player's map from the dialog's
    /// actor, the cross-actor wait of review I1 (live batch 44, item 197). Nobody blocks on the result here.
    /// </summary>
    private Task<bool> WarpOf(Player p, string map, int x, int y, VanishType vanish) =>
        MapActor.InAnyActor && (p.Map ?? p.PendingMap) is { } at && !at.Actor.IsCurrent
            ? _world.WarpPost(p, map, x, y, _random, vanish)
            : _world.WarpAsync(p, map, x, y, _random, vanish);

    // Ported from rathena src/map/pc.cpp:6930-7104 pc_setpos (commit 1c33058), GPL-3.0: the SETPOS_AUTOTRADE refusal
    // (sd->state.autotrade with a shop open), a cell outside the map made random, and the clear type the player leaves
    // with. Since 0.39 (@go, @load, @recall, @recallall, @guildrecall, @partyrecall; local batch 26).
    // A cell that cannot be walked on is used as it is, as in pc_setpos.
    public async ValueTask<ApiResult<int>> WarpPlayer(CallContext ctx, int charId, MapPosition to, int clearType)
    {
        if (Denied(ctx, "Movement.WarpPlayer")) return ResultCode.NotPermitted;
        if (clearType is < 0 or > 4) return ResultCode.InvalidArgument;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        var map = _world.Map(to.Map);
        if (map is null) return ApiResult<int>.Success(SetposMapindex); // !mapindex: SETPOS_MAPINDEX
        if (Items.Autotrade.IsOn(p) && (Items.VendingState.Of(p).Open || Items.BuyingStoreState.Of(p).Open))
            return ApiResult<int>.Success(SetposAutotrade); // Player with autotrade just causes clif glitch! @ FIXME
        int x = to.X, y = to.Y;
        if (x < 0 || x >= map.Cells.Width || y < 0 || y >= map.Cells.Height) x = y = 0; // make it random
        if (!(ctx.Caller.Kind == CallerKind.NpcScript && Dialogs.Current(p.CharId) is { Step: DialogStep.Running } own && own.NpcId == ctx.Caller.NpcId))
            Dialogs.Cancel(p.CharId, CancelReason.Warped, clear: false);
        var vanish = clearType switch { 0 => VanishType.OutOfSight, 1 => VanishType.Dead, 2 => VanishType.Retired, _ => VanishType.Teleport };
        return ApiResult<int>.Success(await WarpOf(p, map.Name, x, y, vanish) ? SetposOk : SetposMapindex);
    }

    /// <summary>e_setpos (pc.hpp:1426-1431).</summary>
    private const int SetposOk = 0, SetposMapindex = 1, SetposAutotrade = 3;

    public ApiResult SetSavePoint(CallContext ctx, MapPosition at)
    {
        if (Denied(ctx, "Movement.SetSavePoint")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Map(at.Map) is null) return ResultCode.NotFound;
        OnMap(p, () =>
        {
            p.Character.SaveMap = GameWorld.MapName(at.Map);
            p.Character.SaveX = (short)at.X;
            p.Character.SaveY = (short)at.Y;
            return 0;
        }).GetAwaiter().GetResult();
        return ApiResult.Success;
    }

    ApiResult<int> IMovementApi.MapWarp(CallContext ctx, string fromMap, string toMap, int x, int y, int type, int id)
    {
        if (Denied(ctx, "Movement.MapWarp")) return ResultCode.NotPermitted;
        if (_world.Map(fromMap) is not { } m) return ResultCode.NotFound; // map_mapname2mapid < 0
        if (!_world.HasMap(toMap)) return ResultCode.NotFound;          // mapindex_name2id == 0
        // RunOrPost: a player's script on another map's actor posts the warp (no cross-actor wait, perf48); the count is then 0
        return ApiResult<int>.Success(RunOrPost(m, () =>
        {
            // 1: the guild's members on the map, 2: the party's, else everyone (map_foreachinmap(buildin_areawarp_sub))
            var who = type switch
            {
                1 => _world.Guilds.Find(id) is null ? [] : m.Players.Where(p => p.Character.GuildId == id).ToList(), // member[i].sd on m
                2 => _world.Social.Parties.Get(id) is { } party
                    ? party.Members.Select(pm => pm.Player).OfType<Player>().Where(p => p.Map == m).ToList() : [],
                _ => m.Players.ToList(),
            };
            foreach (var sd in who) _ = _world.WarpAsync(sd, toMap, x, y, m.Random); // pc_setpos CLR_TELEPORT
            return who.Count;
        }, 0));
    }
}
