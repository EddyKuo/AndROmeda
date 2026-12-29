// Item scripts (item_db Script, EquipScript, UnEquipScript; PRD §6.4 S4, §7 M2-2).
// rathena compiles each with parse_script(..., SCRIPT_IGNORE_EXTERNAL_BRACKETS)
// (src/map/itemdb.cpp:1071/1088/1105, commit 1c33058) and runs it with run_script(script, 0, sd->id, 0):
// the player is attached, there is no NPC. Written for ro_server; the parser and executor are the port
// in Rathena/. What a script reads from the item (current_equip_item_index, sd->itemid ...) comes in
// ItemScriptContext; what it changes goes through the Game API like every other command.
using System.Collections.Concurrent;
using RoServer.GameApi;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Scripting;

/// <summary>Why the script runs (status_calc_pc bonus, pc_useitem, pc_equipitem, pc_unequipitem).</summary>
public enum ItemScriptRunKind { Bonus, Use, OnEquip, OnUnequip }

/// <summary>
/// The item and player a script runs for. <see cref="ItemId"/> is the item whose script runs (sd->itemid for a used
/// item, the card for a card script). <see cref="EquipItemId"/>, <see cref="Refine"/> and <see cref="EnchantGrade"/>
/// are of the item at current_equip_item_index (a card's script sees the item the card is in; 0 when there is
/// none, as for a used item); <see cref="EquipIdAt"/> answers
/// getequipid (EQI_* slot -> item id, -1 when empty); <see cref="ReadParam"/> answers pc_readparam;
/// <see cref="SkillLevel"/> answers pc_checkskill (skill id or name).
/// <see cref="OptionIndex"/> is current_equip_opt_index (-1 outside a random option script) and OptionId/Value/Param
/// that option of the item (getrandomoptinfo, rathena script.cpp:24833). <see cref="EquipPos"/> is where that item is
/// worn (EQP_*, getitempos).
/// </summary>
public sealed record ItemScriptContext(
    int CharId,
    int ItemId,
    ItemScriptRunKind Kind,
    string Script,
    int EquipItemId = 0,
    int Refine = 0,
    int EnchantGrade = 0,
    Func<int, int>? EquipIdAt = null,
    Func<int, long>? ReadParam = null,
    Func<string, int>? SkillLevel = null,
    int OptionIndex = -1,
    int OptionId = 0,
    int OptionValue = 0,
    int OptionParam = 0,
    int EquipPos = 0)
{
    /// <summary>current_equip_item_index != -1.</summary>
    public bool HasEquip => EquipItemId != 0;
}

/// <summary>A host that runs an item script: commands such as getrefine read the item from here.</summary>
public interface IItemScriptHost
{
    ItemScriptContext Item { get; }
}

/// <summary>
/// The host for one item script run: the player is attached, variables are in memory. It is also an
/// INpcScriptHost without an NPC, so getitem, delitem, warp ... work in item scripts; dialogs do not.
/// </summary>
public sealed class ItemScriptHost(ItemScriptContext item, IGameApi? api, IScriptVariableStore variables, Func<long, long, long> random, Action<string>? log,
    Runtime.NpcRuntime? npcs = null)
    : INpcScriptHost, IItemScriptHost
{
    public ItemScriptContext Item => item;
    /// <summary>The NPC runtime, so npc_name2id (duplicate_dynamic from an item, e.g. 23278 Help Me Shorty) finds the NPCs.</summary>
    public Runtime.NpcRuntime? Npcs => npcs;
    public IScriptVariableStore Variables => variables;
    public IGameApi? Api => api;
    public bool IsAttached(int rid) => rid == item.CharId;
    public long? ReadParam(int rid, int type) => rid == item.CharId && item.ReadParam is { } f ? f(type) : null;
    public long Random(long min, long max) => random(min, max);
    public void Log(string message) => log?.Invoke($"item {item.ItemId}: {message}");
    /// <summary>The NPC runtime's clocks (the server's), so gettick() is the same game clock as in NPC scripts.</summary>
    public IScriptClock Clock => (IScriptClock?)npcs ?? SystemScriptClock.Instance;

    /// <summary>run_script(script, 0, sd->id, 0): no NPC; the player is the subject.</summary>
    public CallContext Context(ScriptState st) => new(Caller.Npc(0), item.CharId);

    // An item script has no NPC and no dialog (mes, menu ... end it with an error).
    public NpcDialog? Dialog(ScriptState st) => null;
    public int FindNpc(string exName) => npcs?.FindNpc(exName) ?? 0; // npc_name2id: the map's NPCs (live batch 22)
    public bool Reopen(ScriptState st) => false;

    public void Await<T>(ScriptState st, ValueTask<T> task, Action<T> resume)
    {
        Log($"{st.FuncName}: an item script cannot wait for the player");
        st.State = ScriptRunState.End;
    }
}

/// <summary>Compiles item scripts once and runs them.</summary>
public sealed class ItemScriptRunner
{
    /// <summary>What Share swaps in one go, so a run never mixes the old table with the new variable stores.</summary>
    private sealed record Shared(ScriptEnvironment Env, IScriptVariableStore Variables, Runtime.NpcRuntime? Npcs);

