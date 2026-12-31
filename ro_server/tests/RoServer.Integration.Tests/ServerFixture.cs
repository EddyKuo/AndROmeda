// One ro_server per test collection, on free ports, with its own PostgreSQL in a
// container (docs/2-dev/22-server/227-csharp-server-prd.md §3.2 #15) and its own GameData
// loaded from the rAthena checkout through ro_server/rathena. The collections
// below run in parallel; docs/4-status/43-testing/README.md says which one a new class joins.
using System.Net;
using System.Net.Sockets;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Bootstrap;
using RoServer.Modules.Gm;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using Testcontainers.PostgreSql;

namespace RoServer.Integration.Tests;

public class ServerFixture : IAsyncLifetime
{
    private Started? _started;

    public ServerConfig Config { get; private set; } = null!;
    public GameServer Server { get; private set; } = null!;
    /// <summary>The test database (the server's storage below its interfaces: PostgresPersistence).</summary>
    public Db Db { get; private set; } = null!;
    /// <summary>The storage the server was built with, with its concrete stores (PlayerStore.Faults, CharStore).</summary>
    public PostgresPersistence Store { get; private set; } = null!;
    public string LengthsFile => Config.Resolve(Config.PacketLengths);

    /// <summary>
    /// The cells of prontera's map_data.npc[] once the server listens (OnInit has run), before any test loads or unloads
    /// NPCs there (rathena moves NPCs around on those too).
    /// </summary>
    public IReadOnlyList<(int X, int Y)> PronteraNpcsAtStart { get; private set; } = [];

    public async Task InitializeAsync()
    {
        _started = await StartServerAsync();
        (Config, Server, Db, Store, PronteraNpcsAtStart) = (_started.Config, _started.Server, _started.Db, _started.Store, _started.PronteraNpcs);
    }

    /// <summary>The server of this fixture; PluginServerFixture takes the one it began early.</summary>
    protected virtual Task<Started> StartServerAsync()
    {
        PluginServerFixture.BeginEarly();
        return StartAsync();
    }

    public async Task DisposeAsync()
    {
        if (_started is null) return;
        _started.Stop.Cancel();
        await _started.Run.WaitAsync(TimeSpan.FromSeconds(10));
        await _started.Pg.DisposeAsync();
    }

    /// <summary>A running server with its PostgreSQL container.</summary>
    protected sealed record Started(PostgreSqlContainer Pg, CancellationTokenSource Stop, Task Run, ServerConfig Config, GameServer Server,
        Db Db, PostgresPersistence Store, IReadOnlyList<(int X, int Y)> PronteraNpcs);

    /// <param name="configure">Changes the settings before the server is built.</param>
    /// <param name="network">The ports (ServerNetwork.Create when null).</param>
    /// <param name="prepare">Fills the database before the server starts.</param>
    protected static async Task<Started> StartAsync(Action<ServerConfig>? configure = null, Func<GameServer, IServerNetwork>? network = null,
        Func<PostgresPersistence, Task>? prepare = null)
    {
        // Not shared between fixtures: the server writes into its GameData (Status.Scripts, CompanionServerAi) and the
        // tests change it (@setbattleflag, @reloadbarterdb), so two servers running at once need one each. It loads
        // while the container starts.
        var config = ServerConfig.Load(null);
        var data = Task.Run(() => GameData.Load(new RathenaPaths(config.Resolve(config.RathenaPath), config.Resolve("data/import"))));
        var pg = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await pg.StartAsync();
        config.Database = pg.GetConnectionString();
        (config.LoginPort, config.CharPort, config.MapPort) = FreePorts();
        config.PasswordIterations = 1000; // tests only; the real default stays 600k
        configure?.Invoke(config);
        var db = new Db(config.Database);
        db.Migrate();
        var store = new PostgresPersistence(db);
        if (prepare is not null) await prepare(store);
        var server = await GameServer.CreateAsync(config, await data, store, GmModule.Create, network ?? ServerNetwork.Create);
        var stop = new CancellationTokenSource();
        var run = server.RunAsync(stop.Token);
        await WaitForPort(config.MapPort, run);
        return new Started(pg, stop, run, config, server, db, store, [.. server.World.Npcs.Layout("prontera").Select(n => (n.X, n.Y))]);
    }

    /// <summary>A new account with one novice; returns the user name.</summary>
    public async Task<string> NewAccountWithCharAsync(string map = "prontera", int x = 156, int y = 191, int group = 0)
    {
        var user = "t" + Guid.NewGuid().ToString("N")[..10];
        await NewCharAsync(Server.Accounts, Server.Chars, user, map, x, y, group);
        return user;
    }

