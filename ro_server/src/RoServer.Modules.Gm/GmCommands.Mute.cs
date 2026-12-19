// @mute, @unmute and @mutearea / @stfu (feat46). Arguments and messages as rathena src/map/atcommand.cpp (commit
// 1c33058), GPL-3.0: ACMD_FUNC(unmute) 7809-7837, ACMD_FUNC(mute) 7907-7942, ACMD_FUNC(mutearea) 8836-8853, and
// conf/msg_conf/map_msg.conf 3, 81, 1234-1237, 1297. The work is Game API Admin.Mute / Unmute / MuteArea
// (Core/Api/AdminApiService.Mute.cs).
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>ACMD_FUNC(mute): sscanf("%11d %23[^\n]"); fewer than one value is the usage line.</summary>
    private Result Mute(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%11d %23[^\n]", out var v) < 1)
            return new(false, M(1237)); // Usage: @mute <time> <char name>
        var manner = Scan.Int(v, 0);
        var name = v.Count > 1 ? v[1] : "";
        var target = api.Player.GetByName(ctx, name);
        if (!target.Ok) return new(false, M(3)); // Character not found.
        // pc_get_group_level(sd) < pc_get_group_level(pl_sd) (atcommand.cpp:7926-7930)
        if (api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } gm } && gm.GroupLevel < target.Value!.GroupLevel)
            return new(false, M(81)); // Your GM level don't authorise you to do this action on this player.
        var r = api.Admin.Mute(ctx, target.Value!.CharId, manner);
        if (r.Code == ResultCode.NotFound) return new(false, M(3));
        if (r.Code == ResultCode.NotPermitted && ctx.Caller.Kind == CallerKind.Gm) return new(false, M(81));
        return r.Ok ? new(true, "") : Failed(r); // the GM gets ZC_ACK_GIVE_MANNER_POINT, no chat line
    }

    /// <summary>ACMD_FUNC(unmute): sscanf("%23[^\n]").</summary>
    private Result Unmute(CallContext ctx, string message)
    {
        if (Scan.Sscanf(message, "%23[^\n]", out var v) < 1)
            return new(false, M(1234)); // Please enter a player name (usage: @unmute <char name>).
        var target = api.Player.GetByName(ctx, v[0]);
        if (!target.Ok) return new(false, M(3)); // Character not found.
        var r = api.Admin.Unmute(ctx, target.Value!.CharId);
        return r.Code switch
        {
            ResultCode.Ok => new(true, M(1236)), // Player unmuted.
            ResultCode.NotFound => new(false, M(3)),
            ResultCode.Unavailable => new(false, M(1235)), // Player is not muted.
            _ => Failed(r),
        };
    }

    /// <summary>ACMD_FUNC(mutearea): an empty message is the usage line, else atoi.</summary>
    private Result MuteArea(CallContext ctx, string message)
    {
        if (message.Length == 0)
            return new(false, M(1297)); // Please enter a time in minutes (usage: @mutearea/@stfu <time in minutes>).
        var r = api.Admin.MuteArea(ctx, Scan.Atoi(message));
        return r.Ok ? new(true, "") : Failed(new(r.Code));
    }
}
