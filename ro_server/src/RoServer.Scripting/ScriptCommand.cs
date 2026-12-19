// Command adapters (§6.2, §6.4): one class per rAthena command in Commands/ (F5).
// An adapter reads its arguments from the script stack like a BUILDIN_FUNC does and
// only calls the Game API (or nothing, for the S1 flow commands).
using System.Runtime.CompilerServices;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting;

public interface IScriptCommand
{
    /// <summary>The rAthena command names this adapter serves (BUILDIN_DEF names).</summary>
    IReadOnlyList<string> Names { get; }

    /// <summary>Runs the command; false is SCRIPT_CMD_FAILURE.</summary>
    bool Run(ScriptState st);
}

/// <summary>Command name -> adapter. A command without an adapter is "not adapted".</summary>
public sealed class CommandRegistry
{
    private readonly Dictionary<string, IScriptCommand> _commands = new(StringComparer.Ordinal);

    /// <summary>A buildin's name (get_str, first-seen spelling) and its adapter, cached by str_data id.</summary>
    public sealed record ResolvedFunc(string Name, IScriptCommand? Command);

    private sealed class FuncCache
    {
        public ResolvedFunc?[] Slots = [];
    }

    // per string table: a C_FUNC entry's id never changes meaning once the buildins are registered (ScriptEnvironment)
    private readonly ConditionalWeakTable<StringTable, FuncCache> _byFunc = new();

    /// <summary>
    /// Registers the adapter under each of its names. A name that already has another adapter is refused unless
    /// replace is set (an intended override, such as the item scripts' sc_start); adding the same adapter again is fine.
    /// </summary>
    public void Add(IScriptCommand command, bool replace = false)
    {
        if (!replace)
            foreach (var n in command.Names)
                if (_commands.TryGetValue(n, out var had) && !ReferenceEquals(had, command))
                    throw new InvalidOperationException(
                        $"script command '{n}' already has the adapter {had.GetType().FullName}; {command.GetType().FullName} would replace it (pass replace: true when intended)");
        foreach (var n in command.Names) _commands[n] = command;
        _byFunc.Clear();
    }

    public IScriptCommand? Find(string name) => _commands.GetValueOrDefault(name);

    /// <summary>
    /// run_func's lookup by the C_FUNC entry's id (str_data index) instead of by name: the name and adapter are
    /// resolved once per string table and id, so a call does not build the name string and hash it each time.
    /// </summary>
    public ResolvedFunc Resolve(StringTable str, int funcId)
    {
        var cache = _byFunc.GetValue(str, _ => new FuncCache());
        var slots = Volatile.Read(ref cache.Slots);
        if ((uint)funcId < (uint)slots.Length && slots[funcId] is { } hit) return hit;
        var name = str.GetString(funcId);
        var resolved = new ResolvedFunc(name, Find(name));
        lock (cache)
        {
            var cur = cache.Slots;
            if (cur.Length <= funcId)
            {
                var grown = new ResolvedFunc?[Math.Max(funcId + 1, Math.Max(cur.Length * 2, 1024))];
                cur.CopyTo(grown, 0);
                cur = grown;
            }
            cur[funcId] = resolved;
            Volatile.Write(ref cache.Slots, cur);
        }
        return resolved;
    }
    public bool IsAdapted(string name) => _commands.ContainsKey(name);
    public IEnumerable<string> Names => _commands.Keys;

    /// <summary>Every adapter in RoServer.Scripting.Commands.</summary>
    public static CommandRegistry CreateDefault()
    {
        var r = new CommandRegistry();
        foreach (var t in typeof(CommandRegistry).Assembly.GetTypes()
                     .Where(t => t.Namespace == "RoServer.Scripting.Commands" && !t.IsAbstract && typeof(IScriptCommand).IsAssignableFrom(t))
                     .OrderBy(t => t.Name, StringComparer.Ordinal))
            r.Add((IScriptCommand)Activator.CreateInstance(t)!);
        return r;
    }
}
