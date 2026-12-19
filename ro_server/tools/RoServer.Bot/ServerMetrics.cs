// Reads ro_server's map loop timings through its MCP endpoint (tool map_loop,
// src/RoServer.Modules.Mcp/McpToolSet.cs). The server writes the endpoint and its
// tokens to build/ro_server_mcp.json when started with --mcp. MCP over
// streamable HTTP: one JSON-RPC tools/call per request (the server is
// stateless), the answer comes as JSON or as server-sent events
// (McpJsonRpcClient, tools/RoServer.Tooling).
using System.Text.Json.Nodes;
using RoServer.Tooling;

namespace RoServer.Bot;

public sealed class ServerMetrics : IDisposable
{
    private readonly McpJsonRpcClient _mcp;

    private ServerMetrics(McpJsonRpcClient mcp) => _mcp = mcp;

    public int? Pid => _mcp.Pid;

    /// <summary>null when the info file is missing (server started without --mcp).</summary>
    public static ServerMetrics? FromInfoFile(string path)
    {
        if (!File.Exists(path)) return null;
        var mcp = McpJsonRpcClient.FromInfoFile(path, TimeSpan.FromSeconds(15));
        // map_loop(reset: true) needs the control token (McpTools.MapLoop)
        if (!mcp.HasToken("control"))
        {
            mcp.Dispose();
            throw new InvalidDataException($"{path}: no control token");
        }
        return new ServerMetrics(mcp);
    }

    /// <summary>The tool's value: one entry per map with pumps, jobs and p50/p95/p99/max/mean ms.</summary>
    public async Task<JsonArray> MapLoopAsync(bool reset)
    {
        var result = await CallAsync("map_loop", new JsonObject { ["reset"] = reset });
        if ((string?)result["code"] is { } code && code != "Ok" && code != "ok")
            throw new InvalidOperationException($"map_loop answered {code}");
        return result["value"]?.AsArray() ?? [];
    }

    /// <summary>How many players list_sessions shows.</summary>
    public async Task<int> SessionCountAsync()
    {
        var result = await CallAsync("list_sessions", []);
        return result["value"] is JsonArray a ? a.Count : 0;
    }

    /// <summary>CPU seconds and working set of the server process, when it runs on this machine.</summary>
    public (double CpuSeconds, long WorkingSetBytes)? Process()
    {
        if (Pid is not { } pid) return null;
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById(pid);
            return (p.TotalProcessorTime.TotalSeconds, p.WorkingSet64);
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
    }

    private Task<JsonNode> CallAsync(string tool, JsonObject arguments) => _mcp.CallAsync(tool, "control", arguments);

    public void Dispose() => _mcp.Dispose();
}
