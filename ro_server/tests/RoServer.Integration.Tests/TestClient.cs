// A scripted game client for tests and the load bot: speaks the same packets
// as ro_client (protocol/packets.yaml) over real sockets.
using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using System.Threading.Channels;
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

public sealed class TestConnection : IAsyncDisposable
{
    private readonly TcpClient _tcp = new() { NoDelay = true };
    private NetworkStream _stream = null!;
    private readonly PacketLengths _lengths;
    private readonly List<byte> _buffer = [];
    /// <summary>What the socket pump has read, in order. Timeouts only cancel the wait on this channel, never a socket
    /// read: on Windows a cancelled overlapped receive can surface as an IOException (WSA_OPERATION_ABORTED) instead of
    /// OperationCanceledException, which made full test runs fail now and then.</summary>
    private readonly Channel<byte[]> _chunks = Channel.CreateUnbounded<byte[]>();
    public List<byte[]> Received { get; } = [];

    public TestConnection(PacketLengths lengths) => _lengths = lengths;

    public async Task ConnectAsync(string host, int port)
    {
        await _tcp.ConnectAsync(host, port);
        _stream = _tcp.GetStream();
        _ = Task.Run(PumpAsync);
    }

    /// <summary>Reads the socket until it closes; the channel ends with the reason.</summary>
    private async Task PumpAsync()
    {
        var chunk = new byte[65536];
        try
        {
            while (true)
            {
                var n = await _stream.ReadAsync(chunk);
                if (n == 0) break;
                _chunks.Writer.TryWrite(chunk.AsSpan(0, n).ToArray());
            }
            _chunks.Writer.TryComplete(new EndOfStreamException("server closed the connection"));
        }
        catch (Exception e) { _chunks.Writer.TryComplete(e); }
    }

    public Task SendAsync(IPacket p) => _stream.WriteAsync(p.Encode()).AsTask();

    public async Task<byte[]> ReadRawAsync(int count, TimeSpan timeout)
    {
        using var cts = new CancellationTokenSource(timeout);
        while (_buffer.Count < count) await Fill(cts.Token);
        var raw = _buffer.GetRange(0, count).ToArray();
        _buffer.RemoveRange(0, count);
        return raw;
    }

    private async Task Fill(CancellationToken ct)
    {
        // what already arrived is taken without waiting (also when the time is up); a completed channel rethrows the
        // pump's reason (EndOfStreamException or the socket error)
        if (!_chunks.Reader.TryPeek(out _) && !await _chunks.Reader.WaitToReadAsync(ct))
            throw new EndOfStreamException("server closed the connection");
        while (_chunks.Reader.TryRead(out var chunk)) _buffer.AddRange(chunk);
    }

    /// <summary>Next whole packet, or null on timeout.</summary>
    public async Task<byte[]?> NextAsync(TimeSpan timeout)
    {
        // callers pass "until - now", which can be slightly negative under load; that is simply no time left
        using var cts = new CancellationTokenSource(timeout > TimeSpan.Zero ? timeout : TimeSpan.Zero);
        try
        {
            while (true)
            {
                if (_buffer.Count >= 2)
                {
                    var id = (ushort)(_buffer[0] | (_buffer[1] << 8));
                    var len = _lengths.Get(id) ?? throw new InvalidDataException($"unknown packet 0x{id:x4}");
                    if (len == -1 && _buffer.Count >= 4) len = _buffer[2] | (_buffer[3] << 8);
                    if (len > 0 && _buffer.Count >= len)
                    {
                        var p = _buffer.GetRange(0, len).ToArray();
                        _buffer.RemoveRange(0, len);
                        Received.Add(p);
                        return p;
                    }
                }
                await Fill(cts.Token);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested) { return null; }
    }

    /// <summary>Reads until a packet with this id arrives; throws on timeout.</summary>
    public async Task<byte[]> ExpectAsync(ushort id, double seconds = 5)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        // the time left is read once: reading the clock again after the loop test could give a negative span, which
        // CancellationTokenSource rejects (or takes as "infinite" at -1 ms)
        for (var left = until - DateTime.UtcNow; left > TimeSpan.Zero; left = until - DateTime.UtcNow)
        {
            var p = await NextAsync(left);
            if (p is not null && BinaryPrimitives.ReadUInt16LittleEndian(p) == id) return p;
        }
        throw new TimeoutException($"no 0x{id:x4} within {seconds} s; got {string.Join(" ", Received.Select(r => $"0x{BinaryPrimitives.ReadUInt16LittleEndian(r):x4}"))}");
    }

    /// <summary>Collects packets for a while (to check what did or did not arrive).</summary>
    public async Task<List<byte[]>> DrainAsync(double seconds)
    {
        var got = new List<byte[]>();
        var until = DateTime.UtcNow.AddSeconds(seconds);
        for (var left = until - DateTime.UtcNow; left > TimeSpan.Zero; left = until - DateTime.UtcNow)
            if (await NextAsync(left) is { } p) got.Add(p);
        return got;
    }

