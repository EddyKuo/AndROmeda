// Code review R7-4: a port that cannot be bound stops the server at once, with its own error, and frees the others; a
// required part that fails stops the rest.
using System.Net;
using System.Net.Sockets;
using RoServer.Bootstrap;
using RoServer.Core.Data;
using RoServer.Core.World;
using RoServer.Modules.Gm;
using RoServer.Modules.Network;
using RoServer.Modules.Persistence;
using RoServer.Protocol;
using Testcontainers.PostgreSql;

namespace RoServer.Integration.Tests;

public sealed class RequiredTasksTests
{
    [Fact]
    public async Task AFailingPartStopsTheOthersAndItsErrorComesOut()
    {
        var failure = new InvalidOperationException("port taken");
        var others = 0;
        async Task Waits(CancellationToken ct)
        {
            try { await Task.Delay(Timeout.Infinite, ct); }
            catch (OperationCanceledException) { Interlocked.Increment(ref others); }
        }
        using var stop = new CancellationTokenSource();
        var run = RequiredTasks.RunAsync(stop.Token, Waits, _ => throw failure, Waits);
        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(TimeSpan.FromSeconds(10)));
        Assert.Same(failure, thrown);
        Assert.Equal(2, others);
        Assert.False(stop.IsCancellationRequested); // the caller's token is left alone
    }

    [Fact]
    public async Task AStopIsNotAFailure()
    {
        using var stop = new CancellationTokenSource();
        var run = RequiredTasks.RunAsync(stop.Token, ct => Task.Delay(Timeout.Infinite, ct), ct => Task.Delay(Timeout.Infinite, ct));
        await stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(10));
    }
}

public sealed class PacketListenerStartTests
{
    private static bool Free(int port)
    {
        var l = new TcpListener(IPAddress.Loopback, port);
        try { l.Start(); return true; }
        catch (SocketException) { return false; }
        finally { l.Stop(); }
    }

    [Fact]
    public void ATakenPortFailsTheStartAndReleasesTheOthers()
    {
        var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        try
        {
            var port = ((IPEndPoint)taken.LocalEndpoint).Port;
            PacketListener New(string name, int p) => new(name, "127.0.0.1", p, new PacketLengths(), _ => Task.CompletedTask);
            PacketListener[] listeners = [New("login", 0), New("char", 0), New("map", port)];
            var e = Assert.Throws<SocketException>(() => PacketListener.StartAll(listeners));
            Assert.Equal(SocketError.AddressAlreadyInUse, e.SocketErrorCode);
            Assert.All(listeners, l => Assert.Equal(0, l.Port)); // released
        }
        finally { taken.Stop(); }
    }
}

public sealed class ServerStartTests
{
    [Fact]
    public async Task ATakenMapPortStopsTheServerAndFreesTheOtherPorts()
    {
        var config = ServerConfig.Load(null);
        var data = Task.Run(() => GameData.Load(new RathenaPaths(config.Resolve(config.RathenaPath), config.Resolve("data/import"))));
        await using var pg = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await pg.StartAsync();
        config.Database = pg.GetConnectionString();
        config.PasswordIterations = 1000;
        config.LoadNpcs = false; // not needed to open the ports
        var db = new Db(config.Database);
        db.Migrate();
        using var taken = new TcpListener(IPAddress.Loopback, 0);
        taken.Start();
        try
        {
            var free = new TcpListener[] { new(IPAddress.Loopback, 0), new(IPAddress.Loopback, 0) };
            foreach (var l in free) l.Start();
            (config.LoginPort, config.CharPort) = (((IPEndPoint)free[0].LocalEndpoint).Port, ((IPEndPoint)free[1].LocalEndpoint).Port);
            foreach (var l in free) l.Stop();
            config.MapPort = ((IPEndPoint)taken.LocalEndpoint).Port;
            config.BindIp = "127.0.0.1";

            var server = await GameServer.CreateAsync(config, await data, new PostgresPersistence(db), GmModule.Create, ServerNetwork.Create);
            using var stop = new CancellationTokenSource();
            var run = server.RunAsync(stop.Token);
            // before R7-4 the login and char ports kept running until the stop: the wait timed out
            var e = await Assert.ThrowsAsync<SocketException>(() => run.WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.Equal(SocketError.AddressAlreadyInUse, e.SocketErrorCode);
            foreach (var port in new[] { config.LoginPort, config.CharPort })
            {
                var l = new TcpListener(IPAddress.Loopback, port);
                l.Start(); // free again
                l.Stop();
            }
        }
        finally { taken.Stop(); }
    }
}
