// Reads a trace back (this proxy's format, or the older one that had only
// conn/server/dir/id/len/hex, e.g. tests/golden/rathena-login-tester.jsonl)
// and checks PRD M0-5's acceptance: every packet's length matches the length
// table and every packet the codecs know decodes.
using System.Buffers.Binary;
using System.Text.Json;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Proxy;

public sealed record TraceEntry(long T, int Conn, string Server, string Dir, FrameKind Kind, byte[] Bytes)
{
    public ushort Id => Bytes.Length >= 2 ? BinaryPrimitives.ReadUInt16LittleEndian(Bytes) : (ushort)0;
    public Frame Frame => new(Kind, Bytes);
}

public sealed record TraceReport(int Packets, int Raw, int Decoded, int Unknown, List<string> Problems)
{
    public bool Ok => Problems.Count == 0;
}

public static class TraceCheck
{
    public static List<TraceEntry> Read(string path) => Parse(File.ReadLines(path));

    public static List<TraceEntry> Parse(IEnumerable<string> lines)
    {
        var entries = new List<TraceEntry>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            using var doc = JsonDocument.Parse(line);
            var o = doc.RootElement;
            var dir = o.GetProperty("dir").GetString()!;
            FrameKind kind;
            if (o.TryGetProperty("kind", out var k))
                kind = Enum.Parse<FrameKind>(k.GetString()!, ignoreCase: true);
            else if (dir.EndsWith("-raw", StringComparison.Ordinal)) kind = FrameKind.Raw;
            else if (dir.EndsWith("-unknown", StringComparison.Ordinal)) kind = FrameKind.Unknown;
            else kind = FrameKind.Packet;
            var cut = dir.IndexOf('-', StringComparison.Ordinal);
            entries.Add(new TraceEntry(
                o.GetProperty("t").GetInt64(), o.GetProperty("conn").GetInt32(), o.GetProperty("server").GetString()!,
                cut < 0 ? dir : dir[..cut], kind, Convert.FromHexString(o.GetProperty("hex").GetString()!)));
        }
        return entries;
    }

    public static TraceReport Check(IReadOnlyList<TraceEntry> entries, PacketLengths lengths)
    {
        var problems = new List<string>();
        int packets = 0, raw = 0, decoded = 0, unknown = 0;
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i];
            var where = $"line {i + 1} ({e.Server} {e.Dir} conn {e.Conn})";
            switch (e.Kind)
            {
                case FrameKind.Raw:
                    raw++;
                    if (e.Bytes.Length != 4 || e.Server != "char" || e.Dir != "s2c")
                        problems.Add($"{where}: raw bytes are only expected as the char server's 4-byte account id");
                    continue;
                case FrameKind.Unknown:
                    unknown++;
                    problems.Add($"{where}: 0x{e.Id:x4} is not in the length table");
                    continue;
            }
            packets++;
            var table = lengths.Get(e.Id);
            if (table is null)
            {
                problems.Add($"{where}: 0x{e.Id:x4} is not in the length table");
                continue;
            }
            var expected = table.Value == -1 && e.Bytes.Length >= 4 ? BinaryPrimitives.ReadUInt16LittleEndian(e.Bytes.AsSpan(2)) : table.Value;
            if (e.Bytes.Length != expected)
                problems.Add($"{where}: 0x{e.Id:x4} is {e.Bytes.Length} bytes, the table says {(table.Value == -1 ? $"variable, declared {expected}" : expected)}");
            if (TraceFormat.Fields(e.Bytes) is { } fields)
            {
                if (fields["decode_error"] is { } error) problems.Add($"{where}: 0x{e.Id:x4} does not decode: {error}");
                else decoded++;
            }
        }
        return new TraceReport(packets, raw, decoded, unknown, problems);
    }
}
