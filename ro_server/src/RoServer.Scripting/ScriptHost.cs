// What the script executor needs from the server (written for ro_server, not ported).
// For now only variables (§5.4) and a random source; game state comes later through
// the Game API, one command adapter at a time (§6.4).
using RoServer.GameApi;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting;

/// <summary>The 8 variable scopes of §5.4 (".@" lives in the script state, not here).</summary>
public enum VarScope
{
    /// <summary>name: character, saved.</summary>
    Character,
    /// <summary>@name: character, temporary.</summary>
    CharacterTemp,
    /// <summary>$name: server, saved.</summary>
    Global,
    /// <summary>$@name: server, temporary.</summary>
    GlobalTemp,
    /// <summary>.name: the NPC (ScriptCode.Local).</summary>
    Npc,
    /// <summary>'name: the instance.</summary>
    Instance,
    /// <summary>#name: account on this server, saved.</summary>
    Account,
    /// <summary>##name: account on all servers, saved.</summary>
    AccountGlobal,
}

/// <summary>Variable storage per scope. Returns null when the owner does not exist (no player attached, NPC not in an instance).</summary>
public interface IScriptVariableStore
{
    /// <summary>
    /// The store for <paramref name="scope"/>: player scopes use <paramref name="rid"/>, Instance uses
    /// <paramref name="instanceId"/>, Global/GlobalTemp ignore both.
    /// </summary>
    RegDb? Get(VarScope scope, int rid, int instanceId);
}

/// <summary>Everything the executor asks the server for.</summary>
public interface IScriptHost
{
    IScriptVariableStore Variables { get; }

    /// <summary>map_id2sd / map_id2bl: whether a player (or unit) with this id is online.</summary>
    bool IsAttached(int rid);

    /// <summary>The instance the script runs in (script_instancegetid), 0 for none.</summary>
    int InstanceOf(ScriptState st) => 0;

    /// <summary>pc_readparam; null when the parameter is not adapted yet.</summary>
    long? ReadParam(int rid, int type) => null;

    /// <summary>pc_setparam; false when it failed or is not adapted yet.</summary>
    bool WriteParam(int rid, int type, long value) => false;

    /// <summary>rnd_value(min, max), both inclusive.</summary>
    long Random(long min, long max);

    /// <summary>ShowError/ShowWarning of the executor.</summary>
    void Log(string message) { }

    /// <summary>The Game API commands call (§6.2); null in hosts without a server (tests, --script-check).</summary>
    IGameApi? Api => null;

    /// <summary>Who a command acts as: the NPC (st.Oid), the attached player (st.Rid) and its dialog session.</summary>
    CallContext Context(ScriptState st) => new(Caller.Npc(st.Oid), st.Rid);

    /// <summary>The clocks gettime and gettimetick read: the server's (NpcRuntime), the system's in hosts without one.</summary>
    IScriptClock Clock => SystemScriptClock.Instance;
}

/// <summary>rathena's time(nullptr), localtime and gettick() as a script sees them.</summary>
public interface IScriptClock
{
    /// <summary>time(nullptr) (unix seconds of GetUtcNow).</summary>
    TimeProvider WallClock { get; }

    /// <summary>localtime(time(nullptr)).</summary>
    DateTime LocalNow();

    /// <summary>gettick(): the game clock in milliseconds.</summary>
    long TickMs { get; }
}

/// <summary>The clocks of a host without a server (--script-check, tests without a runtime).</summary>
public sealed class SystemScriptClock : IScriptClock
{
    public static SystemScriptClock Instance { get; } = new();
    private SystemScriptClock() { }
    public TimeProvider WallClock => TimeProvider.System;
    public DateTime LocalNow() => TimeProvider.System.GetLocalNow().DateTime;
    public long TickMs => Environment.TickCount64;
}

/// <summary>In-memory variables, one RegDb per scope and owner.</summary>
public sealed class InMemoryVariableStore : IScriptVariableStore
{
    private readonly Dictionary<(VarScope, int), RegDb> _dbs = [];

    /// <summary>Players that exist; player scopes of other ids return null.</summary>
    public HashSet<int> Players { get; } = [];

    public RegDb? Get(VarScope scope, int rid, int instanceId)
    {
        var owner = scope switch
        {
            VarScope.Global or VarScope.GlobalTemp => 0, // one mapreg db for both, as in rAthena
            VarScope.Instance => instanceId,
            VarScope.Npc => throw new ArgumentException("NPC variables live in ScriptCode.Local", nameof(scope)),
            _ => rid,
        };
        if (scope is VarScope.Character or VarScope.CharacterTemp or VarScope.Account or VarScope.AccountGlobal && !Players.Contains(rid)) return null;
        if (scope == VarScope.Instance && instanceId == 0) return null;
        var key = (scope == VarScope.GlobalTemp ? VarScope.Global : scope, owner);
        if (!_dbs.TryGetValue(key, out var db)) _dbs[key] = db = new RegDb();
        return db;
    }
}

/// <summary>A host with in-memory variables and a seeded random source (tests, --script-check).</summary>
public sealed class InMemoryScriptHost(int seed = 1) : IScriptHost
{
    private readonly Random _random = new(seed);
    private readonly InMemoryVariableStore _vars = new();

    public IScriptVariableStore Variables => _vars;
    public HashSet<int> Players => _vars.Players;
    public List<string> Messages { get; } = [];
    public Dictionary<(int Rid, int Type), long> Params { get; } = [];

    /// <summary>The instance every script runs in (0: none).</summary>
    public int InstanceId { get; set; }

    public bool IsAttached(int rid) => _vars.Players.Contains(rid);
    public int InstanceOf(ScriptState st) => InstanceId;
    public long? ReadParam(int rid, int type) => Params.TryGetValue((rid, type), out var v) ? v : null;

    public bool WriteParam(int rid, int type, long value)
    {
        Params[(rid, type)] = value;
        return true;
    }

    public long Random(long min, long max)
    {
        if (min > max) (min, max) = (max, min); // rnd_value swaps
        return max == long.MaxValue ? _random.NextInt64(min, max) : _random.NextInt64(min, max + 1);
    }

    public void Log(string message) => Messages.Add(message);
}
