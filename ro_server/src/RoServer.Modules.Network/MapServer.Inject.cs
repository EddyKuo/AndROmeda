// The server MCP inject_packet (PRD §11.1; written for ro_server): a client-to-map-server packet handled as if the
// player's own client had sent it. The packet is checked against the codec generated from protocol/packets.yaml
// first: a known id, client to server, for the map server, with its table length (or its own length field for a
// variable one), and it must decode. It runs through the same handler as the connection's packets, one at a time
// with them (Session.Gate), and is not written to the packet trace.
using System.Buffers.Binary;
using System.Collections.Concurrent;
using RoServer.Bootstrap;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed partial class MapServer
{
    private readonly ConcurrentDictionary<int, (PacketConnection Conn, Session Session)> _connections = new();

    private async Task OnPacketInOrder(PacketConnection conn, Session s, byte[] bytes)
    {
        await s.Gate.WaitAsync();
        try
        {
            await SlowHandler.WatchAsync(OnPacket(conn, s, bytes), () => Describe(conn, s, bytes), SlowHandler.Limit,
                Console.Error.WriteLine);
        }
        finally { s.Gate.Release(); }
    }

    /// <summary>The packet, the connection and the player for the log (SlowHandler.cs).</summary>
    private static string Describe(PacketConnection conn, Session s, byte[] bytes)
    {
        var id = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        return $"0x{id:x4} {(Infos.TryGetValue(id, out var info) ? info.Name : "?")} of conn {conn.Id} ({s.Player?.Character.Name ?? "no character yet"})";
    }

    private static readonly Dictionary<ushort, PacketInfo> Infos = PacketTable.All.ToDictionary(p => p.Id);

    /// <summary>Why the bytes are not a map server packet a client may send; null when they are.</summary>
    public static string? CheckInjected(byte[] bytes)
    {
        if (bytes.Length < 2) return "shorter than a packet id";
        var id = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
        if (!Infos.TryGetValue(id, out var info)) return $"0x{id:x4} is not in packets.yaml";
        if (!info.ClientToServer || info.Server != "map") return $"0x{id:x4} {info.Name} is not a client packet for the map server";
        if (info.Length >= 0 && bytes.Length != info.Length) return $"{info.Name}: length {bytes.Length}, packets.yaml has {info.Length}";
        if (info.Length < 0 && (bytes.Length < 4 || BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2)) != bytes.Length))
            return $"{info.Name}: its length field does not match the {bytes.Length} bytes";
        if (PacketTable.Decoders.TryGetValue(id, out var decode))
            try { decode(bytes); }
            catch (Exception e) when (e is ProtocolException or ArgumentException or IndexOutOfRangeException) { return $"{info.Name}: {e.Message}"; }
        return null;
    }

    string? IPacketInjector.Check(byte[] bytes) => CheckInjected(bytes);

    /// <summary>Handles bytes as a packet from the connection of the account (on its map, after its own packets).
    /// Null when done; otherwise why not (no such player, not a valid packet).</summary>
    public async Task<string?> InjectAsync(int accountId, byte[] bytes)
    {
        if (CheckInjected(bytes) is { } bad) return bad;
        var (conn, s) = _connections.Values.FirstOrDefault(c => c.Session.Player?.AccountId == accountId && !c.Conn.IsClosed);
        if (conn is null) return "no connection for that account";
        await OnPacketInOrder(conn, s, bytes);
        return null;
    }
}
