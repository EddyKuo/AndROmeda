// L1 infrastructure modules (code review §4.3 axis A item 5, docs/9-archive/91-plans/917-plugin-platform-architecture.md §4): what the
// entry program adds around a GameServer. Persistence and the GM commands are handed to GameServer.CreateAsync (it cannot
// start without them); a module such as the server MCP (RoServer.Modules.Mcp) starts on a server that is already built.
namespace RoServer.Bootstrap;

public interface IRoServerModule : IAsyncDisposable
{
    /// <summary>A short name for the log ("mcp").</summary>
    string Id { get; }

    /// <summary>After GameServer.CreateAsync and before GameServer.RunAsync opens the ports; stop ends the server.</summary>
    Task StartAsync(GameServer server, CancellationToken stop);
}

/// <summary>
/// Names an L1 module in its assembly, so ModuleLoader can find and start it from the configuration (conf/ro_server.json
/// "Modules") without the entry program naming the type. type: an IRoServerModule with a (ServerConfig) or a parameterless
/// constructor.
/// </summary>
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
public sealed class RoServerModuleAttribute(string id, Type type) : Attribute
{
    public string Id { get; } = id;
    public Type Type { get; } = type;
}
