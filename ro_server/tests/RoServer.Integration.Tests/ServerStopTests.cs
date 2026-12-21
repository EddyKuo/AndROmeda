// Code review R7-3: a stop closes the connections and waits for their handlers (LeaveAsync, the logout saves) before the
// final save, so what a player did while the server stopped is saved and nobody acts after it.
using RoServer.Protocol;

namespace RoServer.Integration.Tests;

/// <summary>A server of its own that a test stops (ServerFixture's server is shared by a collection).</summary>
public sealed class StoppableServerFixture : ServerFixture
{
    public CancellationTokenSource Stop { get; private set; } = null!;
    public Task Run { get; private set; } = null!;

    protected override async Task<Started> StartServerAsync()
    {
        var started = await StartAsync();
        (Stop, Run) = (started.Stop, started.Run);
        return started;
    }
}

public sealed class ServerStopTests(StoppableServerFixture f) : IClassFixture<StoppableServerFixture>
{
    [Fact]
    public async Task AStopClosesTheConnectionsAndSavesWhatTheyDidLast()
    {
        var user = await f.NewAccountWithCharAsync("prontera", 150, 180);
        var c = new TestClient(f);
        await using var _ = c;
        await c.EnterMapAsync(user);
        var cid = (int)c.CharList!.Characters[0].Gid;
        RoServer.Core.Units.Player? p = null;
        await TestWait.Until(() => (p = f.Server.World.OnlineByChar(cid)) is { OnMap: true });

        // a walk the server accepts while it stops
        await c.Map!.SendAsync(new CzRequestMove2 { Dest = new Pos(156, 180, 0) });
        await TestWait.Until(() => p!.X != 150, what: "the walk started");
        await f.Stop.CancelAsync();
        await f.Run.WaitAsync(TimeSpan.FromSeconds(60));

        // the connection was closed and its handler ran (LeaveAsync): the player is out before the final save
        await Assert.ThrowsAsync<EndOfStreamException>(async () => { while (true) await c.Map.ExpectAsync(0xffff, 5); });
        Assert.Null(f.Server.World.OnlineByChar(cid));
        var row = await f.Server.Chars.GetAsync(cid);
        Assert.Equal(("prontera", p!.X, p.Y), (row!.LastMap, (int)row.LastX, (int)row.LastY));
    }
}
