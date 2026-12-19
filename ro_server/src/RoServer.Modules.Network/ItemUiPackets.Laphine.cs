// Laphine packets (clif_packetdb.hpp:1834-1835, 1880-1881): CZ_RANDOM_COMBINE_ITEM_UI_CLOSE, CZ_REQ_RANDOM_COMBINE_ITEM,
// CZ_RANDOM_UPGRADE_ITEM_UI_CLOSE, CZ_REQ_RANDOM_UPGRADE_ITEM -> Items/Laphine.cs.
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterLaphine(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzRandomCombineItemUiClose.PacketId, JobGuard.OnMap, c => _ => Laphine.CloseSynthesis(c.Player))
        .OnMapActor(CzReqRandomCombineItem.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzReqRandomCombineItem.Decode(c.Bytes);
            var items = x.Items.Select(i => (i.Index - 2, (int)i.Count)).ToList();
            return map => Laphine.Synthesis(c.Player, world.Data, map.Random, world.Economy, (int)x.ItemId, items);
        })
        .OnMapActor(CzRandomUpgradeItemUiClose.PacketId, JobGuard.OnMap, c => _ => Laphine.CloseUpgrade(c.Player))
        .OnMapActor(CzReqRandomUpgradeItem.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzReqRandomUpgradeItem.Decode(c.Bytes);
            return map => Laphine.Upgrade(c.Player, world.Data, map.Random, world.Economy, (int)x.ItemId, x.Index - 2);
        });
}
