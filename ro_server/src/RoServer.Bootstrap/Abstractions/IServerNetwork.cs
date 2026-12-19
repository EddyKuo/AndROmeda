// The login, char and map ports of a server (code review §5 Wave 4): GameServer.CreateAsync builds them from a factory
// (RoServer.Modules.Network's ServerNetwork.Create) at the point it used to create the three servers itself, so
// RoServer.Bootstrap opens no socket and names no packet handler.
namespace RoServer.Bootstrap;

public interface IServerNetwork
{
    /// <summary>
    /// do_init_vending_autotrade / do_init_buyingstore_autotrade (chrif.cpp:558-562): the stored autotrade shops, then
    /// the buying stores, before players can come in. A failure is logged, not thrown.
    /// </summary>
    Task RestoreAutotradersAsync();

    /// <summary>The three listeners and the timers of the connections (autosave, ZC_PING_LIVE, auth_db_cleanup) until stop.</summary>
    Task RunAsync(CancellationToken stop);

    /// <summary>Saves every character in game (a clean stop, §3.2 #8); the number saved.</summary>
    Task<int> SaveAllAsync();

    /// <summary>The map server as MCP inject_packet sees it.</summary>
    IPacketInjector Injector { get; }
}
