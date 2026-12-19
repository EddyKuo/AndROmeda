// The server MCP packet_stream, trace_mark and trace_export (PRD §11.1, §11.3; written for ro_server).
// Every connection of the login, char and map listeners reports its packets here (PacketConnection.Trace);
// nothing is kept until a tool turns the trace on. Entries live in a ring: the oldest go first.
// The account of a connection is taken from its CH_ENTER / CZ_ENTER2 (both carry the AID at offset 2).
// trace_export writes the proxy's JSON lines (tools/RoServer.Proxy/TraceFormat.cs), so the same diff tools read both;
// a mark is a line {"kind":"mark","label":...}.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Text.Json.Nodes;

namespace RoServer.Protocol;

public sealed class PacketTrace(int capacity = 20_000)
{
    /// <summary>One packet (Mark null) or one trace_mark (Bytes empty).</summary>
    public sealed record Entry(long Seq, long T, int Conn, string Server, string Dir, int Aid, byte[] Bytes, string? Mark)
    {
        public int Id => Bytes.Length >= 2 ? BinaryPrimitives.ReadUInt16LittleEndian(Bytes) : -1;
    }

    private readonly Lock _gate = new();
    private readonly Entry?[] _ring = new Entry?[Math.Max(capacity, 16)];
    private readonly ConcurrentDictionary<(string Server, int Conn), int> _aid = new();
    private long _last;
    private volatile bool _on;

    /// <summary>Whether packets are kept.</summary>
    public bool Enabled { get => _on; set => _on = value; }

    /// <summary>The newest entry number (0 before the first).</summary>
    public long LastSeq { get { lock (_gate) return _last; } }

    /// <summary>The oldest entry still in the ring.</summary>
    public long FirstSeq { get { lock (_gate) return Math.Max(1, _last - _ring.Length + 1); } }

    /// <summary>What a listener puts on PacketConnection.Trace.</summary>
    public Action<string, byte[]> Tap(string server, int conn) => (dir, bytes) =>
    {
        if (dir == "c2s" && bytes.Length >= 6 && BinaryPrimitives.ReadUInt16LittleEndian(bytes) is ChEnter.PacketId or CzEnter2.PacketId)
            _aid[(server, conn)] = (int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(2));
        if (_on) Add(server, conn, dir, bytes, null);
    };

    /// <summary>A connection closed: its account is forgotten.</summary>
    public void Closed(string server, int conn) => _aid.TryRemove((server, conn), out _);

    /// <summary>trace_mark: a labelled entry between the packets; turns the trace on. Returns its number.</summary>
    public long Mark(string label)
    {
        _on = true;
        return Add("", 0, "", [], label);
    }

    private long Add(string server, int conn, string dir, byte[] bytes, string? mark)
    {
        var aid = server.Length > 0 ? _aid.GetValueOrDefault((server, conn)) : 0;
        lock (_gate)
        {
            var seq = ++_last;
            _ring[seq % _ring.Length] = new Entry(seq, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), conn, server, dir, aid, bytes, mark);
            return seq;
        }
    }

    /// <summary>Entries after afterSeq that pass the filter, oldest first, at most limit; Evicted when some were lost.</summary>
    public (List<Entry> Entries, long LastSeq, bool Evicted) Read(long afterSeq, int limit, Func<Entry, bool>? filter = null)
    {
        var list = new List<Entry>();
        lock (_gate)
        {
            var first = Math.Max(1, _last - _ring.Length + 1);
            var from = Math.Max(afterSeq + 1, first);
            for (var s = from; s <= _last && list.Count < limit; s++)
                if (_ring[s % _ring.Length] is { } e && e.Seq == s && (filter is null || e.Mark is not null || filter(e))) list.Add(e);
            return (list, _last, afterSeq + 1 < first);
        }
    }

    /// <summary>Waits until an entry after afterSeq exists or the time is up.</summary>
    public async Task WaitAsync(long afterSeq, TimeSpan timeout, CancellationToken ct = default)
    {
        var until = DateTime.UtcNow + timeout;
        while (LastSeq <= afterSeq && DateTime.UtcNow < until && !ct.IsCancellationRequested)
            await Task.Delay(20, ct).ConfigureAwait(false);
    }

    /// <summary>The proxy's trace line for an entry (TraceFormat.Line) plus "seq" and "aid"; marks are {"kind":"mark"}.</summary>
    public static JsonObject Line(Entry e, PacketLengths? lengths = null, bool fields = true)
    {
        var at = DateTimeOffset.FromUnixTimeMilliseconds(e.T);
        var o = new JsonObject
        {
            ["seq"] = e.Seq,
            ["t"] = e.T,
            ["time"] = at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
        };
        if (e.Mark is not null)
        {
            o["kind"] = "mark";
            o["label"] = e.Mark;
            return o;
        }
        o["conn"] = e.Conn;
        o["server"] = e.Server;
        o["dir"] = e.Dir;
        o["aid"] = e.Aid;
        if (e.Bytes.Length == 4 && e.Server == "char" && e.Dir == "s2c")
        {
            // the char server's leading account id, no packet id (proxy kind "raw")
            o["kind"] = "raw";
            o["len"] = 4;
            o["fields"] = new JsonObject { ["aid"] = BinaryPrimitives.ReadUInt32LittleEndian(e.Bytes) };
        }
        else
        {
            var id = (ushort)e.Id;
            o["kind"] = "packet";
            o["id"] = $"0x{id:x4}";
            o["name"] = PacketJson.NameOf(id);
            o["len"] = e.Bytes.Length;
            if (lengths is not null) o["table_len"] = lengths.Get(id);
            if (fields) o["fields"] = PacketJson.Fields(e.Bytes);
        }
        o["hex"] = Convert.ToHexString(e.Bytes);
        return o;
    }
}
