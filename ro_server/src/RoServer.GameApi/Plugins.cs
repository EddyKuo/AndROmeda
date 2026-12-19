// L2 game plugins (docs/9-archive/91-plans/917-plugin-platform-architecture.md §3-5, code review §5 Wave 3): the contract
// between a plugin assembly (only RoServer.GameApi and the BCL) and the plugin host (RoServer.Scripting/ContentHost
// PluginHost). A plugin extends IContentRegistry: besides NPCs, events and timers it declares @ commands, item use and
// skill hooks, map enter / leave watchers and background work, and reads plugins/<id>/config.json. Like a content module
// it only declares in Load; the host checks every declaration against the server and the other plugins, starts them all
// or none, and takes all of them away again on unload or reload. Written for ro_server (not rAthena).
namespace RoServer.GameApi;

/// <summary>Who a plugin is. Id is unique among the loaded plugins (a second plugin with the same id is refused).</summary>
public sealed record PluginMetadata(string Id, Version Version, string Description = "")
{
    /// <summary>
    /// The Game API areas the plugin uses (0.55): "*", a group ("Player", "Inventory", "Broadcast"...), "Group.*" or one
    /// operation ("Inventory.Give"). Its NPCs, hooks, timers and commands run as Caller kind Plugin and every call outside
    /// these answers NotPermitted; Dialog is always allowed. plugins/&lt;folder&gt;/config.json "Permissions" (a JSON array)
    /// replaces this list. An entry that names no group refuses the load.
    /// </summary>
    public IReadOnlyList<string> Permissions { get; init; } = [];
}

/// <summary>
/// A game plugin. The host creates every public, non-abstract class with a public parameterless constructor that
/// implements this interface, calls Load once per load (declarations only) and Unload once when this load is dropped
/// for good (unload, or a reload replaced it).
/// </summary>
public interface IRoPlugin
{
    PluginMetadata Meta { get; }

    void Load(IPluginContext plugin);

    /// <summary>The plugin's own clean-up; the host has already taken away everything declared through the context.</summary>
    void Unload();
}

/// <summary>What a plugin declares in Load; everything lives until the plugin is unloaded or reloaded.</summary>
public interface IPluginContext : IContentRegistry
{
    /// <summary>PluginMetadata.Id of the plugin being loaded.</summary>
    string PluginId { get; }

    /// <summary>
    /// plugins/&lt;folder&gt;/config.json, top-level properties: a JSON string as its text, anything else as its raw JSON.
    /// Empty when the plugin has no config.json.
    /// </summary>
    IReadOnlyDictionary<string, string> Config { get; }

    /// <summary>
    /// An @ / # command. The name may not be one of rAthena's commands or aliases, nor another plugin's command. Who may
    /// use it: groups.yml all_commands, or the group ids of DefaultGroups / CharGroups; config.json "CommandGroups" /
    /// "CharCommandGroups" ({"name": [ids]}) replace them. handler runs off the map actor; the unload waits for it.
    /// </summary>
    void Command(CommandSpec spec, Func<PluginCommand, ValueTask<CommandResult>> handler);

    /// <summary>
    /// Runs where pc_useitem would run the item's script, after every check, the use ack and the consume. Return true
    /// when the plugin handled the use (the script does not run), false to let the script run. Runs on the player's map
    /// actor: keep it short and do not wait on other maps. One hook per item id among all plugins.
    /// </summary>
    void HookItemUse(int itemId, Func<ItemUseCall, bool> handler);

    /// <summary>
    /// Wraps the skill's built-in effect (skill_castend_nodamage_id / damage_id / pos2). One hook per skill id among all
    /// plugins. Runs on the caster's map actor.
    /// </summary>
    void HookSkill(int skillId, SkillHook hook);

    /// <summary>Told after a unit entered a map (last step) and before it leaves one (first step), on that map's actor.</summary>
    void OnMapUnit(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving);

    /// <summary>
    /// The plugin's own key / value store (0.55), kept by plugin id: in the database table plugin_kv on a server, so it
    /// outlives a reload, an unload and a restart. Await it from commands, NPC clicks, timers or background work, not
    /// inside an item or skill hook (those run on a map actor).
    /// </summary>
    IPluginStore Store { get; }

