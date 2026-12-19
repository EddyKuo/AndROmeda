// Inventory expansion window packets (rathena clif_packetdb.hpp:1933-1935, commit 1c33058, GPL-3.0):
// CZ_REQ_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE, CZ_REQ_EXTEND_BODYITEM_SIZE and CZ_CLOSE_MSGBOX_EXTEND_BODYITEM_SIZE, run on the
// player's map queue (Core/Items/InventoryExpansion.cs). rathena's clif_parse only needs the player on a map (sd->prev).
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterInventoryExpansion(MapPacketRouter r) => r
        .OnMapActor(CzReqOpenMsgboxExtendBodyitemSize.PacketId, JobGuard.OnMap, c => map => InventoryExpansion.Request(map, c.Player))
        .OnMapActor(CzReqExtendBodyitemSize.PacketId, JobGuard.OnMap, c => map => InventoryExpansion.Confirm(map, c.Player))
        .OnMapActor(CzCloseMsgboxExtendBodyitemSize.PacketId, JobGuard.OnMap, c => _ => InventoryExpansion.Reject(c.Player));
}
