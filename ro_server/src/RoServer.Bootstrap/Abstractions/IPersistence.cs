// The storage of a server (code review §6.2 Wave 1 Steps 3-4): GameServer.CreateAsync takes it, so RoServer.Bootstrap
// does not reference the PostgreSQL module (RoServer.Modules.Persistence, its PostgresPersistence).
using RoServer.Core.World;
using RoServer.Scripting.Runtime;

namespace RoServer.Bootstrap;

public interface IPersistence
{
    IAccountStore Accounts { get; }
    ICharStore Chars { get; }
    IPlayerStore Players { get; }
    IAutotradeStore Autotrade { get; }

    /// <summary>
    /// The world's stores: economy, market (cart, vending, buying store, mail), guilds with their storage and castles,
    /// parties and friends, NPC market and barter stock, family and the fame lists; and the world of the player loads
    /// (the homunculus and mercenary a load attaches). Call once, before the Game API is built.
    /// </summary>
    void Attach(GameWorld world);

    /// <summary>What the world reads at the start: the clans, then the fame lists (char_read_fame_list).</summary>
    Task LoadWorldAsync(GameWorld world);

    /// <summary>The script variables in the database; the player saves load and write them with the character from now on.</summary>
    IScriptVarStore ScriptVariables(ScriptVariables vars, Action<string> log);

    /// <summary>db_snapshot / db_restore / db_diff for the server MCP (only on a test database, ServerConfig.McpDbTools).</summary>
    IDbTestTools TestTools { get; }

    /// <summary>fault_inject for the server MCP (test database only).</summary>
    IDbFaults Faults { get; }

    /// <summary>The L2 plugins' key / value store (IPluginContext.Store, table plugin_kv).</summary>
    RoServer.Scripting.ContentHost.IPluginKeyValues PluginValues { get; }
}
