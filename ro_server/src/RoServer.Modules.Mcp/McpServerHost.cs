// The server MCP endpoint (PRD §11.1): MCP over HTTP (streamable HTTP, official
// ModelContextProtocol C# SDK) on 127.0.0.1 only. Like the client's control
// socket (docs/2-dev/21-client/214-mcp-control.md §1), a token is made at start-up and
// written to an info file with the port; there is one token per permission level
// (observe, control, admin), sent as "Authorization: Bearer <token>".
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using RoServer.GameApi;

namespace RoServer.Modules.Mcp;

public sealed class McpServerHost : IAsyncDisposable
{
    public const string LevelKey = "ro.mcp.level";

    private readonly WebApplication _app;

    private McpServerHost(WebApplication app, string url, IReadOnlyDictionary<McpLevel, string> tokens)
    {
        _app = app;
        Url = url;
        Tokens = tokens;
    }

    /// <summary>The MCP endpoint, e.g. http://127.0.0.1:54321/mcp.</summary>
    public string Url { get; }
    public IReadOnlyDictionary<McpLevel, string> Tokens { get; }

    /// <param name="port">0 picks a free port.</param>
    /// <param name="infoFile">Where {"url","tokens","pid"} is written; null writes nothing.</param>
    public static async Task<McpServerHost> StartAsync(McpTools tools, int port, string? infoFile, CancellationToken ct = default)
    {
        var tokens = Enum.GetValues<McpLevel>().ToDictionary(l => l, _ => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)));
        var byToken = tokens.ToDictionary(kv => kv.Value, kv => kv.Key);

        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, port));
        builder.Services.AddSingleton(tools);
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddMcpServer(o => o.ServerInfo = new() { Name = "ro-server", Version = ApiVersion.Current })
            .WithHttpTransport(o => o.Stateless = true)
            .WithTools<McpToolSet>();
        var app = builder.Build();
        app.Use(async (ctx, next) =>
        {
            var auth = ctx.Request.Headers.Authorization.ToString();
            if (!auth.StartsWith("Bearer ", StringComparison.Ordinal) || !byToken.TryGetValue(auth[7..].Trim(), out var level))
            {
                ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await ctx.Response.WriteAsync("bad_token", ctx.RequestAborted);
                return;
            }
            ctx.Items[LevelKey] = level;
            await next(ctx);
        });
        app.MapMcp("/mcp");
        try { return await StartedAsync(app, tokens, infoFile, ct); }
        catch
        {
            // R7-5: a start that fails after the build (the port, the info file) does not keep the app and its port
            try { await app.StopAsync(CancellationToken.None); }
            catch (Exception ex) { Console.Error.WriteLine($"mcp: stop after a failed start: {ex.Message}"); }
            await app.DisposeAsync();
            throw;
        }
    }

    private static async Task<McpServerHost> StartedAsync(WebApplication app, Dictionary<McpLevel, string> tokens, string? infoFile,
        CancellationToken ct)
    {
        await app.StartAsync(ct);

        var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.First();
        var url = address.Replace("[::1]", "127.0.0.1").TrimEnd('/') + "/mcp";
        if (infoFile is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(infoFile))!);
            await File.WriteAllTextAsync(infoFile, JsonSerializer.Serialize(new
            {
                url,
                tokens = tokens.ToDictionary(kv => kv.Key.ToString().ToLowerInvariant(), kv => kv.Value),
                pid = Environment.ProcessId,
            }), ct);
        }
        return new McpServerHost(app, url, tokens);
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}
