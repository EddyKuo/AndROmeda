// @addfame (the fame lists, Core/Social/Fame.cs). Arguments and messages as rathena src/map/atcommand.cpp:11277-11301
// ACMD_FUNC(addfame) and conf/msg_conf/map_msg.conf 1516-1518 (commit 1c33058), GPL-3.0.
using RoServer.GameApi;

namespace RoServer.Modules.Gm;

public sealed partial class GmCommands
{
    /// <summary>ACMD_FUNC(addfame): pc_addfame with a non-zero amount (Game API Player.AddFame).</summary>
    private Result AddFame(CallContext ctx, string message, string typed)
    {
        if (Scan.Sscanf(message, "%11d", out var v) < 1 || Scan.Int(v, 0) == 0)
            return new(false, F(1516, typed)); // Usage: %s <fame points>.
        var famepoint = Scan.Int(v, 0);
        var r = api.Player.AddFame(ctx, famepoint);
        if (r.Code == ResultCode.Unavailable)
        {
            var job = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } p } && api.Unit.JobName(ctx, p.Class) is { Ok: true, Value: { } n }
                ? n.ToString() : "";
            return new(false, F(1517, job)); // Cannot add fame to class '%s'.
        }
        if (!r.Ok) return Failed(new(r.Code));
        var name = api.Player.Get(ctx, ctx.Subject) is { Ok: true, Value: { } me } ? me.Name : "";
        return new(true, F(1518, famepoint, name)); // %d points were added to '%s'.
    }
}
