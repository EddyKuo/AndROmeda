// IPluginWorld on the game world (code review §5 Wave 3, docs/9-archive/91-plans/917-plugin-platform-architecture.md §4.1):
// the tables the L2 plugins fill while they are loaded. Each one is empty without plugins, and then the server runs as
// before (PlayerGroupDb, ItemUse.Use, SkillImpls.Get and UnitMapLifecycle read one null field). Written for ro_server.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Scripting.ContentHost;

namespace RoServer.Bootstrap;

public sealed partial class ContentSetup : IPluginAdmin
{
    /// <summary>Hook calls run as content (the Game API's caller kind for C# content and plugins).</summary>
    private static readonly Caller PluginCaller = new(CallerKind.Content);

    public string? CheckCommand(string name)
    {
        var groups = _world.Data.Groups;
        if (AtCommandNames.Exists(name)) return $"@{name} is a rAthena command (atcommand_basecommands)";
        if (groups.CheckAlias(name) is var command && !string.Equals(command, name, StringComparison.Ordinal))
            return $"@{name} is an alias of @{command} in conf/atcommands.yml";
        return groups.PluginCommands.TryGet(name, out var other) ? $"@{name} is registered by {other.Owner}" : null;
    }

    public IDisposable AddCommand(PluginCommandRegistration command) =>
        _world.Data.Groups.PluginCommands.Add(new PluginCommandEntry(command.Name, command.Groups, command.CharGroups, command.Owner, command.Run));

    public string? CheckItemHook(int itemId)
    {
        if (_world.Data.Items.Get(itemId) is null) return $"no item {itemId} in the item database";
        return _world.ItemUseHooks.Has(itemId) ? $"item {itemId} already has a plugin hook" : null;
    }

    public IDisposable AddItemUseHook(int itemId, Func<ItemUseCall, bool> hook) =>
        _world.ItemUseHooks.AddHook(itemId, (map, p, item) =>
            hook(new ItemUseCall(p.CharId, item.Id, map.Name, new CallContext(PluginCaller, p.CharId))));

    public string? CheckSkillHook(int skillId)
    {
        if (_world.Data.Skills.Get(skillId) is null) return $"no skill {skillId} in the skill database";
        // UnitSkill.cs:1119 asks for the class of a trap target skill: a wrapper would turn that check off
        if (SkillImpls.BuiltIn(skillId) is TrapTargetSkill) return $"skill {skillId}: the server checks its class (trap targets), so it cannot be wrapped";
        return SkillHooks.Hooked.Contains(skillId) ? $"skill {skillId} already has a plugin hook" : null;
    }

    public IDisposable AddSkillHook(int skillId, SkillHook hook) => SkillHooks.Add(new PluginSkillImpl(skillId, SkillImpls.BuiltIn(skillId), hook));

    public IDisposable AddMapListener(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving) =>
        _world.MapLifecycle.RegisterPluginListener(new MapListener(entered, leaving));

    /// <summary>A Core unit as the plugin sees it.</summary>
    internal static MapUnitEvent Describe(MapInstance map, Unit unit) => new(map.Name, unit.Id, unit switch
    {
        Player => MapUnitKind.Player,
        Mob => MapUnitKind.Mob,
        Npc => MapUnitKind.Npc,
        Pet => MapUnitKind.Pet,
        Companion => MapUnitKind.Companion,
        FloorItem => MapUnitKind.Item,
        SkillUnitBl => MapUnitKind.SkillUnit,
        _ => MapUnitKind.Other,
    }, unit is Player p ? p.CharId : 0);

    private sealed class MapListener(Action<MapUnitEvent>? entered, Action<MapUnitEvent>? leaving) : IMapPluginListener
    {
        public void OnAfterUnitEntered(MapInstance map, Unit unit) => entered?.Invoke(Describe(map, unit));
        public void OnBeforeUnitLeave(MapInstance map, Unit unit) => leaving?.Invoke(Describe(map, unit));
    }

    // IPluginAdmin (Game API 0.55): the plugin folders of PluginHost for the GM commands and the MCP tools
    string? IPluginAdmin.Directory => Runtime.PluginDirectory;

    IReadOnlyDictionary<string, IReadOnlyList<string>> IPluginAdmin.Loaded =>
        Runtime.Plugins.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<string>)[.. kv.Value.Select(m => $"{m.Id} {m.Version}")], StringComparer.OrdinalIgnoreCase);

    Task<IReadOnlyList<string>?> IPluginAdmin.LoadAsync(string folder) => Runtime.ReloadPluginAsync(folder);

    Task<bool> IPluginAdmin.UnloadAsync(string folder) => Runtime.UnloadPluginAsync(folder);
}
