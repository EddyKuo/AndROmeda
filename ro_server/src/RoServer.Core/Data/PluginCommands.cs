// The @ / # commands L2 plugins add (code review §5 Wave 3, docs/9-archive/91-plans/917-plugin-platform-architecture.md §4.1).
// rAthena's own command names are a fixed list (Data/AtCommandNames.cs, atcommand_basecommands); a plugin command joins
// them in PlayerGroupDb.CommandExists, CanUseCommand and the suggestions while its plugin is loaded. It can never take a
// rAthena name or alias. Who may use it: groups.yml all_commands, or the group ids the plugin gives (groups.yml's
// Commands lists cannot name it: parseCommands drops a group entry with an unknown name, pc_groups.cpp:32-41, and the
// plugins load after groups.yml). Empty table: every lookup is one field read and nothing changes. Written for ro_server.
using System.Collections.Frozen;
using RoServer.GameApi;

namespace RoServer.Core.Data;

/// <summary>A plugin command: Groups may use @name, CharGroups #name; Run never throws (the plugin host wraps it).</summary>
public sealed record PluginCommandEntry(
    string Name, IReadOnlyList<int> Groups, IReadOnlyList<int> CharGroups, string Owner, Func<PluginCommand, Task<CommandResult>> Run)
{
    public bool Allows(int groupId, bool charCommand) => (charCommand ? CharGroups : Groups).Contains(groupId);
}

public sealed class PluginCommandTable
{
    private readonly Lock _gate = new();
    /// <summary>Copy-on-write, by name without case (atcommand_db is a stridb); null while empty.</summary>
    private volatile FrozenDictionary<string, PluginCommandEntry>? _commands;

    public bool IsEmpty => _commands is null;

    /// <summary>The plugin command names now.</summary>
    public IReadOnlyCollection<string> Names => (IReadOnlyCollection<string>?)_commands?.Keys ?? [];

    public bool TryGet(string name, out PluginCommandEntry entry)
    {
        if (_commands is { } c && c.TryGetValue(name, out entry!)) return true;
        entry = null!;
        return false;
    }

    public bool Contains(string name) => _commands?.ContainsKey(name) == true;

    /// <summary>Adds the command; InvalidOperationException when the name is a rAthena command or taken. Dispose to remove it.</summary>
    public IDisposable Add(PluginCommandEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (AtCommandNames.Exists(entry.Name)) throw new InvalidOperationException($"@{entry.Name} is a rAthena command");
        lock (_gate)
        {
            var current = _commands ?? FrozenDictionary<string, PluginCommandEntry>.Empty;
            if (current.TryGetValue(entry.Name, out var other)) throw new InvalidOperationException($"@{entry.Name} is registered by {other.Owner}");
            _commands = current.Append(KeyValuePair.Create(entry.Name, entry)).ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
        return new Registration(this, entry);
    }

    private void Remove(PluginCommandEntry entry)
    {
        lock (_gate)
        {
            if (_commands is not { } c || !c.TryGetValue(entry.Name, out var cur) || !ReferenceEquals(cur, entry)) return;
            var rest = c.Where(kv => !ReferenceEquals(kv.Value, entry)).ToList();
            _commands = rest.Count == 0 ? null : rest.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }
    }

    private sealed class Registration(PluginCommandTable owner, PluginCommandEntry entry) : IDisposable
    {
        private int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) owner.Remove(entry); }
    }
}
