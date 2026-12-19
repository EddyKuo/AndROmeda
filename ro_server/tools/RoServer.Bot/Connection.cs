// One TCP connection of a bot: whole packets in (cut with the length table by the
// shared PacketFramer, tools/RoServer.Tooling), encoded packets out. Sends may come from the bot's action loop and from its
// packet handler at the same time, so they are serialised.
using RoServer.Protocol;
using RoServer.Tooling;
using System.Net.Sockets;

namespace RoServer.Bot;

public sealed class Connection : IAsyncDisposable
{
    private readonly TcpClient _tcp = new() { NoDelay = true };
    private readonly SemaphoreSlim _send = new(1, 1);
    private readonly PacketFramer _framer;
    private readonly byte[] _chunk = new byte[65536];
    private NetworkStream _stream = null!;

    public Connection(PacketLengths lengths) => _framer = new PacketFramer(lengths, unknown: UnknownPacket.Throw);

    public async Task ConnectAsync(string host, int port, CancellationToken ct)
    {
        await _tcp.ConnectAsync(host, port, ct);
        _stream = _tcp.GetStream();
    }

    public async Task SendAsync(IPacket packet, CancellationToken ct = default)
    {
        var bytes = packet.Encode();
        await _send.WaitAsync(ct);
        try { await _stream.WriteAsync(bytes, ct); }
        finally { _send.Release(); }
    }

    /// <summary>count bytes without a packet id (the char server's leading account id).</summary>
    public async Task<byte[]> ReadRawAsync(int count, CancellationToken ct)
    {
        byte[] raw;
        while (!_framer.TryTakeRaw(count, out raw))
            if (!await FillAsync(ct)) throw new EndOfStreamException("server closed the connection");
        return raw;
    }

    /// <summary>The next whole packet; null when the server closed the connection.</summary>
    public async Task<byte[]?> NextAsync(CancellationToken ct)
    {
        while (true)
        {
            if (_framer.TryRead(out var frame)) return frame.Bytes;
            if (!await FillAsync(ct)) return null;
        }
    }

    /// <summary>Reads until a packet with this id arrives (others are handed to skipped).</summary>
    public async Task<byte[]> ExpectAsync(ushort id, CancellationToken ct, Action<byte[]>? skipped = null)
    {
        while (true)
        {
            var p = await NextAsync(ct) ?? throw new EndOfStreamException($"closed while waiting for 0x{id:x4}");
            if ((p[0] | (p[1] << 8)) == id) return p;
            skipped?.Invoke(p);
        }
    }

    private async Task<bool> FillAsync(CancellationToken ct)
    {
        var n = await _stream.ReadAsync(_chunk, ct);
        if (n == 0) return false;
        _framer.Append(_chunk.AsSpan(0, n));
        return true;
    }

    public ValueTask DisposeAsync()
    {
        _tcp.Dispose();
        _send.Dispose();
        return ValueTask.CompletedTask;
    }
}
