// What the server MCP (Mcp/) and the chat path use of the GM commands, the database test tools and the map server,
// as interfaces (code review §6.2 Wave 1 Step 2): Mcp/ names none of Gm/, Persistence/ or Network/.
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Bootstrap;

/// <summary>The reply of a GM command; lines are separated by '\n' (clif_displaymessage sends each non-empty line).</summary>
public sealed record GmCommandResult(bool Ok, string Message);

/// <summary>Runs a GM command line (@warp ..., #item ...) for a caller: MCP gm_command, script atcommand.</summary>
public interface IGmCommandRunner
{
    Task<GmCommandResult> RunAsync(Caller caller, int callerCharId, string text);
}

/// <summary>The @ / # part of a player's chat line (is_atcommand type 1).</summary>
public interface IGmCommandDispatcher
{
    /// <summary>
    /// message: the chat line without "name : ". True when it was taken as a command (the replies are sent); false when
    /// it is normal chat (not a command, a command the group may not use, MF_NOCOMMAND, an NPC dialog).
    /// </summary>
    Task<bool> TryHandleChatAsync(Player p, string message);
}

/// <summary>The GM commands of a server: the runner, the chat dispatcher and the hooks GameServer fills in.</summary>
public interface IGmCommands : IGmCommandRunner, IGmCommandDispatcher
{
    /// <summary>@reloadnpcfile, @loadnpc, @unloadnpcfile: (path, unload, load) -> (unloaded, loaded); null when no NPCs are loaded.</summary>
    Func<string, bool, bool, Task<(bool Unloaded, bool Loaded)>>? NpcFile { get; set; }

    /// <summary>@plugins, @loadplugin, @reloadplugin, @unloadplugin (0.55); null when no plugins load.</summary>
    IPluginAdmin? Plugins { get; set; }
}

/// <summary>
/// The L2 plugin folders of a running server (Game API 0.55): @plugins / @loadplugin / @reloadplugin / @unloadplugin
/// and the MCP plugin_* tools. ContentSetup implements it over PluginHost.
/// </summary>
public interface IPluginAdmin
{
    /// <summary>The plugin folder (full path); null when the server loads no plugin folder.</summary>
    string? Directory { get; }

    /// <summary>The loaded folders and "id version" of their plugins.</summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>> Loaded { get; }

    /// <summary>Loads or reloads a folder (unloads it when its DLLs are gone or it is disabled); null on success, else the errors.</summary>
    Task<IReadOnlyList<string>?> LoadAsync(string folder);

    /// <summary>Unloads a folder; false when it is not loaded.</summary>
    Task<bool> UnloadAsync(string folder);
}

/// <summary>Rows that differ in one table: in the live database only (Added) or in the snapshot only (Removed).</summary>
public sealed record DbTableDiff(string Table, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);

/// <summary>Database snapshots of the test database (MCP db_snapshot, db_restore, db_diff).</summary>
public interface IDbTestTools
{
    /// <summary>The snapshot schema of a name; ArgumentException when the name is not allowed.</summary>
    string SnapshotName(string name);
    Task<bool> ExistsAsync(string name);
    Task SnapshotAsync(string name);
    Task RestoreAsync(string name);
    Task DropAsync(string name);
    Task<IReadOnlyList<DbTableDiff>> DiffAsync(string name);
}

/// <summary>Fault injection for the test database (MCP fault_inject / fault_clear).</summary>
public interface IDbFaults
{
    /// <summary>Fails the next count economy commits (-1: until cleared).</summary>
    void Arm(int count = -1);
    /// <summary>The nth economy commit from now kills the process before COMMIT.</summary>
    void ArmKill(int nth);
    void Clear();
}

/// <summary>Client packets handled on a player's map connection as if the client had sent them (MCP inject_packet).</summary>
public interface IPacketInjector
{
    /// <summary>Why the bytes are not a map server packet a client may send; null when they are.</summary>
    string? Check(byte[] bytes);
    /// <summary>Null when done; otherwise why not.</summary>
    Task<string?> InjectAsync(int accountId, byte[] bytes);
}
