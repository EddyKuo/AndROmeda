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
    void Disconnect();
}
