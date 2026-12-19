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
}
