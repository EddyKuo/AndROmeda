// One client connection: splits the byte stream into packets with the
// PACKETVER 20260219 length table and hands each to a handler, one at a
// time. Sends are queued and written in order by one writer task.
//
// Back pressure (Wave 0 P0-2) follows rathena src/common/socket.cpp:866-870 (commit 1c33058, GPL-3.0): a client
// connection whose unsent data would pass WFIFO_MAX (1 MB, socket.cpp:266) is closed (set_eof). One big answer, a storage
// list, may wait on top of that (SendBulk).
// Each write has a time limit, and after the connection closes what is still queued (a refusal or a kick packet sent
// just before Close) gets one more time limit to go out; so a peer that stops reading cannot hold RunAsync's finally
// (and MapServer's LeaveAsync, the logout save) forever.
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Threading.Channels;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed class PacketConnection : IAsyncDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly PacketLengths _lengths;
    private readonly Channel<byte[]> _outbox = Channel.CreateUnbounded<byte[]>(new UnboundedChannelOptions { SingleReader = true });
    private readonly CancellationTokenSource _closed = new();
    private readonly CancellationToken _closedToken; // kept: _closed is disposed when RunAsync ends
    /// <summary>Stops the writer: a write failed, or the flush after closing ran out of time.</summary>
    private readonly CancellationTokenSource _abort = new();
    private static int _nextId;
    private readonly int _maxQueuedBytes;
    private readonly TimeSpan _writeTimeout;
    /// <summary>The order of the queue and the byte counts below belong together.</summary>
    private readonly Lock _sendGate = new();
    private long _queuedBytes;
    /// <summary>Unsent bytes of the bulk answer in the queue (SendBulk) and of what was queued before it.</summary>
    private long _bulkBytes, _beforeBulk;
    private readonly TimeProvider _clock;
    private long _wdataTick; // create_session (socket.cpp:740)

    /// <summary>WFIFO_MAX (socket.cpp:266): the most unsent bytes a client connection may have.</summary>
    public const int WfifoMax = 1024 * 1024;
    /// <summary>How long one write may wait for the peer before the connection is closed.</summary>
    public static readonly TimeSpan DefaultWriteTimeout = TimeSpan.FromSeconds(15);

    /// <param name="maxQueuedBytes">Unsent bytes past which the connection is closed (WFIFO_MAX).</param>
    /// <param name="writeTimeout">Time limit of one write (DefaultWriteTimeout).</param>
    /// <param name="clock">time(nullptr) of wdata_tick: the world's wall clock (the system clock by default).</param>
    public PacketConnection(TcpClient client, PacketLengths lengths, int maxQueuedBytes = WfifoMax, TimeSpan? writeTimeout = null,
        TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _wdataTick = _clock.GetUtcNow().ToUnixTimeSeconds();
        _maxQueuedBytes = maxQueuedBytes;
        _writeTimeout = writeTimeout ?? DefaultWriteTimeout;
        _client = client;
        _client.NoDelay = true;
        _stream = client.GetStream();
        _lengths = lengths;
        Id = Interlocked.Increment(ref _nextId);
        Remote = client.Client.RemoteEndPoint?.ToString() ?? "?";
        _closedToken = _closed.Token;
    }

    public int Id { get; }
    public string Remote { get; }
    public CancellationToken Closed => _closedToken;
    public bool IsClosed => _closed.IsCancellationRequested;
    /// <summary>Bytes queued and not written to the socket yet.</summary>
    public long QueuedBytes => Interlocked.Read(ref _queuedBytes);

    /// <summary>
    /// session[fd]->wdata_tick: last_tick (time(nullptr), Unix seconds, socket.cpp:952) when the connection was made
    /// (socket.cpp:740) and after each write that sent something (send_from_fifo, socket.cpp:436-438).
    /// </summary>
    public long LastWriteUnixSeconds => Interlocked.Read(ref _wdataTick);

    /// <summary>Optional trace: (direction, bytes) for every packet.</summary>
    public Action<string, byte[]>? Trace { get; set; }

    public void Send(IPacket packet) => SendRaw(packet.Encode());

    public void SendRaw(byte[] bytes)
    {
        if (IsClosed) return;
        Trace?.Invoke("s2c", bytes);
        // WFIFOSET: "s->wdata_size+len > WFIFO_MAX" -> set_eof (socket.cpp:866-870)
        bool full;
        lock (_sendGate)
        {
            full = _queuedBytes - _bulkBytes + bytes.Length > _maxQueuedBytes;
            if (!full && _outbox.Writer.TryWrite(bytes)) _queuedBytes += bytes.Length;
        }
        if (full) CloseFull();
    }

    /// <summary>
    /// Queues the packets of one answer with nothing between them. One that does not fit under the limit is taken all the
    /// same while no other such answer waits, and does not count against the limit for what is sent after it: a storage of
    /// 20,000 equipments is 1.4 MB, more than WFIFO_MAX (rathena's storage has 600 at most). A second one that does not fit
    /// closes the connection as SendRaw does, so a peer that stops reading holds one of them at most. Code review R8-1.
    /// </summary>
    public void SendBulk(IReadOnlyList<IPacket> packets)
    {
        if (IsClosed) return;
        var parts = packets.Select(p => p.Encode()).ToList();
        if (Trace is { } trace)
            foreach (var part in parts) trace("s2c", part);
        long total = parts.Sum(p => (long)p.Length);
        bool full;
        lock (_sendGate)
        {
            var over = _queuedBytes - _bulkBytes + total > _maxQueuedBytes;
            full = over && _bulkBytes > 0;
            if (!full)
            {
                if (over) (_beforeBulk, _bulkBytes) = (_queuedBytes, total);
                foreach (var part in parts)
                    if (_outbox.Writer.TryWrite(part)) _queuedBytes += part.Length;
            }
        }
        if (full) CloseFull();
    }

    private void CloseFull()
    {
        Console.Error.WriteLine($"conn {Id} {Remote}: more than {_maxQueuedBytes} bytes waiting to be sent; closing");
        Close();
    }

    /// <summary>The first count bytes of the queue went out.</summary>
    private void Written(long count)
    {
        lock (_sendGate)
        {
            _queuedBytes -= count;
            var before = Math.Min(count, _beforeBulk);
            _beforeBulk -= before;
            _bulkBytes -= Math.Min(count - before, _bulkBytes);
        }
    }

    public void Close()
    {
        try { _closed.Cancel(); }
        catch (ObjectDisposedException) { } // RunAsync has ended: the connection is closed already
    }

    /// <summary>Reads packets until the peer closes or Close is called.</summary>
    public async Task RunAsync(Func<byte[], Task> onPacket)
    {
        var writer = WriteLoop();
        var buffer = new byte[64 * 1024];
        var filled = 0;
        try
        {
            while (!IsClosed)
            {
                if (filled == buffer.Length) Array.Resize(ref buffer, buffer.Length * 2);
                var n = await _stream.ReadAsync(buffer.AsMemory(filled), _closed.Token);
                if (n == 0) break;
                filled += n;
                var offset = 0;
                while (filled - offset >= 2)
                {
                    var id = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(offset));
                    var size = _lengths.Get(id) ?? throw new ProtocolException($"unknown packet 0x{id:x4}");
                    if (size == -1)
                    {
                        if (filled - offset < 4) break;
                        size = BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(offset + 2));
                        if (size < 4) throw new ProtocolException($"0x{id:x4}: length {size}");
                    }
                    if (filled - offset < size) break;
                    var packet = buffer.AsSpan(offset, size).ToArray();
                    offset += size;
                    Trace?.Invoke("c2s", packet);
                    await onPacket(packet);
                    if (IsClosed) break;
                }
                Buffer.BlockCopy(buffer, offset, buffer, 0, filled - offset);
                filled -= offset;
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        catch (ProtocolException e)
        {
            Console.Error.WriteLine($"conn {Id} {Remote}: {e.Message}; closing");
        }
        finally
        {
            _closed.Cancel();
            _outbox.Writer.TryComplete();
            _abort.CancelAfter(_writeTimeout); // what is queued gets this long to go out
            try { await writer; } catch { /* peer gone */ }
            _client.Dispose();
            // code review round 4, R4-2: the CancelAfter timer above went with the CTS only 15 s later otherwise
            _abort.Dispose();
            _closed.Dispose();
        }
    }

    /// <summary>The time limit of the write in progress: one per connection, reset after each write (R4-2).</summary>
    private CancellationTokenSource? _writeLimit;

    /// <summary>The most bytes of queued packets joined into one socket write (a bigger packet goes out alone).</summary>
    public const int MaxBatchBytes = 16 * 1024;

    private async Task WriteLoop()
    {
        _writeLimit = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token);
        var reader = _outbox.Reader;
        byte[]? batch = null;
        try
        {
            while (await reader.WaitToReadAsync().ConfigureAwait(false))
            {
                if (_abort.IsCancellationRequested) return;
                // Everything queued so far goes out in one write, in order (rathena fills the session's WFIFO and sends it in
                // one go, socket.cpp send_shortlist). One send per packet was a third of the server's CPU with 200 bots.
                if (!reader.TryRead(out var first)) continue;
                ReadOnlyMemory<byte> bytes = first;
                if (first.Length < MaxBatchBytes && reader.TryPeek(out var peek) && peek.Length <= MaxBatchBytes - first.Length)
                {
                    batch ??= new byte[MaxBatchBytes];
                    first.CopyTo(batch, 0);
                    var length = first.Length;
                    while (reader.TryPeek(out var next) && next.Length <= batch.Length - length && reader.TryRead(out next))
                    {
                        next.CopyTo(batch, length);
                        length += next.Length;
                    }
                    bytes = batch.AsMemory(0, length);
                }
                _writeLimit.CancelAfter(_writeTimeout);
                try { await _stream.WriteAsync(bytes, _writeLimit.Token); }
                catch (Exception) { _closed.Cancel(); _abort.Cancel(); return; }
                Written(bytes.Length);
                if (bytes.Length > 0) Interlocked.Exchange(ref _wdataTick, _clock.GetUtcNow().ToUnixTimeSeconds());
                // TryReset stops the timer; it fails only once the source was cancelled (the time ran out just after the
                // write, or _abort), and then a new one is made
                if (!_writeLimit.TryReset())
                {
                    _writeLimit.Dispose();
                    _writeLimit = CancellationTokenSource.CreateLinkedTokenSource(_abort.Token);
                }
            }
        }
        finally { _writeLimit.Dispose(); }
    }

    public ValueTask DisposeAsync()
    {
        Close();
        return ValueTask.CompletedTask;
    }
}

