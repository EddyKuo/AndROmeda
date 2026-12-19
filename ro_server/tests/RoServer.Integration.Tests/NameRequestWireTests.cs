// clif_parse_GetCharNameRequest (rathena src/map/clif.cpp:11470-11481, commit 1c33058): a unit past AREA_SIZE
// (check_distance_bl, the larger of dx and dy) gets no answer, and -own id is the player's own name (disguises).
using System.Buffers.Binary;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection8.Name)]
public sealed class NameRequestWireTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public async Task NamesPastTheAreaAreNotAnsweredAndMinusOwnIdIsTheOwnName()
    {
        const int x = 156, y = 191;
        var user = await f.NewAccountWithCharAsync("prontera", x, y);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.5);

        static int Dist(RoServer.Core.Units.Npc n) => Math.Max(Math.Abs(n.X - x), Math.Abs(n.Y - y));
        var npcs = f.Server.World.Npcs.OnMap("prontera").ToList();
        var near = npcs.First(n => Dist(n) <= 10);
        var far = npcs.First(n => Dist(n) is > 14 and < 60);

        c.Map.Received.Clear();
        await c.Map.SendAsync(new CzReqname { Aid = (uint)far.Id });
        await c.Map.SendAsync(new CzReqname { Aid = (uint)near.Id });
        var got = ZcAckReqnameallNpc.Decode(await c.Map.ExpectAsync(ZcAckReqnameallNpc.PacketId));
        Assert.Equal(near.Id, got.Gid); // the far one, asked first, got nothing (both run in order on the map queue)

        await c.Map.SendAsync(new CzReqname { Aid = unchecked((uint)-(int)c.Aid) });
        var own = ZcAckReqnameall2.Decode(await c.Map.ExpectAsync(ZcAckReqnameall2.PacketId));
        Assert.Equal((int)c.Aid, (int)own.Gid);
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcAckReqnameallNpc.PacketId && ZcAckReqnameallNpc.Decode(p).Gid == far.Id);
    }
}
