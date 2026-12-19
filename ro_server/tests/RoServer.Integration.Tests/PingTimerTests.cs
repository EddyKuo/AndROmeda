// clif_ping_timer / clif_ping_timer_sub / clif_ping (rathena src/map/clif.cpp:22477-22517, started at 25885-25891,
// commit 1c33058): MapServer.PingTimerAsync, PingIdle and PingDue.
using System.Buffers.Binary;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection4.Name)]
public sealed class PingTimerTests(ServerFixture f)
{
    private static ushort Id(byte[] p) => BinaryPrimitives.ReadUInt16LittleEndian(p);

    [Fact]
    public void TheIdleTestIsRathenasSecondsPlusPingTimeAgainstMilliseconds()
    {
        const long unixNow = 1_766_000_000; // wdata_tick: time(nullptr)
        Assert.False(MapServer.PingDue(unixNow, 20, 60_000)); // a minute of tick: never, however long the connection was quiet
        Assert.False(MapServer.PingDue(unixNow, 20, unixNow + 20));
        Assert.True(MapServer.PingDue(unixNow, 20, unixNow + 21)); // once the tick passes the Unix time, always
        Assert.True(MapServer.PingDue(0, 20, 21)); // a listening socket's wdata_tick 0 (socket.cpp:599)
    }

    [Fact]
    public async Task PlayersGetZcPingLiveWhenTheTestHolds()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 156, 191);
        await using var c = new TestClient(f);
        await c.EnterMapAsync(user);
        await c.Map!.DrainAsync(0.3);

        // the server's tick is milliseconds since it started, far below the Unix time: nobody is pinged
        Assert.Equal(0, f.Server.Map.PingIdle(f.Server.World.Clock.NowMs));
        await c.Map.DrainAsync(0.3);
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcPingLive.PacketId);

        // a tick past the Unix time (rathena's gettick() after some 20.5 days of host uptime): everyone is
        Assert.True(f.Server.Map.PingIdle(long.MaxValue) >= 1);
        await c.Map.ExpectAsync(ZcPingLive.PacketId);
        // the client's CZ_PING_LIVE answer is clif_parse_dull: nothing comes back
        await c.Map.SendAsync(new CzPingLive());
        c.Map.Received.Clear();
        await c.Map.DrainAsync(0.3);
        Assert.DoesNotContain(c.Map.Received, p => Id(p) == ZcPingLive.PacketId);
    }
}
