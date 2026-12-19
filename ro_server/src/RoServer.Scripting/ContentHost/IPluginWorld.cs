// What the plugin host needs from the server for L2 plugins (docs/9-archive/91-plans/917-plugin-platform-architecture.md
// §4.1, code review §5 Wave 3), besides placing NPCs (IContentWorld): the dynamic @ command table, the item use and
// skill hook tables and the map enter / leave listeners. RoServer.Bootstrap's ContentSetup implements it on the game
// world (Core/Data/PluginCommands.cs, Core/Items/ItemUseHooks.cs, Core/Skills/SkillHooks.cs, Core/World/UnitMapLifecycle.cs);
// tests use a fake. A host whose world is only an IContentWorld refuses plugins that declare any of these.
// Written for ro_server.
using RoServer.GameApi;

namespace RoServer.Scripting.ContentHost;

/// <summary>A plugin command as the server's command table keeps it. Run is the host's wrapper (tracked, never throws).</summary>
public sealed record PluginCommandRegistration(
    string Name, IReadOnlyList<int> Groups, IReadOnlyList<int> CharGroups, string Owner, Func<PluginCommand, Task<CommandResult>> Run);

public interface IPluginWorld : IContentWorld
{
    /// <summary>Why the server cannot take this command name (a rAthena command or alias, taken already), or null.</summary>
    string? CheckCommand(string name);

    /// <summary>Adds the command to the server's table; dispose to take it away. Throws when the name is taken.</summary>
    IDisposable AddCommand(PluginCommandRegistration command);

    /// <summary>Why this item cannot be hooked (unknown item, hooked already), or null.</summary>
    string? CheckItemHook(int itemId);

    /// <summary>Hooks the item's use; dispose to take it away. Throws when the item is hooked already.</summary>
    IDisposable AddItemUseHook(int itemId, Func<ItemUseCall, bool> hook);

    /// <summary>Why this skill cannot be hooked (unknown skill, the server checks its class, hooked already), or null.</summary>
    string? CheckSkillHook(int skillId);

    /// <summary>Hooks the skill's effect; dispose to take it away. Throws when the skill is hooked already.</summary>
    IDisposable AddSkillHook(int skillId, SkillHook hook);

    /// <summary>Adds a map enter / leave listener for every map; dispose to take it away.</summary>
    IDisposable AddMapListener(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving);
}
