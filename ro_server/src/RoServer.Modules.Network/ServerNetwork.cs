// The three ports of a GameServer (code review §5 Wave 4): what GameServer created and ran itself before the network
// layer became a module. Create runs inside GameServer.CreateAsync, after the GM commands and before the NPCs load, as
// the servers were built there before; RunAsync starts the listeners and timers in the order GameServer.RunAsync did.
using RoServer.Bootstrap;
using RoServer.Modules.Network.Char;
using RoServer.Modules.Network.Login;
using RoServer.Protocol;

namespace RoServer.Modules.Network;

public sealed class ServerNetwork : IServerNetwork
{
    private readonly GameServer _server;
    private readonly PacketLengths _lengths;

    private ServerNetwork(GameServer server)
    {
        _server = server;
        var config = server.Config;
        _lengths = PacketLengths.Load(config.Resolve(config.PacketLengths));
        Auth = new AuthRegistry(server.World.WallClock);
        Login = new LoginServer(config, server.Accounts, Auth);
        Char = new CharServer(config, server.Chars, Auth, server.World);
        Map = new MapServer(config, server.World, Auth, server.Chars, server.Players, server.Gm, server.Api);
        server.World.SaveThen = Map.SaveInBackground; // intif_storage_save before the vending window (Core/Items/Vending.cs)
        // chrif_req_login_operation (the macro detector's ban)
        server.World.LoginRequests = LoginRequests = new LoginRequests(server.World, server.Accounts, server.Chars);
    }

    /// <summary>GameServer.CreateAsync's factory for the ports.</summary>
    public static IServerNetwork Create(GameServer server) => new ServerNetwork(server);

    public AuthRegistry Auth { get; }
    public LoginServer Login { get; }
    public CharServer Char { get; }
    public MapServer Map { get; }
    /// <summary>The block and ban requests of the map server (LoginRequests.cs).</summary>
    public LoginRequests LoginRequests { get; }
    public IPacketInjector Injector => Map;

    public Task<int> SaveAllAsync(bool waitForTrades = false) => Map.SaveAllAsync(waitForTrades);

    public async Task<long> FlushAsync()
    {
        var lost = await Map.FlushAsync();
        await LoginRequests.FlushAsync(); // after the leaves: who leaves during a macro check is banned for it
        return lost;
    }

    public async Task RestoreAutotradersAsync()
    {
        var (world, persistence) = (_server.World, _server.Persistence);
        // do_init_vending_autotrade (chrif.cpp:558-562): the stored autotrade shops, before players can come in
        var store = persistence.Autotrade;
        var load = world.Data.Battle.Get("feature.autotrade", 1) != 0;
        try { await Map.RestoreAutotradersAsync(await store.LoadShopsAsync(load), _server.Accounts, store); }
        catch (Exception ex) { Console.Error.WriteLine($"autotrade: restore failed: {ex.Message}"); }
        // do_init_buyingstore_autotrade (chrif.cpp:558-562): the stored autotrade buying stores
        try { await Map.RestoreBuyingAutotradersAsync(await store.LoadBuyingStoresAsync(load), _server.Accounts, store); }
        catch (Exception ex) { Console.Error.WriteLine($"autotrade: buying store restore failed: {ex.Message}"); }
    }

    /// <summary>
    /// Binds the three ports first (R7-4: a taken port throws here, before anything accepts, and the others are released),
    /// then runs them with the timers; a part that fails stops the rest (RequiredTasks). On stop each listener closes its
    /// connections and waits for their handlers (R7-3) before this returns.
    /// </summary>
    public Task RunAsync(CancellationToken stop)
    {
        var (config, packets, clock) = (_server.Config, _server.Packets, _server.World.WallClock);
        PacketListener[] listeners =
        [
            new("login", config.BindIp, config.LoginPort, _lengths, Login.HandleAsync, packets, clock),
            new("char", config.BindIp, config.CharPort, _lengths, Char.HandleAsync, packets, clock),
            new("map", config.BindIp, config.MapPort, _lengths, Map.HandleAsync, packets, clock),
        ];
        PacketListener.StartAll(listeners);
        return RequiredTasks.RunAsync(stop,
            listeners[0].RunAsync,
            listeners[1].RunAsync,
            listeners[2].RunAsync,
            ct => Map.AutosaveAsync(TimeSpan.FromSeconds(config.AutosaveSeconds), ct),
            Map.PingTimerAsync, // clif_ping_timer (ZC_PING_LIVE)
            AuthPurgeAsync); // auth_db_cleanup
    }

    /// <summary>auth_db_cleanup (src/map/chrif.cpp:766-769, every 30 s from 1968): the tickets nobody took go.</summary>
    private async Task AuthPurgeAsync(CancellationToken stop)
    {
        try
        {
            using var timer = new PeriodicTimer(AuthRegistry.Lifetime);
            while (await timer.WaitForNextTickAsync(stop)) Auth.Purge();
        }
        catch (OperationCanceledException) { }
    }
}

/// <summary>The ports of a GameServer built with ServerNetwork.Create (the tests and the tools read the map server).</summary>
public static class GameServerNetwork
{
    extension(GameServer server)
    {
        /// <summary>The ports; InvalidCastException when the server was built with another IServerNetwork.</summary>
        public ServerNetwork Ports => (ServerNetwork)server.Network;
        public MapServer Map => server.Ports.Map;
        public LoginServer Login => server.Ports.Login;
        public CharServer Char => server.Ports.Char;
        public AuthRegistry Auth => server.Ports.Auth;
    }
}
