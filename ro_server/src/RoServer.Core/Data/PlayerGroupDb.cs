// conf/groups.yml: player groups, their level and permissions.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/pc_groups.hpp:16-56 e_pc_permission, 58-92 pc_g_permission_name, 94-110 s_player_group
//  - src/map/pc_groups.cpp:66-213 PlayerGroupDatabase::parseBodyNode (Level capped at 99, Permissions, Inherit),
//    215-311 loadingFinished (inheritance: up to 10 rounds, a group takes a parent's permissions once the parent
//    is resolved), 361-370 pc_group_pc_load / s_player_group::has_permission
//  - src/map/pc.cpp:766-768 pc_get_group_level
//  - src/map/pc_groups.cpp:20-64 parseCommands (an alias in conf/atcommands.yml stands for its command), 236-252 the
//    inheritance of Commands and CharCommands, 325-343 s_player_group::can_use_command; src/map/pc.cpp:13166-13168
//    pc_can_use_command
//  - src/map/atcommand.cpp:122-194 AtcommandAliasDatabase (Aliases: the command must exist, an alias may not be a
//    command's name), checkAlias
//  - src/map/pc_groups.cpp:32-41 parseCommands' atcommand_exists check (Data/AtCommandNames.cs: rAthena's command
//    names): a name that is neither a command nor an alias skips the group entry ("Unknown atcommand: %s")
//
//  - src/map/pc_groups.cpp:111-123 LogCommands (default false, not inherited), src/map/pc.cpp:13179-13181
//    pc_should_log_commands (World/AtCommandLog.cs)
//
// Left out: kicking a player whose group is unknown (pc_group_pc_load); here an unknown group has
// level 0, no permissions and no commands.
using YamlDotNet.RepresentationModel;
using static RoServer.Core.Data.RathenaYaml;

namespace RoServer.Core.Data;

/// <summary>e_pc_permission (pc_groups.hpp), in pc_g_permission_name order.</summary>
public enum PcPermission
{
    Trade = 0, Party, AllSkill, UseAllEquipment, SkillUnconditional, JoinAllChat, NoChatKick, HideSession,
    WhoDisplayAid, ReceiveHackInfo, WarpAnywhere, ViewHpMeter, ViewEquipment, UseCheck, UseChangeMapType,
    UseAllCommands, ReceiveRequests, ShowBoss, DisablePvm, DisablePvp, DisableCmdDead, ChannelAdmin, TradeBounded,
    ItemUnconditional, EnableCommand, BypassStatOnClone, BypassMaxStat, Attendance, MacroDetect, MacroRegister,
    TradeUnconditional,
}

public sealed class PlayerGroup
{
    public int Id { get; init; }
    public string Name { get; set; } = "";
    public int Level { get; set; }
    /// <summary>s_player_group::log_commands (LogCommands): the group's commands go to the GM command log.</summary>
    public bool LogCommands { get; set; }
    /// <summary>Bit per PcPermission.</summary>
    public ulong Permissions { get; set; }
    /// <summary>s_player_group::commands / char_commands: lower-case command names (no aliases).</summary>
    public List<string> Commands { get; } = [];
    public List<string> CharCommands { get; } = [];

    /// <summary>s_player_group::can_use_command: all_commands, else the command is in the list.</summary>
    public bool CanUseCommand(string command, bool charCommand) =>
        HasPermission(PcPermission.UseAllCommands)
        || (charCommand ? CharCommands : Commands).Contains(command.ToLowerInvariant());

    /// <summary>s_player_group::has_permission.</summary>
    public bool HasPermission(PcPermission permission) => (Permissions & (1UL << (int)permission)) != 0;
}

public sealed class PlayerGroupDb
{
    // pc_g_permission_name
    private static readonly string[] PermissionNames =
    [
        "can_trade", "can_party", "all_skill", "all_equipment", "skill_unconditional", "join_chat", "kick_chat",
        "hide_session", "who_display_aid", "hack_info", "any_warp", "view_hpmeter", "view_equipment", "use_check",
        "use_changemaptype", "all_commands", "receive_requests", "show_bossmobs", "disable_pvm", "disable_pvp",
        "disable_commands_when_dead", "channel_admin", "can_trade_bounded", "item_unconditional", "command_enable",
        "bypass_stat_onclone", "bypass_max_stat", "attendance", "macro_detect", "macro_register", "trade_unconditional",
    ];
    private const ulong AllPermissions = (1UL << 31) - 1; // PC_PERM_MAX bits

    /// <summary>pc_g_permission_name's names, index = e_pc_permission (for @addperm / @rmvperm).</summary>
    public static IReadOnlyList<string> PermissionNameList => PermissionNames;

    private readonly Dictionary<int, PlayerGroup> _groups = [];
    /// <summary>atcommand_alias_db.aliases: alias -> command (conf/atcommands.yml).</summary>
    private readonly Dictionary<string, string> _aliases = new(StringComparer.Ordinal);