    /// <summary>
    /// Long-running work started when the plugin starts. The token is cancelled on unload or reload, and the host waits
    /// (bounded) for the task to end before the plugin's assembly is unloaded.
    /// </summary>
    void Background(Func<CancellationToken, Task> work);
}

/// <summary>An @ / # command a plugin adds. Name: without the @ or #, letters, digits and _ only, compared without case.</summary>
public sealed record CommandSpec(string Name, IReadOnlyList<int> DefaultGroups, string Help = "")
{
    /// <summary>Groups that may use #name on another character (groups.yml CharCommands); none by default.</summary>
    public IReadOnlyList<int> CharGroups { get; init; } = [];
}

/// <summary>
/// One use of a plugin command. CharId: the character it acts on: who typed an @command (0 from a tool), the named
/// character of a #command (TargetName; null for @), as rAthena runs a charcommand on that character. Args: the words
/// after the name (after the character name for #). Context carries the GM caller the command runs as (the same caller
/// the built-in commands get; its AccountId is who typed it) and CharId as subject.
/// </summary>
public sealed record PluginCommand(string Name, int CharId, string? TargetName, IReadOnlyList<string> Args, string Text, CallContext Context);

/// <summary>The reply of a plugin command: Message lines (separated by '\n') are shown to the player.</summary>
public sealed record CommandResult(bool Success, string Message = "")
{
    public static CommandResult Ok { get; } = new(true);
    public static CommandResult Done(string message) => new(true, message);
    public static CommandResult Fail(string message) => new(false, message);
}

/// <summary>A player used an item a plugin hooked. Context: Caller kind Content with the player as subject.</summary>
public sealed record ItemUseCall(int CharId, int ItemId, string Map, CallContext Context);

/// <summary>
/// A hooked skill reaches its effect. CasterId / TargetId are unit ids (TargetId 0 for a ground skill, X / Y then the
/// cell); CasterCharId is the caster's char id when a player casts, else 0. Flag is the effect's internal flag (bit 1:
/// one of the splash hits of an area skill). Context: Caller kind Content with the casting player (if any) as subject.
/// </summary>
public sealed record SkillCast(int SkillId, int Level, int CasterId, int CasterCharId, int TargetId, int X, int Y, string Map, int Flag, CallContext Context);

/// <summary>
/// Before runs first; true means the plugin did the effect and the built-in one is skipped. After runs after the
/// effect (built-in or not). Either may be null.
/// </summary>
public sealed record SkillHook(Func<SkillCast, bool>? Before = null, Action<SkillCast>? After = null);

public enum MapUnitKind { Player, Mob, Npc, Pet, Companion, Item, SkillUnit, Other }

/// <summary>A unit entered or is leaving a map. CharId: the char id of a player, else 0.</summary>
public sealed record MapUnitEvent(string Map, int UnitId, MapUnitKind Kind, int CharId);

/// <summary>Whose a plugin_kv value is: the server's, an account's or a character's (OwnerId 0 for Server).</summary>
public enum PluginStoreScope { Server, Account, Character }

/// <summary>
/// A plugin's key / value store (IPluginContext.Store, 0.55). Values are JSON texts (a number, a string in quotes, an
/// object...). Keys are 1..64 characters; a value is at most 65,536 bytes of UTF-8. A character's values go when the
/// character is deleted; nothing else is removed by the server (see 225-how-to-extend.md §4A).
/// </summary>
public interface IPluginStore
{
    /// <summary>The value, or null when there is none.</summary>
    Task<string?> GetAsync(PluginStoreScope scope, int ownerId, string key);

    /// <summary>Sets the value; ArgumentException for a bad key, an owner that does not fit the scope or a value that is not JSON.</summary>
    Task SetAsync(PluginStoreScope scope, int ownerId, string key, string json);

    /// <summary>True when there was a value.</summary>
    Task<bool> DeleteAsync(PluginStoreScope scope, int ownerId, string key);

    /// <summary>Every key of the owner with its value, ordered by key.</summary>
    Task<IReadOnlyList<KeyValuePair<string, string>>> ListAsync(PluginStoreScope scope, int ownerId);
}
