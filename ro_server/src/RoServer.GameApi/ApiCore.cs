// Game API basics (docs/2-dev/22-server/227-csharp-server-prd.md §5): who is calling,
// for whom, result codes, and the version callers depend on. Everything here
// is a plain value so a call can be serialised (P2, §5.10).
using System.Text.Json.Serialization;

namespace RoServer.GameApi;

/// <summary>API version (P7): new operations or fields raise Minor, changed meaning or removals raise Major.</summary>
public static class ApiVersion
{
    public const int Major = 0;
    public const int Minor = 58;
    public static string Current => $"{Major}.{Minor}";
}

/// <summary>
/// Who makes the call (§5.3, §5.11); decides what is allowed (P8). Plugin (0.55): an L2 plugin's NPC, hook, timer or
/// command; it may use what content may (and a command what its GM may) in the Game API areas the plugin declared.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<CallerKind>))]
public enum CallerKind { System, NpcScript, Content, Gm, Mcp, Plugin }

/// <summary>server MCP permission levels (§11).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<McpLevel>))]
public enum McpLevel { Observe, Control, Admin }

public sealed record Caller(CallerKind Kind, int NpcId = 0, int AccountId = 0, int GmLevel = 0, McpLevel Mcp = McpLevel.Observe)
{
    /// <summary>A Plugin caller's plugin (PluginMetadata.Id); null for every other kind.</summary>
    public string? PluginId { get; init; }

    /// <summary>
    /// The Game API areas a Plugin caller's plugin declared (PluginMetadata.Permissions or config.json "Permissions"):
    /// "Group" or "Group.Operation" (Permissions.Declares); null for every other kind.
    /// </summary>
    public IReadOnlyList<string>? PluginGrants { get; init; }

    public static Caller System { get; } = new(CallerKind.System);
    public static Caller Npc(int npcId) => new(CallerKind.NpcScript, NpcId: npcId);
    public static Caller Gm(int accountId, int level) => new(CallerKind.Gm, AccountId: accountId, GmLevel: level);
    public static Caller McpTool(McpLevel level) => new(CallerKind.Mcp, Mcp: level);

    /// <summary>
    /// An L2 plugin (0.55). accountId / gmLevel: the GM who typed the plugin's command (the GM caller it used to run as);
    /// 0 for its NPCs, hooks and timers.
    /// </summary>
    public static Caller Plugin(string pluginId, IReadOnlyList<string> grants, int npcId = 0, int accountId = 0, int gmLevel = 0) =>
        new(CallerKind.Plugin, NpcId: npcId, AccountId: accountId, GmLevel: gmLevel) { PluginId = pluginId, PluginGrants = grants };
}

/// <summary>Context of every command and query (§5.3).</summary>
/// <param name="Subject">Character id the call acts on (rAthena's attached player); 0 for none.</param>
/// <param name="Session">Dialog session id; 0 outside a dialog.</param>
public sealed record CallContext(Caller Caller, int Subject = 0, long Session = 0, string? ApiVersion = null)
{
    /// <summary>API version the caller depends on; defaults to <see cref="global::RoServer.GameApi.ApiVersion.Current"/>
    /// (a default parameter must be a constant, so it is filled in here and never falls behind a Minor raise).</summary>
    public string ApiVersion { get; init; } = ApiVersion ?? global::RoServer.GameApi.ApiVersion.Current;
}

/// <summary>Game failures are results, not exceptions (§5.6).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ResultCode>))]
public enum ResultCode
{
    Ok,
    NotEnoughItems,
    NotEnoughZeny,
    Overweight,
    InventoryFull,
    NoSubject,
    SessionClosed,
    Cancelled,
    NotFound,
    /// <summary>Usage error: bad argument.</summary>
    InvalidArgument,
    /// <summary>Usage error: the caller may not use this operation.</summary>
    NotPermitted,
    /// <summary>The cell or target exists but cannot be used (wall, offline player).</summary>
    Unavailable,
}

public readonly record struct ApiResult(ResultCode Code)
{
    public bool Ok => Code == ResultCode.Ok;
    public static ApiResult Success { get; } = new(ResultCode.Ok);
    public static implicit operator ApiResult(ResultCode code) => new(code);
}

public readonly record struct ApiResult<T>(ResultCode Code, T? Value)
{
    public bool Ok => Code == ResultCode.Ok;
    public static ApiResult<T> Success(T value) => new(ResultCode.Ok, value);
    public static implicit operator ApiResult<T>(ResultCode code) => new(code, default);
}
