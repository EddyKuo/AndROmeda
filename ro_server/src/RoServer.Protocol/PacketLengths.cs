// The length of every packet id at PACKETVER 20260219, read from
// protocol/packet_lengths_20260219.txt (the same table ro_client uses, made
// from rathena by tools/datagen/gen_packet_lengths.py). Used to cut the TCP
// stream into packets.
using System.Globalization;

namespace RoServer.Protocol;

public sealed class PacketLengths
{
    private readonly Dictionary<ushort, int> _lengths = [];

    public int Count => _lengths.Count;

    /// <summary>Length for id: a positive size, -1 for variable, or null when unknown.</summary>
    public int? Get(ushort id) => _lengths.TryGetValue(id, out var length) ? length : null;

    public void Set(ushort id, int length) => _lengths[id] = length;

    /// <summary>Parses "0xID LENGTH" lines; '#' starts a comment.</summary>
    public static PacketLengths Parse(string text)
    {
        var table = new PacketLengths();
        var lineNo = 0;
        foreach (var raw in text.Split('\n'))
        {
            lineNo++;
            var line = raw.Split('#')[0].Trim();
            if (line.Length == 0) continue;
            var parts = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2 || !parts[0].StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                || !ushort.TryParse(parts[0].AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id)
                || !int.TryParse(parts[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var length)
                || length < -1 || length == 0 || length == 1)
                throw new FormatException($"packet length table line {lineNo}: '{raw.Trim()}'");
            table.Set(id, length);
        }
        return table;
    }

    /// <summary>The table file plus every packet in protocol/packets.yaml (the generated table wins).</summary>
    public static PacketLengths Load(string path)
    {
        var table = Parse(File.ReadAllText(path));
        foreach (var p in PacketTable.All) table.Set(p.Id, p.Length);
        return table;
    }
}