/// <summary>Accepts connections on one port and runs a handler per connection.</summary>
/// <param name="trace">The MCP packet trace (Mcp/PacketTrace.cs); every connection reports to it.</param>
/// <param name="clock">The wall clock of the connections' wdata_tick.</param>
/// <remarks>
/// Code review R7-4: Start binds the port synchronously, so a port that is taken fails before any listener accepts
/// (StartAll releases the ports already bound). R7-3: when stop comes, accepting ends, every open connection is closed
/// and its handler (the map server's LeaveAsync with the logout save) is awaited, up to DrainTimeout, before RunAsync
/// returns; so the final save of GameServer runs after the players' last packets.
/// </remarks>
public sealed class PacketListener(string name, string bindIp, int port, PacketLengths lengths, Func<PacketConnection, Task> handle,
    PacketTrace? trace = null, TimeProvider? clock = null)
{
    /// <summary>How long a stop waits for the handlers of the open connections.</summary>
    public static readonly TimeSpan DefaultDrainTimeout = TimeSpan.FromSeconds(30);

    private TcpListener? _listener;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, (PacketConnection Conn, Task Handler)> _open = new();

    public string Name => name;
    public TimeSpan DrainTimeout { get; init; } = DefaultDrainTimeout;
    /// <summary>The bound port (the one asked for, or the one the OS gave for 0); 0 before Start.</summary>
    public int Port => (_listener?.LocalEndpoint as System.Net.IPEndPoint)?.Port ?? 0;
    /// <summary>Connections whose handler has not ended.</summary>
    public int OpenConnections => _open.Count;

    /// <summary>Binds the port; throws (SocketException) when it cannot.</summary>
    public void Start()
    {
        if (_listener is not null) return;
        var listener = new TcpListener(System.Net.IPAddress.Parse(bindIp), port);
        listener.Start();
        _listener = listener;
        Console.WriteLine($"{name} listening on {bindIp}:{Port}");
    }

    /// <summary>Releases the port of a listener that was started and will not run.</summary>
    public void Stop()
    {
        _listener?.Stop();
        _listener = null;
    }

    /// <summary>Binds every port, or none: on a failure the ones bound are released and the failure is thrown.</summary>
    public static void StartAll(IReadOnlyList<PacketListener> listeners)
    {
        try
        {
            foreach (var l in listeners) l.Start();
        }
        catch
        {
            foreach (var l in listeners) l.Stop();
            throw;
        }
    }

    public async Task RunAsync(CancellationToken stop)
    {
        Start();
        var listener = _listener!;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var client = await listener.AcceptTcpClientAsync(stop);
                var conn = new PacketConnection(client, lengths, clock: clock);
                if (trace is not null) conn.Trace = trace.Tap(name, conn.Id);
                // registered before it starts, so the drain below sees it; not tied to stop, so it always runs to its end
                var run = new Task<Task>(() => HandleOneAsync(conn));
                _open[conn.Id] = (conn, run.Unwrap());
                run.Start(TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            listener.Stop();
            _listener = null;
            await DrainAsync();
        }
    }

    private async Task HandleOneAsync(PacketConnection conn)
    {
        try { await handle(conn); }
        catch (Exception e) { Console.Error.WriteLine($"{name} conn {conn.Id}: {e}"); conn.Close(); }
        finally
        {
            trace?.Closed(name, conn.Id);
            _open.TryRemove(conn.Id, out _);
        }
    }

    /// <summary>Closes every open connection and waits for their handlers, up to DrainTimeout.</summary>
    private async Task DrainAsync()
    {
        var open = _open.Values.ToList();
        if (open.Count == 0) return;
        foreach (var (conn, _) in open) conn.Close();
        try { await Task.WhenAll(open.Select(o => o.Handler)).WaitAsync(DrainTimeout); }
        catch (TimeoutException)
        {
            Console.Error.WriteLine($"{name}: {_open.Count} connections still closing after {DrainTimeout.TotalSeconds:0} s; stopping without them");
        }
    }
}
