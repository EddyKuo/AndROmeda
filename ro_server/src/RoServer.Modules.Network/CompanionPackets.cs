// The homunculus and mercenary packets of the map server (clif_parse_HomMenu, clif_parse_ChangeHomunculusName,
// clif_parse_HomMoveTo, clif_parse_HomAttack, clif_parse_HomMoveToMaster, clif_parse_mercenary_action;
// upstream/rathena/src/map/clif.cpp:15698-15790, 18364-18372, commit 1c33058). Each runs on the player's map
// queue (Register adds the routes); the work is in RoServer.Core/Units/HomunculusPort.cs, MercenaryPort.cs and CompanionAi.cs.
// Written for ro_server.
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class CompanionPackets
{
    /// <summary>Adds the routes (MapServer.Routes.cs); each job runs only while the player is on the map.</summary>
    public static void Register(MapPacketRouter r, GameWorld world)
    {
        r
            .OnMapActor(CzCommandMer.PacketId, JobGuard.OnMap, c => // clif_parse_HomMenu: cmd = RFIFOW(fd, 2) ... hom_menu(sd, RFIFOB(fd, 4))
            {
                var command = CzCommandMer.Decode(c.Bytes).Command;
                return map => HomunculusPort.Menu(map, c.Player, command, world.Data);
            })
            .OnMapActor(CzRenameMer.PacketId, JobGuard.OnMap, c =>
            {
                var name = CzRenameMer.Decode(c.Bytes).Name;
                return map => HomunculusPort.ChangeName(map, c.Player, name, world.Data);
            })
            .OnMapActor(CzRequestMovenpc.PacketId, JobGuard.OnMap, c =>
            {
                var pkt = CzRequestMovenpc.Decode(c.Bytes);
                var (x, y, _) = pkt.PosDir;
                return map => CompanionAi.MoveTo(map, c.Player, (int)pkt.Gid, x, y);
            })
            .OnMapActor(CzRequestActnpc.PacketId, JobGuard.OnMap, c =>
            {
                var pkt = CzRequestActnpc.Decode(c.Bytes);
                return map => CompanionAi.Attack(map, c.Player, (int)pkt.Id, (int)pkt.TargetId, pkt.Action);
            })
            .OnMapActor(CzRequestMovetoowner.PacketId, JobGuard.OnMap, c =>
            {
                var unitId = (int)CzRequestMovetoowner.Decode(c.Bytes).Id;
                return map => CompanionAi.MoveToOwner(map, c.Player, unitId);
            })
            .OnMapActor(CzMerCommand.PacketId, JobGuard.OnMap, c =>
            {
                var option = CzMerCommand.Decode(c.Bytes).Command;
                return map => MercenaryPort.Command(map, c.Player, option, world.Data);
            });
    }
}
