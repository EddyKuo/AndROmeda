// One TCP connection of the scenario player: whole packets in (cut with the
// length table by the shared PacketFramer, tools/RoServer.Tooling, read on a
// background task into a channel), encoded packets out.
// The char server's leading 4-byte account id is read before framing starts.
using System.Net.Sockets;
using System.Threading.Channels;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Diff;

public sealed class Link : IAsyncDisposable
{
    private readonly TcpClient _tcp = new() { NoDelay = true };
    private readonly PacketLengths _lengths;
    private readonly Channel<byte[]> _in = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private NetworkStream _stream = null!;
    private Task _reader = Task.CompletedTask;
    private readonly CancellationTokenSource _stop = new();

    public Link(PacketLengths lengths) => _lengths = lengths;

    /// <summary>The raw prefix (the char server's account id), when one was asked for.</summary>
    public byte[] Prefix { get; private set; } = [];

    public string? ReadError { get; private set; }

    public async Task ConnectAsync(string host, int port, int rawPrefix, CancellationToken ct)
    {
        await _tcp.ConnectAsync(host, port, ct);
        _stream = _tcp.GetStream();
        _reader = Task.Run(() => ReadLoopAsync(rawPrefix), CancellationToken.None);
    }

    public Task SendAsync(IPacket packet, CancellationToken ct) => _stream.WriteAsync(packet.Encode(), ct).AsTask();

    /// <summary>The next packet, or null on timeout; throws EndOfStreamException when the server closed.</summary>
    public async Task<byte[]?> NextAsync(TimeSpan timeout, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(timeout);
        try
        {
            if (await _in.Reader.WaitToReadAsync(t.Token) && _in.Reader.TryRead(out var p)) return p;
            throw new EndOfStreamException(ReadError ?? "server closed the connection");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
        catch (ChannelClosedException) { throw new EndOfStreamException(ReadError ?? "server closed the connection"); }
    }

    private async Task ReadLoopAsync(int rawPrefix)
    {
        var framer = new PacketFramer(_lengths, rawPrefix, UnknownPacket.Throw);
        var chunk = new byte[65536];
        try
        {
            while (true)
            {
                while (framer.TryRead(out var frame))
                {
                    if (frame.Kind == FrameKind.Raw) Prefix = frame.Bytes;
                    else _in.Writer.TryWrite(frame.Bytes);
                }
                var n = await _stream.ReadAsync(chunk, _stop.Token);
                if (n == 0) break;
                framer.Append(chunk.AsSpan(0, n));
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException e) { ReadError = e.Message; }
        catch (ObjectDisposedException) { }
        catch (InvalidDataException e) { ReadError = e.Message; }
        finally { _in.Writer.TryComplete(); }
    }

    public async ValueTask DisposeAsync()
    {
        _stop.Cancel();
        _tcp.Dispose();
        try { await _reader; } catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        _stop.Dispose();
    }
}
