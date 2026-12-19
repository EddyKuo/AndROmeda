// Achievement conditions and reward scripts (db/achievement_db.yml Condition, Rewards.Script).
// rathena compiles them with parse_script(..., SCRIPT_IGNORE_EXTERNAL_BRACKETS) and runs them with
// run_script(script, 0, sd->id, fake_nd->id) (src/map/achievement.cpp:875-907 achievement_check_condition,
// achievement.cpp:477-509 achievement_get_reward; commit 1c33058, GPL-3.0). A condition is
// "achievement_condition( <expression> );"; its value is what achievement_condition got (Commands/Achievement_condition.cs).
// The ARG0.. values a condition reads are set as permanent character variables before it runs and cleared after it
// (achievement_update_objective); here they live in the runner's own in-memory store, so nothing reaches the database.
// Written for ro_server; the parser and executor are the port in Rathena/.
using System.Collections.Concurrent;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting;

/// <summary>A host that takes achievement_condition's value.</summary>
public interface IAchievementConditionHost
{
    void SetCondition(long value);
}

/// <summary>The host of one condition or reward run: an item-script host (no NPC, no dialog) that also takes the condition value.</summary>
internal sealed class AchievementScriptHost(ItemScriptHost inner) : INpcScriptHost, IItemScriptHost, IAchievementConditionHost
{
    public long? Value { get; private set; }
    public void SetCondition(long value) => Value = value;

    public ItemScriptContext Item => inner.Item;
    public IScriptVariableStore Variables => inner.Variables;
    public IGameApi? Api => inner.Api;
    public bool IsAttached(int rid) => inner.IsAttached(rid);
    public long? ReadParam(int rid, int type) => inner.ReadParam(rid, type);
    public long Random(long min, long max) => inner.Random(min, max);
    public void Log(string message) => inner.Log(message);
    public CallContext Context(ScriptState st) => inner.Context(st);
    public IScriptClock Clock => inner.Clock;
    public NpcDialog? Dialog(ScriptState st) => null;
    public int FindNpc(string exName) => 0;
    public bool Reopen(ScriptState st) => false;
    public void Await<T>(ScriptState st, ValueTask<T> task, Action<T> resume) => inner.Await(st, task, resume);
}

/// <summary>Compiles achievement scripts once and runs them for a player.</summary>
public sealed class AchievementScriptRunner
{
    private ScriptEnvironment _env;
    private readonly IGameApi? _api;
    private readonly CommandRegistry _commands;
    private readonly ConcurrentDictionary<string, ScriptCode?> _cache = new(StringComparer.Ordinal);
    private Lock _gate = new();
    private static Random Rng => Random.Shared; // rnd_value; thread-safe, the runner may be used from several map actors
    private IScriptVariableStore _variables = new InMemoryVariableStore();

    public AchievementScriptRunner(ScriptEnvironment env, IGameApi? api, CommandRegistry? commands = null)
    {
        _env = env;
        _api = api;
        _commands = commands ?? ItemScriptRunner.CreateRegistry();
    }

    public Action<string>? Log { get; set; }

    /// <summary>
    /// Conditions and rewards use the NPC runtime's string table and variable stores from now on, as ItemScriptRunner.Share
    /// does: ARGn are the player's permanent variables (pc_setglobalreg, achievement.cpp:1105) and a reward script sees the
    /// same #CASHPOINTS as everything else. gate is ItemScriptRunner.Gate, so the two runners never use the string table at the
    /// same time. Called once at start, before players come in; compiled scripts are dropped.
    /// </summary>
    public void Share(ScriptEnvironment env, IScriptVariableStore variables, Lock? gate = null)
    {
        lock (_gate)
        {
            _env = env;
            _variables = variables;
            _cache.Clear();
            // ItemScriptRunner.Gate: item and achievement scripts parse and run against the same string table
            if (gate is not null) _gate = gate;
        }
    }

    private ScriptCode? Compile(string script)
    {
        if (string.IsNullOrWhiteSpace(script)) return null;
        return _cache.GetOrAdd(script, s =>
        {
            ParseResult r;
            lock (_gate) r = new ScriptParser(_env).Parse(s, ParseOptions.IgnoreExternalBrackets);
            if (r.Error is not null) Log?.Invoke($"achievement script does not parse: line {r.Error.SourceLine}: {r.Error.Message}");
            return r.Code;
        });
    }

    /// <summary>
    /// achievement_check_condition with ARG0..ARGn = args. readParam answers pc_readparam (BaseLevel, Class,
    /// readparam(bStr) ...). True when achievement_condition got a non-zero value.
    /// </summary>
    public bool Condition(int charId, string script, IReadOnlyList<int> args, Func<int, long>? readParam)
    {
        var code = Compile(script);
        if (code is null) return false;
        lock (_gate)
        {
            if (_variables is InMemoryVariableStore mem) mem.Players.Add(charId);
            // achievement_update_objective: pc_setglobalreg(sd, "ARG<i>", count[i]), cleared to 0 afterwards
            var db = _variables.Get(VarScope.Character, charId, 0);
            for (var i = 0; i < args.Count; i++) db?.SetNum(RegDb.Uid(_env.Str.Add("ARG" + i), 0), args[i]);
            try
            {
                var host = new AchievementScriptHost(new ItemScriptHost(
                    new ItemScriptContext(charId, 0, ItemScriptRunKind.Use, script, ReadParam: readParam), _api, _variables, NextRandom, Log));
                new ScriptVm(_env, host, _commands).RunScript(code, 0, charId, 0);
                return host.Value is { } v && v != 0;
            }
            finally
            {
                for (var i = 0; i < args.Count; i++) db?.SetNum(RegDb.Uid(_env.Str.Add("ARG" + i), 0), 0);
            }
        }
    }

    /// <summary>achievement_get_reward's run_script(rewards.script, 0, sd->id, fake_nd->id).</summary>
    public void Reward(int charId, string script, Func<int, long>? readParam)
    {
        var code = Compile(script);
        if (code is null) return;
        lock (_gate)
        {
            if (_variables is InMemoryVariableStore mem) mem.Players.Add(charId);
            var host = new AchievementScriptHost(new ItemScriptHost(
                new ItemScriptContext(charId, 0, ItemScriptRunKind.Use, script, ReadParam: readParam), _api, _variables, NextRandom, Log));
            new ScriptVm(_env, host, _commands).RunScript(code, 0, charId, 0);
        }
    }

    private long NextRandom(long min, long max)
    {
        if (min > max) (min, max) = (max, min);
        return max == long.MaxValue ? Rng.NextInt64(min, max) : Rng.NextInt64(min, max + 1);
    }
}
