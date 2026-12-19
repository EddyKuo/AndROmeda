// Roulette packets (clif_packetdb.hpp:1713-1723): CZ_REQ_OPEN_ROULETTE, CZ_REQ_ROULETTE_INFO, CZ_REQ_CLOSE_ROULETTE,
// CZ_REQ_GENERATE_ROULETTE, CZ_RECV_ROULETTE_ITEM -> Items/Roulette.cs, on the player's map queue.
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static partial class ItemUiPackets
{
    static partial void RegisterRoulette(MapPacketRouter r, GameWorld world) => r
        .OnMapActor(CzReqOpenRoulette.PacketId, JobGuard.OnMap, c => map => Roulette.ParseOpen(world, c.Player, map.Random))
        .OnMapActor(CzReqRouletteInfo.PacketId, JobGuard.OnMap, c => _ => Roulette.ParseInfo(world.Data, c.Player))
        .OnMapActor(CzReqCloseRoulette.PacketId, JobGuard.OnMap, c => _ => Roulette.ParseClose(world.Data, c.Player))
        .OnMapActor(CzReqGenerateRoulette.PacketId, JobGuard.OnMap, c => map => Roulette.Generate(world, c.Player, map.Random))
        .OnMapActor(CzRecvRouletteItem.PacketId, JobGuard.OnMap, c => map => Roulette.Claim(world, c.Player, map.Random));
}
