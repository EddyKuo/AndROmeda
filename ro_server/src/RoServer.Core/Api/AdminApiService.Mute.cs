// Game API Admin.Mute / Unmute / MuteArea (0.47, feat46). Ported from rathena src/map/atcommand.cpp (commit 1c33058),
// GPL-3.0: ACMD_FUNC(unmute) 7809-7837, ACMD_FUNC(mute) 7907-7942, atcommand_mutearea_sub 8815-8834 and
// ACMD_FUNC(mutearea) 8836-8853; src/map/clif.cpp clif_manner_message 9586-9596 and clif_GM_silence 9603-9611.
// The status itself is SC_NOCHAT (Status/Manner.cs, live batch 44). The command's argument parsing and messages are
// Modules.Gm (GmCommands.Mute.cs).
//
// A caller that is not an online player (MCP, System) has no sd: no ZC_ACK_GIVE_MANNER_POINT goes to a GM and
// ZC_NOTIFY_MANNER_POINT_GIVEN carries an empty name.
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.Core.Api;

internal sealed partial class AdminApiService
{
    /// <summary>clif_manner_message types (clif.cpp:9578-9585): 0 aligned, 5 "You got a good point from %s.".</summary>
    private const uint MannerAligned = 0, MannerGoodPoint = 5;

    /// <summary>pc_get_group_level(sd) &lt; pc_get_group_level(pl_sd) for a GM caller (as Kick).</summary>
    private bool LowerGroup(CallContext ctx, Player target)
    {
        if (!ByGm(ctx.Caller)) return false;
        var groups = _world.Data.Groups;
        var gmGroup = _world.OnlineByAccount(ctx.Caller.AccountId)?.GroupId ?? ctx.Caller.GmLevel;
        return groups.Level(gmGroup) < groups.Level(target.GroupId);
    }

    /// <summary>The manner change of @mute / @mutearea on the player's map: SC_NOCHAT while the manner is negative.</summary>
    private static void SetNoChat(MapInstance map, Player pl, bool start)
    {
        if (start) StatusChange.ScStart1(map, null, pl, Sc.NoChat, 100, 0, 0);
        else StatusChange.End(map, pl, Sc.NoChat);
    }

    public ApiResult Mute(CallContext ctx, int charId, int manner)
    {
        if (Denied(ctx, "Admin.Mute")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } pl) return ResultCode.NotFound; // Character not found.
        if (LowerGroup(ctx, pl)) return ResultCode.NotPermitted; // msg 81
        var gm = Subject(ctx);
        gm?.Send(new ZcAckGiveMannerPoint { Result = MannerAligned }); // clif_manner_message(sd, 0)
        var gmName = gm is null ? [] : Battle.BattlegroundQueues.Name24(gm.Character.Name);
        var map = pl.Map ?? pl.PendingMap;
        void Job()
        {
            pl.Send(new ZcAckGiveMannerPoint { Result = MannerGoodPoint }); // clif_manner_message(pl_sd, 5)
            if (pl.Character.Manner < manner)
            {
                pl.Character.Manner = (short)(pl.Character.Manner - manner);
                if (map is not null) SetNoChat(map, pl, true);
            }
            else
            {
                pl.Character.Manner = 0;
                if (map is not null) SetNoChat(map, pl, false);
            }
            pl.Send(new ZcNotifyMannerPointGiven { Type = (byte)(manner > 0 ? 1 : 0), Name = gmName }); // clif_GM_silence
        }
        if (map is null) { Job(); return ApiResult.Success; }
        return Apply(map, () => { Job(); return ApiResult.Success; });
    }

    public ApiResult Unmute(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Admin.Unmute")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } pl) return ResultCode.NotFound; // Character not found.
        var map = pl.Map ?? pl.PendingMap;
        if (map is null) return ResultCode.Unavailable;
        ApiResult Job()
        {
            if (!pl.Sc.Has(Sc.NoChat)) return ResultCode.Unavailable; // Player is not muted.
            pl.Character.Manner = 0;
            StatusChange.End(map, pl, Sc.NoChat);
            return ApiResult.Success;
        }
        if (map.Actor.IsCurrent || MayWait(map)) return RunOn(map, Job);
        map.Actor.Post(() => Job()); // map actors never wait for each other: posted, the answer is Success
        return ApiResult.Success;
    }

    public ApiResult<int> MuteArea(CallContext ctx, int minutes) => WithSubject(ctx, "Admin.MuteArea", sd =>
    {
        if (sd.Map is not { } map) return ResultCode.Unavailable;
        var groups = _world.Data.Groups;
        var changed = 0;
        foreach (var u in map.UnitsInRange(sd.X, sd.Y, MapInstance.AreaSize, mobs: false))
        {
            // atcommand_mutearea_sub: not the GM, and only players of group level 0
            if (u is not Player pl || pl.Id == sd.Id || groups.Level(pl.GroupId) != 0) continue;
            pl.Character.Manner = (short)(pl.Character.Manner - minutes);
            SetNoChat(map, pl, pl.Character.Manner < 0);
            changed++;
        }
        return ApiResult<int>.Success(changed);
    });
}
