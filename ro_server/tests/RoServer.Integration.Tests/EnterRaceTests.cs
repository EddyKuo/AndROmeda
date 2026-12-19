// A packet the client sends right after CZ_NOTIFY_ACTORINIT must not be lost. rathena runs clif_parse_LoadEndAck in
// one go, so the next packet always finds the player on the map; ro_server runs it as a map job while the connection
// keeps reading (Host/Network/MapServer.cs Session.LoadEndPending lets such packets through to the same queue).
using System.Buffers.Binary;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection.Name)]
public sealed class EnterRaceTests(ServerFixture f)
{
    [Fact]
    public async Task PacketRightAfterActorInitIsNotDropped()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191, 0);
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var zone = await c.SelectAsync(0);
        c.Map = new TestConnection(PacketLengths.Load(f.LengthsFile));
        await c.Map.ConnectAsync(zone.Ip, zone.Port);
        await c.Map.SendAsync(new CzEnter2 { Aid = c.Aid, Gid = zone.Cid, AuthCode = c.Accept!.LoginId1, ClientTime = 0, Sex = c.Accept.Sex });
        await c.Map.ExpectAsync(ZcAcceptEnter.PacketId);
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        // ACTORINIT and the next request back to back, before any entry packet came back
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.SendAsync(new CzReqEmotion { EmotionType = 5 });
        // a new novice has NV_BASIC 0, so clif_parse_Emotion refuses it with basic_skill_check on (clif.cpp:11638, 11667):
        // clif_skill_fail(sd, 1, USESKILL_FAIL_LEVEL, 1). Before router3 the basic skill check was missing and this
        // expected ZC_EMOTION; either answer shows the packet was not dropped.
        var fail = ZcAckTouseskill.Decode(await c.Map.ExpectAsync(ZcAckTouseskill.PacketId));
        Assert.Equal((1, 1, 0), ((int)fail.SkillId, fail.Btype, (int)fail.Cause));
    }

    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact] // clif_parse (clif.cpp:25788-25795): while sd->prev == nullptr only clif_parse_LoadEndAck runs
    public async Task BeforeActorInitOnlyActorInitIsAnswered()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191, 0);
        await using var c = new TestClient(f);
        Assert.Null(await c.LoginAsync(user, "secret"));
        await c.EnterCharAsync();
        var zone = await c.SelectAsync(0);
        c.Map = new TestConnection(PacketLengths.Load(f.LengthsFile));
        await c.Map.ConnectAsync(zone.Ip, zone.Port);
        await c.Map.SendAsync(new CzEnter2 { Aid = c.Aid, Gid = zone.Cid, AuthCode = c.Accept!.LoginId1, ClientTime = 0, Sex = c.Accept.Sex });
        await c.Map.ExpectAsync(ZcAcceptEnter.PacketId);
        await c.Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        // the loading screen: clif_parse_TickSend, clif_parse_dull and clif_parse_blocking_playcancel are all dropped
        await c.Map.SendAsync(new CzRequestTime2 { ClientTime = 1 });
        await c.Map.SendAsync(new CzPingLive());
        await c.Map.SendAsync(new CzBlockingPlayCancel());
        var loading = await c.Map.DrainAsync(0.5);
        Assert.DoesNotContain(loading, p => Id(p) is ZcNotifyTime.PacketId or ZcPingLive.PacketId or ZcNotifyActorinit.PacketId);

        // ACTORINIT and the load confirm back to back: clif_loadConfirm's ZC_NOTIFY_ACTORINIT comes after what
        // clif_parse_LoadEndAck sent (ZC_MAPPROPERTY_R2 among it), as rathena runs LoadEndAck to the end first
        await c.Map.SendAsync(new CzNotifyActorinit());
        await c.Map.SendAsync(new CzBlockingPlayCancel());
        await c.Map.ExpectAsync(ZcNotifyActorinit.PacketId);
        var ids = c.Map.Received.Select(Id).ToList();
        Assert.InRange(ids.IndexOf(ZcMappropertyR2.PacketId), 0, ids.IndexOf(ZcNotifyActorinit.PacketId) - 1);

        // on the map: the time is answered, CZ_PING_LIVE is not (clif_parse_dull, clif_packetdb.hpp:1944)
        await c.Map.SendAsync(new CzPingLive());
        await c.Map.SendAsync(new CzRequestTime2 { ClientTime = 2 });
        await c.Map.ExpectAsync(ZcNotifyTime.PacketId);
        await c.Map.DrainAsync(0.3);
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcPingLive.PacketId);
    }
}
