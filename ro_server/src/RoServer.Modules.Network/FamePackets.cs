// The fame ranking packets of the map server. Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/clif.cpp:20253-20286 clif_parse_ranklist (CZ_REQ_RANKING; the answer is built in Core/Social/Fame.cs)
//  - src/map/clif.cpp:13548-13559 clif_parse_SolveCharName (CZ_REQNAME_BYGID2), src/map/map.cpp:2137-2163
//    map_reqnickdb, src/map/clif.cpp:7054-7067 clif_solved_charname (ZC_ACK_REQNAME_BYGID2: flag 3 found, 2 not).
//    ZC_ACK_RANKING2 sends character ids; the client asks their names with this packet.
// map_reqnickdb asks the char server (chrif_searchcharid -> char_loadName) for a character not online; here that is a
// read of the `char` table. Left out: the nick_db cache of names already asked for.
using RoServer.Bootstrap;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

internal static class FamePackets
{
    /// <summary>Adds the routes (MapServer.Routes.cs). loadName reads the name of a character that is not online.</summary>
    public static void Register(MapPacketRouter r, GameWorld world, Func<int, Task<string>> loadName) => r
        .OnMapActor(CzReqRanking.PacketId, JobGuard.OnMap, c =>
        {
            var type = CzReqRanking.Decode(c.Bytes).Type;
            return _ => Core.Social.Fame.RequestRanking(c.Player, world.Data, world.Fame, type);
        })
        .OnConnection(CzReqnameBygid2.PacketId, RouteGate.OnMap, async c =>
        {
            var charId = (int)CzReqnameBygid2.Decode(c.Bytes).Cid;
            var name = world.OnlineByChar(charId)?.Character.Name ?? await loadName(charId);
            c.Player.Send(SolvedCharName(charId, name));
        });

    /// <summary>clif_solved_charname: flag 3 with a name, 2 without (PACKETVER &gt;= 20180221).</summary>
    public static ZcAckReqnameBygid2 SolvedCharName(int charId, string name)
    {
        var raw = System.Text.Encoding.Latin1.GetBytes(name);
        return new ZcAckReqnameBygid2
        {
            Flag = (ushort)(name.Length > 0 ? 3 : 2), Cid = (uint)charId, Name = raw.Length > 23 ? raw[..23] : raw,
        };
    }
}
