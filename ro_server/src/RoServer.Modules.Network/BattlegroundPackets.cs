// The battleground queue packets of the map server (clif_parse_bg_queue_apply_request, clif_parse_bg_queue_cancel_request,
// clif_parse_bg_queue_lobby_reply, clif_parse_bg_queue_request_queue_number; upstream/rathena/src/map/clif.cpp:18581-18758,
// commit 1c33058). Each runs on the player's map queue (Register adds the routes); the work is in RoServer.Core/Battle/BattlegroundQueue.cs.
// Written for ro_server.
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class BattlegroundPackets
{
    /// <summary>safestrncpy(name, RFIFOCP(fd, n), NAME_LENGTH).</summary>
    private static string Name(byte[] b)
    {
        var n = Array.IndexOf(b, (byte)0);
        return System.Text.Encoding.Latin1.GetString(b, 0, Math.Min(n < 0 ? b.Length : n, 23));
    }

    /// <summary>Adds the routes (MapServer.Routes.cs); each job runs only while the player is on the map.</summary>
    public static void Register(MapPacketRouter r, GameWorld world)
    {
        r
            .OnMapActor(CzReqEntryQueueApply.PacketId, JobGuard.OnMap, c =>
            {
                var x = CzReqEntryQueueApply.Decode(c.Bytes);
                var name = Name(x.Name);
                return _ => world.Battlegrounds.Queues.ApplyRequest(c.Player, x.Type, name);
            })
            .OnMapActor(CzReqEntryQueueCancel.PacketId, JobGuard.OnMap, c =>
            {
                var name = Name(CzReqEntryQueueCancel.Decode(c.Bytes).Name);
                return _ => world.Battlegrounds.Queues.CancelRequest(c.Player, name);
            })
            .OnMapActor(CzReplyLobbyAdmission.PacketId, JobGuard.OnMap, c =>
            {
                var result = CzReplyLobbyAdmission.Decode(c.Bytes).Result;
                return _ => world.Battlegrounds.Queues.LobbyReply(c.Player, result);
            })
            .OnMapActor(CzReqEntryQueueRanking.PacketId, JobGuard.OnMap, c =>
            {
                var name = Name(CzReqEntryQueueRanking.Decode(c.Bytes).Name);
                return _ => world.Battlegrounds.Queues.QueueNumberRequest(c.Player, name);
            });
    }
}
