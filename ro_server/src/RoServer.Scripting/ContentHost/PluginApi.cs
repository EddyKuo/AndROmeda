// The Game API as an L2 plugin sees it (917-plugin-platform-architecture.md §7, Game API 0.55): every call runs as the
// plugin's Caller (kind Plugin, its id and the areas it declared), so Permissions.Allowed answers NotPermitted outside
// the declaration. The host hands the plugin contexts with its callers (NPC clicks, commands, hooks); any other caller a
// plugin puts in a call (Caller.System, a content caller, a changed copy of its own) is replaced by the plugin's base
// caller. Content modules of the built-in slot keep the plain API. Written for ro_server.
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using RoServer.GameApi;

namespace RoServer.Scripting.ContentHost;

/// <summary>The callers the host issued to one plugin: only these pass through its API unchanged.</summary>
internal sealed class PluginCallers
{
    private static readonly object Issued = new();
    private readonly ConditionalWeakTable<Caller, object> _issued = [];

    public PluginCallers(string pluginId, IReadOnlyList<string> grants)
    {
        (PluginId, Grants) = (pluginId, grants);
        Base = Issue(Caller.Plugin(pluginId, grants));
    }

    public string PluginId { get; }
    public IReadOnlyList<string> Grants { get; }
    /// <summary>The caller of the plugin's timers, events, background work and hooks.</summary>
    public Caller Base { get; }

    public Caller Issue(Caller caller)
    {
        _issued.AddOrUpdate(caller, Issued);
        return caller;
    }

    /// <summary>An NPC click of the plugin: its caller with the NPC id.</summary>
    public Caller Npc(int npcId) => Issue(Caller.Plugin(PluginId, Grants, npcId: npcId));

    /// <summary>A command: the plugin's caller with the account and level of the GM caller the command came with.</summary>
    public CallContext Command(CallContext ctx) =>
        ctx with { Caller = Issue(Caller.Plugin(PluginId, Grants, accountId: ctx.Caller.AccountId, gmLevel: ctx.Caller.GmLevel)) };

    /// <summary>A hook's context (made by the server as content): the plugin's base caller, the same subject.</summary>
    public CallContext Hook(CallContext ctx) => ctx with { Caller = Base };

    public CallContext Own(CallContext ctx) => _issued.TryGetValue(ctx.Caller, out _) ? ctx : ctx with { Caller = Base };

    public Caller Own(Caller caller) => _issued.TryGetValue(caller, out _) ? caller : Base;
}

/// <summary>A Game API interface (IGameApi and its groups) whose calls get the plugin's callers.</summary>
public class PluginApiProxy : DispatchProxy
{
    private object _target = null!;
    private PluginCallers _callers = null!;
    // keyed by the interface too: one service can stand behind several groups (Inventory and Storage are one object;
    // Party and Friend are Social), and a wrapper of one group does not implement the other
    private readonly ConcurrentDictionary<(Type Group, object Target), object> _wrapped = new(GroupKey.Instance);

    internal static IGameApi Wrap(IGameApi api, PluginCallers callers) => (IGameApi)Wrap(typeof(IGameApi), api, callers);

    private static object Wrap(Type type, object target, PluginCallers callers)
    {
        var proxy = (PluginApiProxy)Create(type, typeof(PluginApiProxy));
        (proxy._target, proxy._callers) = (target, callers);
        return proxy;
    }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        ArgumentNullException.ThrowIfNull(method);
        if (args is not null)
            for (var i = 0; i < args.Length; i++)
                args[i] = args[i] switch
                {
                    CallContext ctx => _callers.Own(ctx),
                    Caller caller => _callers.Own(caller),
                    var other => other,
                };
        object? result;
        try { result = method.Invoke(_target, args); }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Throw(ex.InnerException);
            throw;
        }
        // a group of the API (IGameApi.Player, .Inventory, ...): the same wrapper every time
        return result is not null && method.ReturnType.IsInterface && method.ReturnType.Assembly == typeof(IGameApi).Assembly
            ? _wrapped.GetOrAdd((method.ReturnType, result), k => Wrap(k.Group, k.Target, _callers))
            : result;
    }

    /// <summary>The group's interface by value, the service object by reference.</summary>
    private sealed class GroupKey : IEqualityComparer<(Type Group, object Target)>
    {
        public static readonly GroupKey Instance = new();

        public bool Equals((Type Group, object Target) x, (Type Group, object Target) y) =>
            x.Group == y.Group && ReferenceEquals(x.Target, y.Target);

        public int GetHashCode((Type Group, object Target) key) =>
            HashCode.Combine(key.Group, RuntimeHelpers.GetHashCode(key.Target));
    }
}
