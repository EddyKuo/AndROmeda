using RoServer.Bootstrap;
using RoServer.Core;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

/// <summary>IClient over a socket connection.</summary>
public sealed class ConnectionClient(PacketConnection conn) : IClient
{
    public void Send(IPacket packet) => conn.Send(packet);
    public void Send(IPacket packet, ref byte[]? encoded) => conn.SendRaw(encoded ??= packet.Encode());
    public void SendBulk(IReadOnlyList<IPacket> packets) => conn.SendBulk(packets);
    public void Disconnect() => conn.Close();
}
