// Code review R7-5: the entry program's modules and server are owned from the first one made; a failed step disposes
// everything acquired once, in reverse order, a failed disposal is logged without stopping the rest, and the step's own
// exception comes out (Bootstrap/HostLifetime.cs, ModuleLoader.Create).
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

public sealed class HostLifetimeTests
{
    private sealed class Part(string name, List<string> disposed, bool throwOnDispose = false) : IAsyncDisposable
    {
        public string Name => name;
        public ValueTask DisposeAsync()
        {
            lock (disposed) disposed.Add(name);
            return throwOnDispose ? ValueTask.FromException(new IOException(name + " dispose")) : ValueTask.CompletedTask;
        }
    }

    private static Task Run(List<string> disposed, List<string> log, Func<Task<Part>>? server = null, string? failStart = null,
        string? throwOnDispose = null, Func<Part, Task>? run = null) =>
        HostLifetime.RunAsync<Part, Part>(
            () => [new Part("m1", disposed, throwOnDispose == "m1"), new Part("m2", disposed, throwOnDispose == "m2"), new Part("m3", disposed, throwOnDispose == "m3")],
            server ?? (() => Task.FromResult(new Part("server", disposed, throwOnDispose == "server"))),
            (m, _) => m.Name == failStart ? Task.FromException(new InvalidOperationException(m.Name + " start")) : Task.CompletedTask,
            run ?? (_ => Task.CompletedTask),
            log.Add);

    [Fact]
    public async Task AServerThatCannotBeCreatedStillDisposesTheModules()
    {
        var (disposed, log) = (new List<string>(), new List<string>());
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Run(disposed, log, server: () => Task.FromException<Part>(new InvalidOperationException("no database"))));
        Assert.Equal("no database", e.Message);
        Assert.Equal(["m3", "m2", "m1"], disposed); // before R7-5 none: the modules were made outside the try
    }

    [Fact]
    public async Task ASecondModuleThatFailsToStartStopsTheServerAndEveryModule()
    {
        var (disposed, log) = (new List<string>(), new List<string>());
        var ran = false;
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() => Run(disposed, log, failStart: "m2", run: _ => { ran = true; return Task.CompletedTask; }));
        Assert.Equal("m2 start", e.Message);
        Assert.False(ran);
        Assert.Equal(["server", "m3", "m2", "m1"], disposed); // before R7-5 the server's shutdown was skipped
    }

    [Fact]
    public async Task ADisposalThatThrowsIsLoggedAndTheRestStillRun()
    {
        var (disposed, log) = (new List<string>(), new List<string>());
        await Run(disposed, log, throwOnDispose: "m3");
        Assert.Equal(["server", "m3", "m2", "m1"], disposed);
        Assert.Contains(log, l => l.Contains("m3 dispose", StringComparison.Ordinal));

        // with a failure of its own, that failure comes out, not the disposal's
        (disposed, log) = ([], []);
        var e = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Run(disposed, log, throwOnDispose: "server", run: _ => Task.FromException(new InvalidOperationException("port taken"))));
        Assert.Equal("port taken", e.Message);
        Assert.Equal(["server", "m3", "m2", "m1"], disposed);
    }

    // ModuleLoader.Create: a module whose constructor throws does not leak the ones made before it
    public static readonly List<string> Made = [];

    public sealed class GoodModule : IRoServerModule
    {
        public string Id => "good";
        public Task StartAsync(GameServer server, CancellationToken stop) => Task.CompletedTask;
        public ValueTask DisposeAsync()
        {
            lock (Made) Made.Add("good disposed");
            return ValueTask.CompletedTask;
        }
    }

    public sealed class BrokenModule : IRoServerModule
    {
        public BrokenModule() => throw new InvalidOperationException("broken module");
        public string Id => "broken";
        public Task StartAsync(GameServer server, CancellationToken stop) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public void AModuleThatCannotBeMadeDisposesTheOnesBeforeIt()
    {
        var available = new Dictionary<string, RoServerModuleAttribute>
        {
            ["good"] = new("good", typeof(GoodModule)),
            ["broken"] = new("broken", typeof(BrokenModule)),
        };
        lock (Made) Made.Clear();
        var e = Assert.ThrowsAny<Exception>(() => ModuleLoader.Create(new ServerConfig(), ["good", "broken"], available, _ => { }));
        Assert.Equal("broken module", (e.InnerException ?? e).Message);
        lock (Made) Assert.Equal(["good disposed"], Made);
    }
}
