// Packets recorded from rathena (tests/golden/*.jsonl, written by
// tools/RoServer.Proxy): every recorded packet whose id is in
// protocol/packets.yaml must decode and encode back to the same bytes.
// This is what checks a layout against the real server.
using System.Text.Json;

namespace RoServer.Protocol.Tests;

public sealed class GoldenTraceTests
{
    public static TheoryData<string> Traces()
    {
        var data = new TheoryData<string>();
        foreach (var f in Directory.GetFiles(RepoPaths.Combine("ro_server", "tests", "golden"), "*.jsonl"))
            data.Add(Path.GetFileName(f));
        return data;
    }

    [Theory]
    [MemberData(nameof(Traces))]
    public void RecordedPacketsRoundTrip(string file)
    {
        var checkedCount = 0;
        var failures = new List<string>();
        foreach (var line in File.ReadLines(RepoPaths.Combine("ro_server", "tests", "golden", file)))
        {
            using var doc = JsonDocument.Parse(line);
            var row = doc.RootElement;
            var dir = row.GetProperty("dir").GetString()!;
            if (dir is not ("c2s" or "s2c")) continue;
            var bytes = Convert.FromHexString(row.GetProperty("hex").GetString()!);
            var id = (ushort)(bytes[0] | (bytes[1] << 8));
            if (!PacketTable.Decoders.TryGetValue(id, out var decode)) continue;
            checkedCount++;
            byte[] again;
            try { again = decode(bytes).Encode(); }
            catch (Exception e) { failures.Add($"0x{id:x4}: {e.Message}"); continue; }
            if (!again.AsSpan().SequenceEqual(bytes))
                failures.Add($"0x{id:x4}: recorded {Convert.ToHexString(bytes)}\n            encoded  {Convert.ToHexString(again)}");
        }
        Assert.True(checkedCount > 0, "no recorded packet is in the table");
        Assert.True(failures.Count == 0, string.Join("\n", failures.Distinct()));
    }
}