    /// <summary>False when conf/groups.yml was not loaded (unit tests with an empty GameData): nothing is restricted then.</summary>
    public bool Loaded { get; private set; }
    public int Count => _groups.Count;
    public PlayerGroup? Get(int id) => _groups.GetValueOrDefault(id);

    /// <summary>pc_get_group_level: the level of the player's group (0 for an unknown group).</summary>
    public int Level(int groupId) => Loaded ? Get(groupId)?.Level ?? 0 : groupId;

    /// <summary>pc_should_log_commands: the group's LogCommands (false for an unknown group or without groups.yml).</summary>
    public bool ShouldLogCommands(int groupId) => Loaded && (Get(groupId)?.LogCommands ?? false);

    /// <summary>pc_has_permission. Without a loaded groups.yml every permission is granted.</summary>
    public bool HasPermission(int groupId, PcPermission permission) =>
        !Loaded || (Get(groupId)?.HasPermission(permission) ?? false);

    /// <summary>atcommand_alias_db.checkAlias: the command an alias stands for, or the name itself.</summary>
    public string CheckAlias(string name) => _aliases.GetValueOrDefault(name, name);

    /// <summary>
    /// pc_can_use_command(sd, command, COMMAND_ATCOMMAND / COMMAND_CHARCOMMAND) for a command name as typed (an alias is
    /// looked up first, as is_atcommand does). Without a loaded groups.yml every command is allowed. A plugin command: the
    /// group has all_commands or is one the plugin allows (PluginCommandEntry.Groups / CharGroups).
    /// </summary>
    public bool CanUseCommand(int groupId, string command, bool charCommand) =>
        !Loaded || (PluginCommands.TryGet(command, out var plugin)
            ? Get(groupId) is { } g && (g.HasPermission(PcPermission.UseAllCommands) || plugin.Allows(groupId, charCommand))
            : Get(groupId)?.CanUseCommand(CheckAlias(command), charCommand) ?? false);

    /// <summary>
    /// The @ commands of the loaded L2 plugins (Data/PluginCommands.cs): they exist and can be used like rAthena's while
    /// their plugin is loaded. Empty without plugins, and then nothing here changes.
    /// </summary>
    public PluginCommandTable PluginCommands { get; } = new();

    /// <summary>
    /// get_atcommandinfo_byname(atcommand_alias_db.checkAlias(command)) != nullptr (is_atcommand, atcommand.cpp:12062):
    /// the command as typed (no @ or #) is one of rAthena's commands or an alias of one, or a loaded plugin's command.
    /// </summary>
    public bool CommandExists(string command) => AtCommandNames.Exists(CheckAlias(command)) || PluginCommands.Contains(command);

    /// <summary>pc_can_give_items (pc.cpp:1319-1321): may give, drop, trade or vend items.</summary>
    public bool CanGiveItems(int groupId) =>
        HasPermission(groupId, PcPermission.Trade) || HasPermission(groupId, PcPermission.TradeUnconditional);

    /// <summary>pc_can_give_bounded_items (pc.cpp:1326-1328).</summary>
    public bool CanGiveBoundedItems(int groupId) =>
        HasPermission(groupId, PcPermission.TradeBounded) || HasPermission(groupId, PcPermission.TradeUnconditional);

    public static PlayerGroupDb Load(RathenaPaths paths)
    {
        var db = new PlayerGroupDb { Loaded = true };
        foreach (var n in Bodies(paths, "conf/atcommands.yml", "ATCOMMAND_DB")) db.ParseAlias(n);
        var inheritance = new Dictionary<int, List<string>>();
        foreach (var n in Bodies(paths, "conf/groups.yml", "PLAYER_GROUP_DB"))
            db.Parse(n, inheritance);
        db.Inherit(inheritance);
        return db;
    }

    /// <summary>
    /// atcommand_alias_db's entries (s_atcommand_alias_info) in the order AtcommandAliasDatabase::put stored them: the
    /// command as written in conf/atcommands.yml and its aliases (a std::set, so in byte order). atcommand_get_suggestions
    /// walks them (Data/AtCommandSuggestions.cs).
    /// </summary>
    public IReadOnlyList<(string Command, IReadOnlyCollection<string> Aliases)> AliasEntries =>
        [.. _aliasEntries.Select(e => (e.Command, (IReadOnlyCollection<string>)e.Aliases))];
    private readonly List<(string Command, SortedSet<string> Aliases)> _aliasEntries = [];

