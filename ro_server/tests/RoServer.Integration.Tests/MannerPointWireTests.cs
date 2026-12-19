// rules47a: the client's right-click mute, CZ_REQ_GIVE_MANNER_POINT. Expected behaviour follows rathena (commit 1c33058),
// GPL-3.0: clif.cpp:15034-15060 (clif_parse_GMReqNoChat runs "@mute <value> <name>" through is_atcommand type 1),
// atcommand.cpp:7907-7942 (ACMD_FUNC(mute)).
using System.Buffers.Binary;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection7.Name)]
public sealed class MannerPointWireTests(ServerFixture f)
{
    private static ushort Id(byte[] b) => BinaryPrimitives.ReadUInt16LittleEndian(b);

    private async Task<(TestClient Client, Player Live)> EnterAsync(int x, int y, int group = 0)
    {
        var user = await f.NewAccountWithCharAsync("prontera", x, y, group);
        var c = new TestClient(f);
        await c.EnterMapAsync(user);
        return (c, f.Server.World.OnlineByChar((int)c.CharList!.Characters[0].Gid)!);
    }

    [Fact]
    public async Task TheRightClickMuteRunsTheMuteCommand()
    {
        var (gm, _) = await EnterAsync(148, 140, group: 99);
        await using var _gm = gm;
        var (pl, target) = await EnterAsync(149, 140);
        await using var _pl = pl;
        var (other, _) = await EnterAsync(150, 140);
        await using var _other = other;
        await gm.Map!.DrainAsync(0.5);

        // type 1: @mute 5 <name>
        await gm.Map.SendAsync(new CzReqGiveMannerPoint { Aid = pl.Aid, Type = 1, Point = 5 });
        Assert.Equal(0u, ZcAckGiveMannerPoint.Decode(await gm.Map.ExpectAsync(ZcAckGiveMannerPoint.PacketId)).Result);
        await TestWait.Until(() => target.Character.Manner == -5);

        // type 2 (self mute) is ignored; a player without @mute gets nothing done either
        await gm.Map.SendAsync(new CzReqGiveMannerPoint { Aid = pl.Aid, Type = 2, Point = 5 });
        await other.Map!.SendAsync(new CzReqGiveMannerPoint { Aid = pl.Aid, Type = 1, Point = 7 });
        Assert.DoesNotContain(await gm.Map.DrainAsync(1), b => Id(b) == ZcAckGiveMannerPoint.PacketId);
        Assert.Equal(-5, target.Character.Manner);

        // type 0: the value turns negative, "@mute -5 <name>" gives the points back
        await gm.Map.SendAsync(new CzReqGiveMannerPoint { Aid = pl.Aid, Type = 0, Point = 5 });
        await gm.Map.ExpectAsync(ZcAckGiveMannerPoint.PacketId);
        await TestWait.Until(() => target.Character.Manner == 0);
    }
}
