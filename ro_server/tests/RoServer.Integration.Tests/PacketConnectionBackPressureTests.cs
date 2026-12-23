// Wave 0 P0-2 (918-code-review-and-refactor-plan.md §2): a peer that stops reading. The server side of a loopback socket
// is a PacketConnection; the client side never reads, so the kernel buffers fill and the writer blocks for good.
using System.Net;
using System.Net.Sockets;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

public sealed class PacketConnectionBackPressureTests
{
    private static async Task<(PacketConnection Conn, TcpClient Peer, TcpListener Listener)> PairAsync(int maxQueuedBytes, TimeSpan writeTimeout)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var peer = new TcpClient { ReceiveBufferSize = 4096 };
        var accept = listener.AcceptTcpClientAsync();
        await peer.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
        var server = await accept;
        server.SendBufferSize = 4096;
        return (new PacketConnection(server, new PacketLengths(), maxQueuedBytes, writeTimeout), peer, listener);
    }

    private static readonly byte[] Chunk = new byte[64 * 1024];

    [Fact]
    public async Task MoreThanWfifoMaxWaitingClosesTheConnection()
    {
        var (conn, peer, listener) = await PairAsync(PacketConnection.WfifoMax, TimeSpan.FromSeconds(1));
        using var _ = peer;
        try
        {
            var run = conn.RunAsync(_ => Task.CompletedTask);
            long sent = 0;
            while (!conn.IsClosed && sent < 256L * 1024 * 1024) // a peer that never reads: far more than any socket buffer
            {
                conn.SendRaw(Chunk);
                sent += Chunk.Length;
            }
            Assert.True(conn.IsClosed);
            Assert.True(conn.QueuedBytes <= PacketConnection.WfifoMax);
            // RunAsync ends: the flush of what is left has one write time limit
            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))));
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task AWriteStuckOnAPeerThatStoppedReadingDoesNotHoldTheClose()
    {
        // no queue limit here: only the write time limit can free the writer
        var (conn, peer, listener) = await PairAsync(int.MaxValue, TimeSpan.FromSeconds(1));
        using var _ = peer;
        try
        {
            var run = conn.RunAsync(_ => Task.CompletedTask);
            // fill the kernel buffers until the queue grows: the writer is then waiting on the peer
            for (var i = 0; i < 16 * 1024 && conn.QueuedBytes < 512 * 1024; i++) conn.SendRaw(Chunk);
            Assert.True(conn.QueuedBytes >= 512 * 1024);
            conn.Close();
            // before Wave 0 the write had no token and no time limit: RunAsync's finally waited on it forever
            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(30))));
        }
        finally { listener.Stop(); }
    }

    /// <summary>A storage list of 20,000 equipments as Storage.SendList makes it: 23 item packets, 1.4 MB.</summary>
    private static List<IPacket> BigList() =>
    [
        new ZcInventoryStart { InvType = 2, InvName = "Storage"u8.ToArray() },
        .. Enumerable.Range(1, 20_000).Select(i => new EquipitemInfo { Index = (short)i, Itid = 1201, OptionData = [new(), new(), new(), new(), new()] })
            .Chunk(900).Select(part => new ZcInventoryItemlistEquip { InvType = 2, Items = [.. part] }),
        new ZcInventoryEnd { InvType = 2, Flag = 0 },
    ];

    [Fact] // code review R8-1
    public async Task ABigStorageListReachesASlowReaderWholeAndInOrder()
    {
        var (conn, peer, listener) = await PairAsync(PacketConnection.WfifoMax, TimeSpan.FromSeconds(10));
        using var _ = peer;
        try
        {
            var list = BigList();
            var before = new byte[100];
            var after = new byte[300];
            after[0] = 7;
            byte[] expected = [.. before, .. list.SelectMany(p => p.Encode()), .. after];
            Assert.True(expected.Length > PacketConnection.WfifoMax);
            conn.SendRaw(before);
            conn.SendBulk(list);
            conn.SendRaw(after); // what follows has the limit to itself
            Assert.False(conn.IsClosed);
            var run = conn.RunAsync(_ => Task.CompletedTask);
            var got = new byte[expected.Length];
            var stream = peer.GetStream();
            for (var n = 0; n < got.Length;)
            {
                n += await stream.ReadAsync(got.AsMemory(n, Math.Min(64 * 1024, got.Length - n))).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
                await Task.Delay(5); // slower than the server queues
            }
            Assert.Equal(expected, got);
            for (var wait = 0; conn.QueuedBytes != 0 && wait < 100; wait++) await Task.Delay(50);
            Assert.Equal(0, conn.QueuedBytes);
            Assert.False(conn.IsClosed);

            // the first one went out: another may follow, and the limit for the rest is the old one again
            conn.SendBulk(list);
            Assert.False(conn.IsClosed);
            peer.Close();
            await run.WaitAsync(TimeSpan.FromSeconds(30));
        }
        finally { listener.Stop(); }
    }

    [Fact]
    public async Task AWaitingBigListDoesNotLiftTheLimitForAnythingElse()
    {
        for (var second = 0; second < 2; second++)
        {
            var (conn, peer, listener) = await PairAsync(PacketConnection.WfifoMax, TimeSpan.FromSeconds(1));
            using var _ = peer;
            try
            {
                var list = BigList();
                conn.SendBulk(list); // no writer runs yet: all of it waits
                var held = conn.QueuedBytes;
                for (var sent = 0; sent < PacketConnection.WfifoMax; sent += Chunk.Length) conn.SendRaw(Chunk);
                Assert.False(conn.IsClosed);
                Assert.Equal(held + PacketConnection.WfifoMax, conn.QueuedBytes);
                if (second == 0) conn.SendRaw(new byte[1]);
                else conn.SendBulk(list);
                Assert.True(conn.IsClosed);
                Assert.Equal(held + PacketConnection.WfifoMax, conn.QueuedBytes);
            }
            finally { listener.Stop(); }
        }
    }
}