    /// <summary>AtcommandAliasDatabase::parseBodyNode (atcommand.cpp:122-181).</summary>
    private void ParseAlias(YamlMappingNode n)
    {
        if (Str(n, "Command") is not { } command) return;
        if (!AtCommandNames.Exists(command)) return; // "Command %s does not exist." (atcommand.cpp:129-134)
        var i = _aliasEntries.FindIndex(e => e.Command == command); // this->find(command): the std::string key
        var aliases = i >= 0 ? _aliasEntries[i].Aliases : new SortedSet<string>(StringComparer.Ordinal);
        if (n.Children.TryGetValue(new YamlScalarNode("Aliases"), out var a))
        {
            if (a is not YamlSequenceNode seq) return; // "Aliases should be a sequence."
            foreach (var alias in seq.Children.OfType<YamlScalarNode>())
            {
                // "\"%s\" cannot be used as alias for \"%s\", since a command with this name exists." (atcommand.cpp:166-171):
                // a new entry is not stored, the aliases before it stay in the lookup table
                if (alias.Value is not { } s || AtCommandNames.Exists(s)) return;
                aliases.Add(s);
                _aliases[s] = command; // this->aliases[alias] = command
            }
        }
        if (i < 0) _aliasEntries.Add((command, aliases)); // this->put(command, info)
    }

    /// <summary>PlayerGroupDatabase::parseBodyNode.</summary>
    private void Parse(YamlMappingNode node, Dictionary<int, List<string>> inheritance)
    {
        if (!Has(node, "Id")) return;
        var id = Int(node, "Id");
        var exists = _groups.TryGetValue(id, out var group);
        if (!exists)
        {
            if (!Has(node, "Name") || !Has(node, "Level")) return;
            group = new PlayerGroup { Id = id };
        }
        if (Str(node, "Name") is { } name) group!.Name = name;
        if (Has(node, "Level")) group!.Level = Math.Min(Int(node, "Level"), 99); // "Group level %u exceeds 99, capping."
        if (Has(node, "LogCommands")) group!.LogCommands = Bool(node, "LogCommands"); // a new group starts with false
        if (!ParseCommands(node, "Commands", group!.Commands) || !ParseCommands(node, "CharCommands", group.CharCommands)) return;
        foreach (var (perm, allowed) in Flags(node, "Permissions"))
        {
            if (string.Equals(perm, "all_permission", StringComparison.OrdinalIgnoreCase))
            {
                group!.Permissions = allowed ? AllPermissions : 0;
                continue;
            }
            var i = Array.FindIndex(PermissionNames, p => string.Equals(p, perm, StringComparison.OrdinalIgnoreCase));
            if (i < 0) return; // "Unknown permission: %s" -> the entry is skipped
            group!.Permissions = allowed ? group.Permissions | (1UL << i) : group.Permissions & ~(1UL << i);
        }
        if (!inheritance.TryGetValue(id, out var parents)) inheritance[id] = parents = [];
        foreach (var (parent, enable) in Flags(node, "Inherit"))
        {
            var lower = parent.ToLowerInvariant();
            if (enable) { if (!parents.Contains(lower)) parents.Add(lower); }
            else parents.Remove(lower);
        }
        _groups[id] = group!;
    }

    /// <summary>PlayerGroupDatabase::parseCommands: add or remove each command; an alias becomes its command.</summary>
    private bool ParseCommands(YamlMappingNode node, string key, List<string> commands)
    {
        foreach (var (name, allowed) in Flags(node, key))
        {
            var command = name;
            if (!AtCommandNames.Exists(command))
            {
                // pc_groups.cpp:32-41: not a command, so it has to be an alias ("Unknown atcommand: %s")
                var alias = CheckAlias(command);
                if (alias == command) return false;
                command = alias;
            }
            command = command.ToLowerInvariant();
            if (allowed)
            {
                if (commands.Contains(command)) return false; // "Group already has command \"%s\". Please check your data."
                commands.Add(command);
            }
            else if (!commands.Remove(command)) return false; // "Group does not have command \"%s\". Please check your data."
        }
        return true;
    }

    /// <summary>PlayerGroupDatabase::loadingFinished: resolve Inherit in up to 10 rounds.</summary>
    private void Inherit(Dictionary<int, List<string>> inheritance)
    {
        const int MaxCycles = 10;
        for (var i = 0; i < MaxCycles && inheritance.Count > 0; i++)
        {
            foreach (var (id, parents) in inheritance.ToList())
            {
                if (parents.Count == 0) { inheritance.Remove(id); continue; }
                var group = _groups[id];
                for (var k = 0; k < parents.Count;)
                {
                    var other = _groups.Values.FirstOrDefault(g => g.Name.ToLowerInvariant() == parents[k]);
                    if (other is null) { parents.RemoveAt(k); continue; } // "Inherited group ... does not exist."
                    if (inheritance.TryGetValue(other.Id, out var pending) && pending.Count > 0) { k++; continue; } // next cycle
                    // Inherit atcommands, charcommands and permissions
                    foreach (var c in other.Commands) if (!group.Commands.Contains(c)) group.Commands.Add(c);
                    foreach (var c in other.CharCommands) if (!group.CharCommands.Contains(c)) group.CharCommands.Add(c);
                    group.Permissions |= other.Permissions;
                    parents.RemoveAt(k);
                }
            }
        }
    }
}
