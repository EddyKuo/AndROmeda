// What the game systems need from a connected client: send packets, drop it.
// Host implements it over a socket; tests use a recording fake.
using RoServer.Protocol;

namespace RoServer.Core;

public interface IClient
{
    void Send(IPacket packet);

    /// <summary>
    /// Sends a packet that goes to several clients (MapInstance.SendArea): a socket client encodes it once, into
    /// <paramref name="encoded"/>, and the next clients send the same bytes. Others just take the packet.
    /// </summary>
    void Send(IPacket packet, ref byte[]? encoded) => Send(packet);

    /// <summary>
    /// Sends packets that make one answer (an item list from ZC_INVENTORY_START to ZC_INVENTORY_END), with nothing between
    /// them. A socket client may let one such answer be bigger than what else may wait unsent (PacketConnection.SendBulk).
    /// </summary>
    void SendBulk(IReadOnlyList<IPacket> packets)
    {
        foreach (var p in packets) Send(p);
    }

    void Disconnect();
}
