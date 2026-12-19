// 2026-12-18 load run (docs/4-status/43-testing/439-ro-server-local-gates.md, 2026-12-18 負載量測): PacketConnection joins the packets queued for a
// connection into one socket write. The bytes must come out exactly as queued, in order, also around a packet bigger
// than one batch.
using System.Net;
using System.Net.Sockets;
using RoServer.Modules.Network;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

public sealed class PacketConnectionBatchTests
{
    [Fact]
    public async Task QueuedPacketsArriveInOrderAndIntactWhenWrittenTogether()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var peer = new TcpClient();
            var accept = listener.AcceptTcpClientAsync();
            await peer.ConnectAsync(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            var conn = new PacketConnection(await accept, new PacketLengths());
            var sent = new List<byte>();
            // queued before the writer runs, so they wait together: small ones, one bigger than a batch, then more
            var sizes = Enumerable.Range(0, 3000).Select(i => i == 1500 ? PacketConnection.MaxBatchBytes + 100 : 3 + i % 40).ToList();
            for (var i = 0; i < sizes.Count; i++)
            {
                var packet = new byte[sizes[i]];
                for (var b = 0; b < packet.Length; b++) packet[b] = (byte)(i * 7 + b);
                conn.SendRaw(packet);
                sent.AddRange(packet);
            }
            var run = conn.RunAsync(_ => Task.CompletedTask);
            var stream = peer.GetStream();
            var got = new byte[sent.Count];
            for (var n = 0; n < got.Length;)
                n += await stream.ReadAsync(got.AsMemory(n)).AsTask().WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(sent.ToArray(), got);
            for (var wait = 0; conn.QueuedBytes != 0 && wait < 100; wait++) await Task.Delay(50); // counted down after the write returns
            Assert.Equal(0, conn.QueuedBytes);
            peer.Close();
            Assert.Same(run, await Task.WhenAny(run, Task.Delay(TimeSpan.FromSeconds(10))));
        }
        finally { listener.Stop(); }
    }
}
