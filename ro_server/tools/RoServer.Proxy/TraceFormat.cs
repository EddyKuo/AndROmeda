// One JSON line per packet (PRD M0-5, R6 §2.2):
//   {"t":1796956972642,"time":"2026-12-11T...Z","conn":1,"server":"login","dir":"c2s",
//    "kind":"packet","id":"0x0064","name":"CA_LOGIN","len":55,"table_len":55,
//    "fields":{...},"hex":"6400..."}
// t is Unix milliseconds. kind is packet, raw (the char server's leading
// account id, no packet id) or unknown (an id the length table lacks: the rest
// of the stream). fields comes from the generated codec (protocol/packets.yaml)
// when the id has one; ids that only the length table knows have no fields.
// Text fields are strings when every byte is printable ASCII, otherwise
// "hex:..." with the bytes; byte arrays are written the same way.
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using RoServer.Protocol;
using RoServer.Tooling;

namespace RoServer.Proxy;

public static class TraceFormat
{
    // names, fields and byte text are shared with the server MCP traces (RoServer.Protocol/PacketJson.cs)
    public static string? NameOf(ushort id) => PacketJson.NameOf(id);

    /// <summary>The decoded fields, or null when the codec does not know the id; {"decode_error":...} when it fails.</summary>
    public static JsonObject? Fields(ReadOnlySpan<byte> packet) => PacketJson.Fields(packet);

    public static string Line(DateTimeOffset at, int conn, string server, string dir, Frame frame, PacketLengths lengths)
    {
        var bytes = frame.Bytes;
        var o = new JsonObject
        {
            ["t"] = at.ToUnixTimeMilliseconds(),
            ["time"] = at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture),
            ["conn"] = conn,
            ["server"] = server,
            ["dir"] = dir,
            ["kind"] = frame.Kind.ToString().ToLowerInvariant(),
        };
        if (frame.Kind == FrameKind.Raw)
        {
            o["len"] = bytes.Length;
            if (bytes.Length == 4) o["fields"] = new JsonObject { ["aid"] = BinaryPrimitives.ReadUInt32LittleEndian(bytes) };
        }
        else
        {
            var id = frame.Id;
            o["id"] = $"0x{id:x4}";
            o["name"] = NameOf(id);
            o["len"] = bytes.Length;
            o["table_len"] = lengths.Get(id);
            if (frame.Kind == FrameKind.Packet) o["fields"] = Fields(bytes);
        }
        o["hex"] = Convert.ToHexString(bytes);
        return o.ToJsonString();
    }

    /// <summary>Printable ASCII as a string, anything else as "hex:..."; text fields are already cut at their NUL.</summary>
    public static string BytesText(byte[] value) => PacketJson.BytesText(value);
}
