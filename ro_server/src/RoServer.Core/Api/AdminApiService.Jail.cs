// Game API Admin.Jail / JailTime (0.56, jail55): pc_jail and SC_JAILED val1 for @jail, @unjail / @discharge, @jailfor and
// @jailtime. Ported from rathena src/map/atcommand.cpp (commit 1c33058), GPL-3.0: ACMD_FUNC(jail) 5554-5586,
// ACMD_FUNC(unjail) 5592-5624, ACMD_FUNC(jailfor) 5626-5690, ACMD_FUNC(jailtime) 5693-5722 (the group level check of
// each, pc_jail with INT_MAX, 0 or the minutes). The jail itself is Status/Jail.cs (pc_jail, SC_JAILED), the same one the
// macro detector uses; the command's argument parsing and messages are Modules.Gm (GmCommands.Jail.cs).
using RoServer.Core.Status;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class AdminApiService
{
    public ApiResult Jail(CallContext ctx, int charId, int minutes)
    {
        if (Denied(ctx, "Admin.Jail")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } pl) return ResultCode.NotFound; // Character not found.
        if (LowerGroup(ctx, pl)) return ResultCode.NotPermitted; // msg 81
        if ((pl.Map ?? pl.PendingMap) is not { } map) return ResultCode.NotFound;
        return Apply(map, () =>
        {
            RoServer.Core.Status.Jail.Start(map, pl, minutes); // pc_jail
            return ApiResult.Success;
        });
    }

    public ApiResult<int> JailTime(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Admin.JailTime")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } pl) return ResultCode.NotFound;
        var minutes = OnMapSync(pl, () => pl.Sc.Get(Sc.Jailed)?.Val1);
        return minutes is { } m ? ApiResult<int>.Success(m) : ResultCode.Unavailable; // You are not in jail. (msg 1139)
    }
}
