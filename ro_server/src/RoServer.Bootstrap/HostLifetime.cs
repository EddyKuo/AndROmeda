// Code review R7-5: the entry program's resources (the L1 modules, then the GameServer) are owned from the first one
// acquired. Before, the modules were created outside the try, so a failure creating the server skipped their cleanup;
// a module whose StartAsync failed skipped the server's shutdown; and one DisposeAsync that threw stopped the later ones.
namespace RoServer.Bootstrap;

public static class HostLifetime
{
    /// <summary>
    /// createModules, createServer, each module's start in order, then run. Whatever was acquired is disposed once, in
    /// reverse order (the server, then the modules from the last), also when a step failed; a failed disposal is logged
    /// and the next one still runs. The step's own exception is what comes out.
    /// </summary>
    public static async Task RunAsync<TModule, TServer>(Func<IReadOnlyList<TModule>> createModules, Func<Task<TServer>> createServer,
        Func<TModule, TServer, Task> startModule, Func<TServer, Task> run, Action<string> log)
        where TModule : IAsyncDisposable where TServer : IAsyncDisposable
    {
        var owned = new List<(string Name, IAsyncDisposable Resource)>();
        try
        {
            var modules = createModules();
            owned.AddRange(modules.Select(m => (Name(m), (IAsyncDisposable)m)));
            var server = await createServer();
            owned.Add(("server", server));
            foreach (var module in modules) await startModule(module, server);
            await run(server);
        }
        finally
        {
            owned.Reverse();
            await DisposeAllAsync(owned, log);
        }
    }

    /// <summary>Disposes each in the order given; a failure is logged and does not stop the rest.</summary>
    public static async Task DisposeAllAsync(IEnumerable<(string Name, IAsyncDisposable Resource)> resources, Action<string> log)
    {
        foreach (var (name, resource) in resources)
        {
            try { await resource.DisposeAsync(); }
            catch (Exception ex) { log($"{name}: cleanup failed: {ex}"); }
        }
    }

    private static string Name(object module) => module is IRoServerModule m ? m.Id : module.GetType().Name;
}