    private volatile Shared _shared;
    private readonly IGameApi? _api;
    private readonly CommandRegistry _commands;
    private readonly ConcurrentDictionary<string, ScriptCode?> _cache = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    // rnd_value: Random.Shared is thread-safe; a seeded Random (tests) is not, so it is used under its own lock
    private readonly Random? _seeded;

    public ItemScriptRunner(ScriptEnvironment env, IGameApi? api, CommandRegistry? commands = null, int seed = 0)
    {
        _api = api;
        _commands = commands ?? CreateRegistry();
        _seeded = seed == 0 ? null : new Random(seed);
        // rathena keeps a player's variables in map_session_data, so item and NPC scripts share them
        // (an item script runs for an online player only; Share replaces these stores with the NPC runtime's)
        _shared = new Shared(env, new ScriptVariables(env.Str, _ => true,
            cid => api?.Player.Get(new CallContext(Caller.System), cid) is { Ok: true, Value: { } p } ? p.AccountId : 0), null);
    }

    /// <summary>
    /// Item scripts use the NPC runtime's string table and variable stores from now on (one per-character state, as in
    /// rathena's map_session_data). Called once at start, before players come in; compiled scripts are dropped.
    /// </summary>
    public void Share(ScriptEnvironment env, IScriptVariableStore variables, Runtime.NpcRuntime? npcs = null)
    {
        lock (_gate)
        {
            _shared = new Shared(env, variables, npcs);
            _cache.Clear();
        }
    }

    /// <summary>
    /// The lock that serialises parsing (parse_script rewrites str_data label entries while it runs, ScriptParser.D).
    /// AchievementScriptRunner takes the same lock after Share, so the two runners never parse at the same time.
    /// Item script runs do not take it (see Run).
    /// </summary>
    public Lock Gate => _gate;

    /// <summary>The variable stores item scripts read and write.</summary>
    public IScriptVariableStore Variables => _shared.Variables;

    /// <summary>ShowError / ShowWarning of item scripts.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>The default commands plus the item-only stubs (ItemScriptStubs).</summary>
    public static CommandRegistry CreateRegistry()
    {
        var r = CommandRegistry.CreateDefault();
        foreach (var stub in ItemStubs.ItemScriptStubs.All)
            if (stub is ItemStubs.ItemScStart || !r.IsAdapted(stub.Names[0])) r.Add(stub, replace: stub is ItemStubs.ItemScStart); // sc_start: the fake NPC's default flag
        return r;
    }

    /// <summary>parse_script with SCRIPT_IGNORE_EXTERNAL_BRACKETS; null (and a log line) when it does not parse.</summary>
    public ScriptCode? Compile(string script)
    {
        if (string.IsNullOrWhiteSpace(script)) return null;
        return _cache.GetOrAdd(script, s =>
        {
            ParseResult r;
            lock (_gate) r = new ScriptParser(_shared.Env).Parse(s, ParseOptions.IgnoreExternalBrackets);
            if (r.Error is not null) Log?.Invoke($"item script does not parse: line {r.Error.SourceLine}: {r.Error.Message}");
            return r.Code;
        });
    }

    /// <summary>
    /// run_script(script, 0, sd->id, 0). Runs to the end (item scripts have no dialogs). Runs are not serialised: each
    /// has its own ScriptVm, ScriptState and host; the string table locks itself (StringTable.cs), the variable stores
    /// lock per RegDb (ScriptVariables.cs), command adapters keep no state, and rnd_value is thread-safe (NextRandom).
    /// Scripts of players on different map actors run at the same time, as NPC scripts already do.
    /// </summary>
    public RunResult Run(ItemScriptContext item)
    {
        var code = Compile(item.Script);
        if (code is null) return new RunResult(RunStatus.Ended);
        var shared = _shared;
        var host = new ItemScriptHost(item, _api, shared.Variables, NextRandom, Log, shared.Npcs);
        var vm = new ScriptVm(shared.Env, host, _commands);
        return vm.RunScript(code, 0, item.CharId, 0).Result;
    }

    private long NextRandom(long min, long max)
    {
        if (min > max) (min, max) = (max, min); // rnd_value swaps
        var hi = max == long.MaxValue ? max : max + 1;
        if (_seeded is null) return Random.Shared.NextInt64(min, hi);
        lock (_seeded) return _seeded.NextInt64(min, hi);
    }
}

/// <summary>What the heal and item-skill adapters share (Commands/Heal.cs, Itemheal.cs, Percentheal.cs, Itemskill.cs).</summary>
internal static class CommandApi
{
    public static IGameApi? Api(ScriptState st)
    {
        if (st.Vm.Host.Api is { } api) return api;
        st.Vm.Host.Log($"buildin_{st.FuncName}: no Game API in this host");
        return null;
    }

    /// <summary>The host's context with the player picked by script_charid2sd as subject.</summary>
    public static CallContext Context(ScriptState st, int charId) => st.Vm.Host.Context(st) with { Subject = charId };
}
