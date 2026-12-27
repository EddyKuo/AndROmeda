// Code review round 4 (docs/9-archive/91-plans/918-code-review-and-refactor-plan.md §2.3), R4-2: PacketConnection made a
// linked CancellationTokenSource with its own timer for every packet written, and left _abort (with the 15 s
// CancelAfter timer of RunAsync's finally) and _closed undisposed when the connection ended.
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

public sealed class PacketConnectionWriteLimitTests
{
    private static T Field<T>(PacketConnection conn, string name) =>
        (T)typeof(PacketConnection).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(conn)!;

    [Fact]
    public async Task OneWriteLimitServesEveryPacketAndTheSourcesAreDisposedAtTheEnd()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var peer = new TcpClient();
            var accept = listener.AcceptTcpClientAsync();
            await peer.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            var conn = new PacketConnection(await accept, new PacketLengths());
            var run = conn.RunAsync(_ => Task.CompletedTask);
            var packet = new byte[] { 0x7f, 0x00, 1, 2, 3, 4 }; // any bytes: the peer only counts them
            var stream = peer.GetStream();
            var buffer = new byte[packet.Length * 200];

            async Task ReadAsync(int bytes)
            {
                for (var got = 0; got < bytes;)
                    got += await stream.ReadAsync(buffer.AsMemory(got, bytes - got)).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            }

            conn.SendRaw(packet);
            await ReadAsync(packet.Length);
            var limit = Field<CancellationTokenSource>(conn, "_writeLimit");
            for (var i = 0; i < 200; i++) conn.SendRaw(packet);
            await ReadAsync(packet.Length * 200);
            // the peer can have the last bytes just before the writer counts them off
            for (var i = 0; conn.QueuedBytes != 0 && i < 100; i++) await Task.Delay(50);
            Assert.Equal(0, conn.QueuedBytes);
            Assert.Same(limit, Field<CancellationTokenSource>(conn, "_writeLimit")); // before R4-2: a new source per packet

            peer.Close(); // the peer goes: RunAsync ends
            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
            Assert.Throws<ObjectDisposedException>(() => Field<CancellationTokenSource>(conn, "_abort").Token);
            Assert.Throws<ObjectDisposedException>(() => Field<CancellationTokenSource>(conn, "_closed").Token);
            Assert.True(conn.IsClosed);
            Assert.True(conn.Closed.IsCancellationRequested);
            conn.Close(); // after the end: no ObjectDisposedException
            conn.SendRaw(packet);
        }
        finally { listener.Stop(); }
    }
}
