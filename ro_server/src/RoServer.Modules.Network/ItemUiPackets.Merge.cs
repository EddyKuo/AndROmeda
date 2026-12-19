// Item merge packets (rathena clif_parse_merge_item_req clif.cpp:21244-21329, clif_parse_merge_item_cancel
// clif.cpp:21336-21338): decoded here, run on the player's map queue (Items/MergeItem.cs).
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterMerge(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzReqMergeItem.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzReqMergeItem.Decode(c.Bytes);
            var indexes = x.Indices.Select(i => (int)i.Index).ToList();
            return _ => MergeItem.Merge(c.Player, world.Data, indexes);
        })
        .OnConnection(CzCancelMergeItem.PacketId, RouteGate.OnMap, _ => { }); // Nothing todo yet
}