    /// <summary>
    /// DrainAsync(seconds) for a check that expects something to arrive: when what came in that time is not enough yet (a
    /// slow server, the database under load), collects on until it is (failing after TestWait.DefaultTimeout) and then
    /// for <paramref name="seconds"/> more, so what follows it is collected like in the plain window. What did not
    /// arrive is checked over the same window as before; only a late answer gets more time.
    /// </summary>
    public async Task<List<byte[]>> DrainAsync(double seconds, Func<List<byte[]>, bool> enough,
        [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(enough))] string what = "")
    {
        var got = await DrainAsync(seconds);
        if (enough(got)) return got;
        var until = DateTime.UtcNow + TestWait.DefaultTimeout;
        for (var left = until - DateTime.UtcNow; !enough(got); left = until - DateTime.UtcNow)
        {
            if (left <= TimeSpan.Zero) Assert.Fail($"timed out after {TestWait.DefaultTimeout.TotalSeconds:0.#} s waiting for {what}");
            if (await NextAsync(left) is { } p) got.Add(p);
        }
        got.AddRange(await DrainAsync(seconds));
        return got;
    }

    public ValueTask DisposeAsync()
    {
        _tcp.Dispose();
        return ValueTask.CompletedTask;
    }
}

public sealed class TestClient : IAsyncDisposable
{
    private readonly ServerFixture _f;
    private readonly PacketLengths _lengths;
    public TestConnection? Login, Char, Map;
    public AcAcceptLogin? Accept;
    public HcAcceptEnter? CharList;
    public uint Aid => Accept!.Aid;
    public PacketLengths Lengths => _lengths;
    public string? Name;

    public TestClient(ServerFixture f)
    {
        _f = f;
        _lengths = PacketLengths.Load(f.LengthsFile);
    }

    public static byte[] Str(string s) => Encoding.Latin1.GetBytes(s);

    /// <summary>CA_LOGIN; returns the refusal code, or null when accepted.</summary>
    public async Task<uint?> LoginAsync(string user, string password)
    {
        Login = new TestConnection(_lengths);
        await Login.ConnectAsync("127.0.0.1", _f.Config.LoginPort);
        await Login.SendAsync(new CaLogin { Version = 20260219, Username = Str(user), Password = Str(password), Clienttype = 0 });
        var p = await Login.NextAsync(TimeSpan.FromSeconds(10)) ?? throw new TimeoutException("no login answer");
        var id = BinaryPrimitives.ReadUInt16LittleEndian(p);
        if (id == AcRefuseLogin.PacketId) return AcRefuseLogin.Decode(p).Error;
        Accept = AcAcceptLogin.Decode(p);
        return null;
    }

    public async Task EnterCharAsync()
    {
        Char = new TestConnection(_lengths);
        var s = Accept!.CharServers[0];
        await Char.ConnectAsync(s.Ip, s.Port);
        await Char.SendAsync(new ChEnter { Aid = Accept.Aid, LoginId1 = Accept.LoginId1, LoginId2 = Accept.LoginId2, ClientType = 0, Sex = Accept.Sex });
        var aid = await Char.ReadRawAsync(4, TimeSpan.FromSeconds(5));
        if (BinaryPrimitives.ReadUInt32LittleEndian(aid) != Accept.Aid) throw new InvalidDataException("char sent another aid");
        CharList = HcAcceptEnter.Decode(await Char.ExpectAsync(HcAcceptEnter.PacketId));
        await Char.ExpectAsync(HcSecondPasswdLogin.PacketId);
    }

    public async Task<HcNotifyZonesvr> SelectAsync(byte slot)
    {
        await Char!.SendAsync(new ChSelectChar { Slot = slot });
        return HcNotifyZonesvr.Decode(await Char.ExpectAsync(HcNotifyZonesvr.PacketId));
    }

    /// <summary>Full login to standing on the map; returns ZC_ACCEPT_ENTER.</summary>
    public async Task<ZcAcceptEnter> EnterMapAsync(string user, string password = "secret", byte slot = 0)
    {
        if (await LoginAsync(user, password) is { } refused) throw new InvalidOperationException($"login refused {refused}");
        await EnterCharAsync();
        Name = Encoding.Latin1.GetString(CharList!.Characters.First(c => c.CharNum == slot).Name).TrimEnd('\0');
        var zone = await SelectAsync(slot);
        Map = new TestConnection(_lengths);
        await Map.ConnectAsync(zone.Ip, zone.Port);
        await Map.SendAsync(new CzEnter2 { Aid = Aid, Gid = zone.Cid, AuthCode = Accept!.LoginId1, ClientTime = 0, Sex = Accept.Sex });
        var accept = ZcAcceptEnter.Decode(await Map.ExpectAsync(ZcAcceptEnter.PacketId));
        await Map.ExpectAsync(ZcNpcackMapmove.PacketId);
        await Map.SendAsync(new CzNotifyActorinit());
        await Map.ExpectAsync(ZcInventoryEnd.PacketId);
        await Map.ExpectAsync(ZcMappropertyR2.PacketId);
        return accept;
    }

    public Task SayAsync(string text) => Map!.SendAsync(new CzRequestChat { Message = Str($"{Name} : {text}") });

    public async ValueTask DisposeAsync()
    {
        if (Map is not null) await Map.DisposeAsync();
        if (Char is not null) await Char.DisposeAsync();
        if (Login is not null) await Login.DisposeAsync();
    }
}
