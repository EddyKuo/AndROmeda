// Packet names and decoded fields as JSON, for packet traces: the proxy's trace files (tools/RoServer.Proxy,
// TraceFormat.cs) and the server MCP packet_stream / trace_export (PacketTrace.cs) write the same shape.
// Text fields are strings when every byte is printable ASCII, otherwise "hex:..." with the bytes.
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RoServer.Protocol;

public static class PacketJson
{
    private static readonly Dictionary<ushort, string> Names = PacketTable.All.ToDictionary(p => p.Id, p => p.Name);

    private static readonly JsonSerializerOptions FieldOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new BytesConverter() },
        IncludeFields = false,
    };

    /// <summary>The packet name (CZ_ENTER2 ...) of an id the codec knows; null otherwise.</summary>
    public static string? NameOf(ushort id) => Names.GetValueOrDefault(id);

    /// <summary>The decoded fields, or null when the codec does not know the id; {"decode_error":...} when it fails.</summary>
    public static JsonObject? Fields(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 2) return null;
        var id = BinaryPrimitives.ReadUInt16LittleEndian(packet);
        if (!PacketTable.Decoders.TryGetValue(id, out var decode)) return null;
        var bytes = packet.ToArray();
        if (TryDecode(decode, bytes, out var node, out var error)) return node;
        // another layout under the same id (packets.yaml layout_of), e.g. the 44-byte box variant of 0x07fd
        // (clif.cpp:21365-21386) next to the monster one the table decodes by default (live batch 49 `fc`)
        foreach (var alt in PacketTable.AlternateLayouts)
            if (alt.Id == id && PacketTable.AlternateDecoders.TryGetValue(alt.Name, out var other) && TryDecode(other, bytes, out node, out _))
                return node;
        return new JsonObject { ["decode_error"] = error };
    }

    private static bool TryDecode(Func<byte[], IPacket> decode, byte[] bytes, out JsonObject? node, out string? error)
    {
        try
        {
            var decoded = decode(bytes);
            node = JsonSerializer.SerializeToNode(decoded, decoded.GetType(), FieldOptions)!.AsObject();
            node.Remove("id");
            error = null;
            return true;
        }
        catch (Exception e) when (e is ProtocolException or ArgumentException or IndexOutOfRangeException)
        {
            node = null;
            error = e.Message;
            return false;
        }
    }

    /// <summary>Printable ASCII as a string, anything else as "hex:..."; text fields are already cut at their NUL.</summary>
    public static string BytesText(byte[] value) =>
        value.All(b => b is >= 0x20 and < 0x7f) ? Encoding.ASCII.GetString(value) : "hex:" + Convert.ToHexString(value);

    private sealed class BytesConverter : JsonConverter<byte[]>
    {
        public override byte[] Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, byte[] value, JsonSerializerOptions options) =>
            writer.WriteStringValue(BytesText(value));
    }
}
