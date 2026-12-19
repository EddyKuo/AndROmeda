// The server MCP as an L1 module (code review §6.2 Wave 1 Step 3): RoServer.Host is built with it unless published with
// -p:EnableMcp=false (then this assembly and Microsoft.AspNetCore.App are left out); ModuleLoader starts it from the
// configuration (code review §5 Wave 3).
using RoServer.Bootstrap;
using RoServer.Core.World;

// Found by Bootstrap's ModuleLoader when conf/ro_server.json turns "mcp" on (McpEnabled, Modules, or --mcp).
[assembly: RoServerModule("mcp", typeof(RoServer.Modules.Mcp.McpModule))]

namespace RoServer.Modules.Mcp;

public sealed class McpModule : IRoServerModule
{
    private readonly ServerConfig _config;
    private readonly LogRing _logs;
    private McpServerHost? _host;

    /// <summary>Create before the GameServer: log_tail keeps the console lines from the NPC load on.</summary>
    public McpModule(ServerConfig config)
    {
        _config = config;
        _logs = new LogRing().Install();
    }

    public string Id => "mcp";

    /// <summary>The HTTP endpoint once started.</summary>
    public McpServerHost? Host => _host;

    public async Task StartAsync(GameServer server, CancellationToken stop)
    {
        var config = _config;
        var tools = new McpTools(server.Api, server.Gm, new McpEventLog(server.Api.Events), config.McpDbTools ? server.Persistence.TestTools : null,
            reset => MapLoopStats.Report(server.World.LoadedMaps, reset), config.McpDbTools ? server.Persistence.Faults : null,
            server.Npcs is { } npcs ? offset => { var wall = npcs.Runtime.WallClock; npcs.Runtime.LocalNow = () => wall.GetLocalNow().DateTime + offset; return npcs.Runtime.LocalNow(); } : null,
            server.Packets, _logs, server.Network.Injector,
            config.McpDbTools && server.Npcs is { } loaded ? new RoServer.Scripting.Runtime.ScriptVarSnapshots(loaded.Runtime.Vars) : null,
            config.Resolve(config.McpTraceDir), server.Gm.Plugins);
        _host = await McpServerHost.StartAsync(tools, config.McpPort, config.Resolve(config.McpInfoFile), stop);
        Console.WriteLine($"mcp: {_host.Url} (tokens in {config.Resolve(config.McpInfoFile)})");
    }

    public async ValueTask DisposeAsync()
    {
        if (_host is not null) await _host.DisposeAsync();
    }
}
