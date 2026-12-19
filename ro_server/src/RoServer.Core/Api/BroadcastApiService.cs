// The Broadcast service of the Game API (IBroadcastApi), composed by GameApiFacade. Split out of the GameApiImpl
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
using System.Collections.Concurrent;
using RoServer.Core.Battle;
using RoServer.Core.Primitives;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using NpcUnit = RoServer.Core.Units.Npc;

namespace RoServer.Core.Api;

internal sealed partial class BroadcastApiService : ApiServiceBase, IBroadcastApi
{
    internal BroadcastApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Broadcast

    private const int BcBlue = 0x10, BcWoe = 0x20;

    /// <summary>clif_broadcast / clif_broadcast2: the message is sent with its terminating zero (len = strlen + 1).</summary>
    private static IPacket? BroadcastPacket(BroadcastMessage m)
    {
        var text = m.Text.Bytes;
        var nul = Array.IndexOf(text, (byte)0);
        if (nul >= 0) text = text[..nul];
        if (text.Length + 1 < 2) return null; // len < 2
        byte[] body = text; // the encoder writes the terminating zero (text field: length + 1), §5.9
        if (m.FontColor is { } color)
            return new ZcBroadcast2 { FontColor = (uint)color, FontType = m.FontType, FontSize = m.FontSize, FontAlign = m.FontAlign, FontY = m.FontY, Message = body };
        if ((m.Type & BcBlue) != 0) body = [.. "blue"u8, .. body];
        else if ((m.Type & BcWoe) != 0) body = [.. "ssss"u8, .. body];
        return new ZcBroadcast { Message = body };
    }

    ApiResult IBroadcastApi.Announce(CallContext ctx, BroadcastMessage message, BroadcastTarget target, int sourceUnit)
    {
        if (Denied(ctx, "Broadcast.Announce")) return ResultCode.NotPermitted;
        if (BroadcastPacket(message) is not { } packet) return ApiResult.Success;
        if (sourceUnit == 0 || target == BroadcastTarget.All)
        {
            foreach (var p in _world.Online) p.Send(packet); // ALL_CLIENT / intif_broadcast
            return ApiResult.Success;
        }
        Unit? unit = _world.Npcs.Get(sourceUnit) is NpcUnit nd ? nd : _world.OnlineByAccount(sourceUnit);
        if (unit?.Map is not { } map) return ResultCode.NotFound;
        if (target == BroadcastTarget.Self)
        {
            if (unit is Units.Player self) self.Send(packet);
            return ApiResult.Success;
        }
        return RunOrPost(map, () =>
        {
            if (target == BroadcastTarget.Map) { foreach (var p in map.Players) if (p.OnMap) p.Send(packet); }
            else if (unit.Map == map) map.SendArea(unit.X, unit.Y, packet);
            return ApiResult.Success;
        }, ApiResult.Success);
    }

    ApiResult IBroadcastApi.MapAnnounce(CallContext ctx, string mapName, BroadcastMessage message)
    {
        if (Denied(ctx, "Broadcast.MapAnnounce")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (BroadcastPacket(message) is not { } packet || Loaded(mapName) is not { } map) return ApiResult.Success;
        return RunOrPost(map, () =>
        {
            foreach (var p in map.Players) if (p.OnMap) p.Send(packet);
            return ApiResult.Success;
        }, ApiResult.Success);
    }

    ApiResult IBroadcastApi.AreaAnnounce(CallContext ctx, string mapName, int x0, int y0, int x1, int y1, BroadcastMessage message)
    {
        if (Denied(ctx, "Broadcast.AreaAnnounce")) return ResultCode.NotPermitted;
        if (!_world.HasMap(mapName)) return ResultCode.NotFound;
        if (BroadcastPacket(message) is not { } packet || Loaded(mapName) is not { } map) return ApiResult.Success;
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        return RunOrPost(map, () =>
        {
            foreach (var p in map.Players)
                if (p.OnMap && p.X >= x0 && p.X <= x1 && p.Y >= y0 && p.Y <= y1) p.Send(packet);
            return ApiResult.Success;
        }, ApiResult.Success);
    }
}
