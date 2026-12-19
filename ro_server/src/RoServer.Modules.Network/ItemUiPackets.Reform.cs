// Item reform packets (clif_packetdb.hpp:2008-2009): CZ_CLOSE_REFORM_UI, CZ_ITEM_REFORM -> Items/ItemReform.cs.
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterReform(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzCloseReformUi.PacketId, JobGuard.OnMap, c => _ => ItemReformPort.Close(c.Player)) // clif_parse_item_reform_close
        .OnMapActor(CzItemReform.PacketId, JobGuard.OnMap, c => // clif_parse_item_reform_start
        {
            var x = CzItemReform.Decode(c.Bytes);
            return map => ItemReformPort.Start(c.Player, world.Data, map.Random, world.Economy, x.Itid, x.Index - 2);
        });
}
