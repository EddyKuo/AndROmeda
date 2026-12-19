// A small client of ro_server's MCP (src/RoServer.Modules.Mcp, PRD §11.1), shared by ro_bot (map_loop, list_sessions)
// and ro_diff (db_snapshot / db_restore and the test tools). MCP over streamable HTTP: one stateless JSON-RPC
// tools/call per POST, with the bearer token of the level asked for. The server writes its endpoint and tokens to an
// info file ({"url", "tokens": {level: token}, "pid"}) when started with --mcp.
//
// The answer comes as plain JSON or as a server-sent event stream. An event stream is cut as the SSE format says
// (https://html.spec.whatwg.org/multipage/server-sent-events.html#event-stream-interpretation): events end at a blank
// line, the "data:" lines of one event are joined with "\n" (one space after the colon dropped), and the event that is
// the JSON-RPC response to this request's id is used; other events (notifications) are skipped.
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RoServer.Tooling;

public sealed class McpJsonRpcClient : IDisposable
{
    private readonly HttpClient _http;
    private readonly IReadOnlyDictionary<string, string> _tokens;
    private int _id;

    public McpJsonRpcClient(string url, IReadOnlyDictionary<string, string> tokens, TimeSpan timeout, int? pid = null)
    {
        Url = url;
        _tokens = tokens;
        Pid = pid;
        _http = new HttpClient { Timeout = timeout };
    }

    public string Url { get; }

    /// <summary>The server's process id, when the info file has it.</summary>
    public int? Pid { get; }

    public bool HasToken(string level) => _tokens.ContainsKey(level);

    /// <summary>Reads the info file the server writes with --mcp.</summary>
    public static McpJsonRpcClient FromInfoFile(string path, TimeSpan timeout)
    {
        var info = JsonNode.Parse(File.ReadAllText(path)) ?? throw new InvalidDataException($"{path}: empty");
        var url = (string?)info["url"] ?? throw new InvalidDataException($"{path}: no url");
        var tokens = info["tokens"]?.AsObject().ToDictionary(kv => kv.Key, kv => (string)kv.Value!)
                     ?? throw new InvalidDataException($"{path}: no tokens");
        return new McpJsonRpcClient(url, tokens, timeout, (int?)info["pid"]);
    }

    /// <summary>Calls a tool with the token of level; returns the ToolResult JSON ({"code", "value", "message"}).</summary>
    /// <exception cref="HttpRequestException">The server answered with an HTTP error status.</exception>
    /// <exception cref="InvalidDataException">A JSON-RPC error, or an answer without a result.</exception>
    public async Task<JsonNode> CallAsync(string tool, string level, object arguments, CancellationToken ct = default)
    {
        var token = _tokens.TryGetValue(level, out var t) ? t : throw new InvalidDataException($"no {level} token for the server MCP");
        var id = Interlocked.Increment(ref _id);
        var body = JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method = "tools/call", @params = new { name = tool, arguments } });
        using var request = new HttpRequestMessage(HttpMethod.Post, Url) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Headers.Accept.ParseAdd("application/json");
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await _http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"{tool}: HTTP {(int)response.StatusCode} {text}", null, response.StatusCode);
        var rpc = Response(text, response.Content.Headers.ContentType?.MediaType, id) ?? throw new InvalidDataException($"{tool}: empty answer");
        if (rpc["error"] is { } error) throw new InvalidDataException($"{tool}: {error.ToJsonString()}");
        var content = (string?)rpc["result"]?["content"]?[0]?["text"] ?? throw new InvalidDataException($"{tool}: no content in {rpc.ToJsonString()}");
        return JsonNode.Parse(content) ?? throw new InvalidDataException($"{tool}: empty result");
    }

    public static bool IsOk(JsonNode r) => string.Equals((string?)r["code"], "ok", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The JSON-RPC response in an answer body: the body itself for JSON, or for an event stream the event whose id is
    /// id (else the last event that is a response at all). Null when there is none.
    /// </summary>
    internal static JsonNode? Response(string body, string? mediaType, int id)
    {
        if (mediaType != "text/event-stream") return body.Length == 0 ? null : JsonNode.Parse(body);
        JsonNode? last = null;
        foreach (var data in SseData(body))
        {
            JsonNode? node;
            try { node = JsonNode.Parse(data); }
            catch (JsonException) { continue; }
            if (node is not JsonObject o || (o["result"] is null && o["error"] is null)) continue;
            if (o["id"] is JsonValue v && v.TryGetValue<int>(out var got) && got == id) return node;
            last = node;
        }
        return last;
    }

    /// <summary>The data of each event of an event stream, in order (events without data are left out).</summary>
    internal static IEnumerable<string> SseData(string body)
    {
        var data = new StringBuilder();
        var hasData = false;
        foreach (var raw in body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n'))
        {
            if (raw.Length == 0)
            {
                if (hasData) yield return data.ToString();
                data.Clear();
                hasData = false;
                continue;
            }
            if (raw[0] == ':') continue; // a comment
            var colon = raw.IndexOf(':', StringComparison.Ordinal);
            var field = colon < 0 ? raw : raw[..colon];
            if (field != "data") continue;
            var value = colon < 0 ? "" : raw[(colon + 1)..];
            if (value.StartsWith(' ')) value = value[1..];
            if (hasData) data.Append('\n');
            data.Append(value);
            hasData = true;
        }
        if (hasData) yield return data.ToString(); // a stream that ends without the blank line
    }

    public void Dispose() => _http.Dispose();
}
