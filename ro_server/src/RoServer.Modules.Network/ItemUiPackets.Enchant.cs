// Enchant window and enchant grade window packets (rathena clif_parse_enchantwindow_* clif.cpp:24574-25022,
// clif_parse_enchantgrade_* clif.cpp:23963-24249): decoded here, run on the player's map queue (Items/ItemEnchant.cs,
// Items/EnchantGrade.cs). Client indexes are the server index + 2 (server_index).
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterEnchant(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzRequestRandomEnchant.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzRequestRandomEnchant.Decode(c.Bytes);
            return map => ItemEnchant.General(c.Player, world.Data, map.World?.Economy, map.Random, x.EnchantGroup, x.Index - 2);
        })
        .OnMapActor(CzRequestPerfectEnchant.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzRequestPerfectEnchant.Decode(c.Bytes);
            return map => ItemEnchant.Perfect(c.Player, world.Data, map.World?.Economy, x.EnchantGroup, x.Index - 2, (int)x.Itid);
        })
        .OnMapActor(CzRequestUpgradeEnchant.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzRequestUpgradeEnchant.Decode(c.Bytes);
            return map => ItemEnchant.Upgrade(c.Player, world.Data, map.World?.Economy, x.EnchantGroup, x.Index - 2, x.Slot);
        })
        .OnMapActor(CzRequestResetEnchant.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzRequestResetEnchant.Decode(c.Bytes);
            return map => ItemEnchant.Reset(c.Player, world.Data, map.World?.Economy, map.Random, x.EnchantGroup, x.Index - 2);
        })
        .OnMapActor(CzCloseUiEnchant.PacketId, JobGuard.OnMap, c => _ => ItemEnchant.Close(c.Player))

        .OnMapActor(CzGradeEnchantSelectEquipment.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzGradeEnchantSelectEquipment.Decode(c.Bytes);
            return _ => EnchantGrade.Select(c.Player, world.Data, x.Index - 2);
        })
        .OnMapActor(CzGradeEnchantRequest.PacketId, JobGuard.OnMap, c =>
        {
            var x = CzGradeEnchantRequest.Decode(c.Bytes);
            return map => EnchantGrade.Start(c.Player, world.Data, map.World?.Economy, map.Random, x.Index - 2, x.MaterialIndex,
                x.BlessingFlag != 0, x.BlessingAmount, packet => { foreach (var o in world.Online) o.Send(packet); });
        })
        .OnMapActor(CzGradeEnchantCloseUi.PacketId, JobGuard.OnMap, c => _ => EnchantGrade.Close(c.Player));
}
