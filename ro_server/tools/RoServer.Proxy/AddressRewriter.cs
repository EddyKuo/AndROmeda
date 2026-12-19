// Points the client at the proxy instead of the real char and map servers:
// AC_ACCEPT_LOGIN (0x0ac4) lists the char servers, HC_NOTIFY_ZONESVR (0x0ac5)
// names the map server. Only the ip and port bytes change, in place, so every
// other byte (padding after a NUL included) reaches the client as rathena sent
// it. Offsets: AC_ACCEPT_LOGIN_sub ip +0, port +4, 160 bytes each from offset 64
// (upstream/rathena/src/common/packets.hpp:188-196, 198-210);
// HC_NOTIFY_ZONESVR ip 22, port 26 (protocol/packets.yaml).
using System.Buffers.Binary;
using System.Globalization;
using RoServer.Protocol;

namespace RoServer.Proxy;

public sealed class AddressRewriter
{
    private const int CharServersAt = 64;
    private const int ZoneIpAt = 22;
    private const int ZonePortAt = 26;

    private readonly byte[] _ip;
    private readonly ushort _charPort;
    private readonly ushort _mapPort;

    public AddressRewriter(string ip, int charPort, int mapPort)
    {
        _ip = ip.Split('.').Select(part => byte.Parse(part, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
        if (_ip.Length != 4) throw new ArgumentException($"not an IPv4 address: {ip}", nameof(ip));
        _charPort = checked((ushort)charPort);
        _mapPort = checked((ushort)mapPort);
    }

    /// <summary>Rewrites packet in place; returns true when it was one of the two packets.</summary>
    public bool Rewrite(byte[] packet)
    {
        if (packet.Length < 2) return false;
        var id = BinaryPrimitives.ReadUInt16LittleEndian(packet);
        if (id == AcAcceptLogin.PacketId)
        {
            AcAcceptLogin.Decode(packet); // throws on a malformed packet before anything is written
            for (var at = CharServersAt; at + AcAcceptLoginSub.Size <= packet.Length; at += AcAcceptLoginSub.Size)
                Write(packet, at, at + 4, _charPort);
            return true;
        }
        if (id == HcNotifyZonesvr.PacketId)
        {
            HcNotifyZonesvr.Decode(packet);
            Write(packet, ZoneIpAt, ZonePortAt, _mapPort);
            return true;
        }
        return false;
    }

    private void Write(byte[] packet, int ipAt, int portAt, ushort port)
    {
        _ip.CopyTo(packet, ipAt);
        BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(portAt), port);
    }
}