    /// <summary>A new account with one novice.</summary>
    protected static async Task<(int AccountId, int CharId)> NewCharAsync(IAccountStore accounts, ICharStore chars, string user,
        string map = "prontera", int x = 156, int y = 191, int group = 0)
    {
        var aid = await accounts.CreateAsync(user, "secret", 'M', 1000, group);
        var cid = await chars.CreateAsync(new RoServer.Core.Units.CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "C" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = map, LastX = (short)x, LastY = (short)y, SaveMap = map, SaveX = (short)x, SaveY = (short)y, Sex = "M",
        }, [new StartItem(1201, 1, 2), new StartItem(2301, 1, 16), new StartItem(501, 5, 0)]);
        return (aid, cid);
    }

    public async Task<string> NewEmptyAccountAsync()
    {
        var user = "e" + Guid.NewGuid().ToString("N")[..10];
        await Server.Accounts.CreateAsync(user, "secret", 'F', Config.PasswordIterations);
        return user;
    }

    /// <summary>
    /// Before a db_snapshot that a db_diff must find unchanged: saves everyone online, so the database holds what the
    /// server holds, then holds the per-character saves (PlayerStore.HoldSavesAsync: the ones being written finish
    /// first, later ones wait) until the handle is disposed. Without the hold an autosave or another test's logout save
    /// between the snapshot and the diff rewrites the bonus_script time left (and, before local batch 34,
    /// char.last_login) of the characters it saves, and the diff fails or not depending on the timing. The other writers
    /// ($ variables, mail expiry, guild and party) are not held: compare QuietDb.Own(diff), the rows of these
    /// characters and their accounts (DbDiffScope, local batch 35).
    /// </summary>
    public async Task<QuietDb> QuietDbAsync(params int[] charIds)
    {
        var accountIds = charIds.Select(cid => Assert.IsType<RoServer.Core.Units.Player>(Server.World.OnlineByChar(cid)).AccountId).ToArray();
        Assert.True(await Server.Map.SaveAllAsync() >= charIds.Length);
        return new QuietDb(await Server.Players.HoldSavesAsync(), accountIds, charIds);
    }

    /// <summary>The save hold of QuietDbAsync and the accounts and characters whose rows a db_diff is scoped to.</summary>
    public sealed class QuietDb(IDisposable hold, int[] accountIds, int[] charIds) : IDisposable
    {
        public IReadOnlyList<DbTableDiff> Own(object? diff) => DbDiffScope.Own(diff, accountIds, charIds);
        public void Dispose() => hold.Dispose();
    }

    /// <summary>
    /// Three different free ports: all three listeners are open together before any is closed, so the OS cannot hand the
    /// same port out twice (asking one at a time could get a port that was just given back).
    /// </summary>
    private static (int Login, int Char, int Map) FreePorts()
    {
        var listeners = Enumerable.Range(0, 3).Select(_ => new TcpListener(IPAddress.Loopback, 0)).ToList();
        try
        {
            listeners.ForEach(l => l.Start());
            var ports = listeners.Select(l => ((IPEndPoint)l.LocalEndpoint).Port).ToList();
            return (ports[0], ports[1], ports[2]);
        }
        finally { listeners.ForEach(l => l.Stop()); }
    }

    /// <summary>
    /// Until the map port takes connections. When the server stopped first (for example another process took one of the
    /// ports between FreePorts and the bind), its exception comes out here instead of a connect to a stranger's port.
    /// </summary>
    private static async Task WaitForPort(int port, Task run)
    {
        for (var i = 0; i < 100; i++)
        {
            if (run.IsCompleted)
            {
                await run; // throws what stopped the server
                throw new InvalidOperationException("the server stopped before its map port opened");
            }
            try
            {
                using var c = new TcpClient();
                await c.ConnectAsync(IPAddress.Loopback, port);
                return;
            }
            catch (SocketException) { await Task.Delay(50); }
        }
        throw new TimeoutException($"port {port} never opened");
    }
}

// The server collections. Each one has its own ServerFixture (xunit makes one per collection definition) and the
// collections run at the same time; the classes of one collection run one after another on its server. They were
// balanced by the measured class times of 2026-12-18 (about 47 s each); a new class joins the collection with the least
// time (docs/4-status/43-testing/README.md). Process-wide state is the limit: a class that changes something every server in the
// test process shares (a plugin skill hook, Core/Skills/SkillHooks.cs) goes in PluginServerCollection, which runs alone.
[CollectionDefinition(Name)]
public sealed class ServerCollection : ICollectionFixture<ServerFixture>
{
    public const string Name = "server";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection2 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 2";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection3 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 3";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection4 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 4";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection5 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 5";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection6 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 6";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection7 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 7";
}

[CollectionDefinition(Name)]
public sealed class ServerCollection8 : ICollectionFixture<ServerFixture>
{
    public const string Name = "server 8";
}

/// <summary>
/// The classes that hook skills through plugins: SkillHooks is one table for the whole process, so a hook would reach the
/// servers of the other collections. xunit runs this collection after the parallel ones, with nothing beside it.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class PluginServerCollection : ICollectionFixture<PluginServerFixture>
{
    public const string Name = "server plugins";
}

/// <summary>
/// The fixture of PluginServerCollection. xunit starts that collection only after the parallel ones, so its server would
/// start then, alone; the first ServerFixture of the run begins it in the background instead (BeginEarly), and the
/// collection takes the running server.
/// </summary>
public sealed class PluginServerFixture : ServerFixture
{
    private static readonly Lazy<Task<Started>> Early = new(() => StartAsync());

    public static void BeginEarly() => _ = Early.Value;

    protected override Task<Started> StartServerAsync() => Early.Value;
}
