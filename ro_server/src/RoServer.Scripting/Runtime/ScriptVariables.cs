// The variable stores of the NPC runtime (PRD §5.4): one RegDb per scope and owner.
// Ported from rathena (commit 1c33058), GPL-3.0, for what lives where:
//  - src/map/pc.hpp:516-520 (sd->regs: char reg num/str, account reg, global account reg; sd->vars_ok)
//  - src/map/mapreg.cpp (mapreg_db: $ and $@ in one store; only $ is saved, mapreg_save 236-268)
//  - src/map/script.cpp:2685-2835 get_val_ (which prefix reads which store)
//
// rathena keeps the player's stores in map_session_data and the account ones on the login server; here they
// are kept by character id / account id so the persistence layer (RoServer.Host) can load them on login,
// save them with the character and drop them on logout. Every RegDb locks itself (RegDb.cs), so a store
// can be read and written from any map actor.
using System.Collections.Concurrent;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed class ScriptVariables(StringTable strings, Func<int, bool> online, Func<int, int> accountOf) : IScriptVariableStore
{
    private sealed class CharVars
    {
        public readonly RegDb Permanent = new();
        public readonly RegDb Temp = new();
    }

    private sealed class AccountVars
    {
        public readonly RegDb Local = new();
        public readonly RegDb Global = new();
    }

    private readonly ConcurrentDictionary<int, CharVars> _chars = new();
    private readonly ConcurrentDictionary<int, AccountVars> _accounts = new();
    private readonly ConcurrentDictionary<int, int> _accountOf = new();
    private readonly ConcurrentDictionary<int, RegDb> _instances = new();
    private readonly ConcurrentDictionary<int, bool> _loaded = new();

    /// <summary>mapreg_db: $ and $@ variables.</summary>
    public RegDb Server { get; } = new();

    public StringTable Strings => strings;

    public RegDb? Get(VarScope scope, int rid, int instanceId)
    {
        switch (scope)
        {
            case VarScope.Npc: throw new ArgumentException("NPC variables live in ScriptCode.Local", nameof(scope));
            case VarScope.Global or VarScope.GlobalTemp: return Server;
            case VarScope.Instance: return instanceId == 0 ? null : _instances.GetOrAdd(instanceId, _ => new RegDb());
        }
        if (rid == 0 || !online(rid)) return null;
        switch (scope)
        {
            case VarScope.Character: return Char(rid).Permanent;
            case VarScope.CharacterTemp: return Char(rid).Temp;
            default:
                var aid = AccountOf(rid);
                if (aid == 0) return null;
                var a = _accounts.GetOrAdd(aid, _ => new AccountVars());
                return scope == VarScope.AccountGlobal ? a.Global : a.Local;
        }
    }

    private CharVars Char(int charId) => _chars.GetOrAdd(charId, _ => new CharVars());

    private int AccountOf(int charId)
    {
        if (_accountOf.TryGetValue(charId, out var aid)) return aid;
        aid = accountOf(charId);
        if (aid != 0) _accountOf[charId] = aid;
        return aid;
    }

    // ---------------------------------------------------------------- persistence (RoServer.Host)

    /// <summary>pc_reg_received: a character came online; its stores start empty, the loader fills them.</summary>
    public void Attach(int charId, int accountId)
    {
        _accountOf[charId] = accountId;
        _chars[charId] = new CharVars();
        _accounts[accountId] = new AccountVars();
        _loaded[charId] = true;
    }

    /// <summary>The character's stores came from the database (Attach): only those are saved back.</summary>
    public bool IsLoaded(int charId) => _loaded.ContainsKey(charId);

    /// <summary>instance_destroy: the instance's ' variables are freed (idata->regs, rathena instance.cpp:1003-1009).</summary>
    public void DropInstance(int instanceId) => _instances.TryRemove(instanceId, out _);

    /// <summary>The character logged out and was saved: its stores (and @ variables) are freed.</summary>
    public void Forget(int charId)
    {
        _chars.TryRemove(charId, out _);
        _loaded.TryRemove(charId, out _);
        if (_accountOf.TryRemove(charId, out var aid) && !_accountOf.Values.Contains(aid)) _accounts.TryRemove(aid, out _);
    }

    /// <summary>The permanent character store (name), null when the character is not loaded.</summary>
    public RegDb? CharacterStore(int charId) => _chars.TryGetValue(charId, out var c) ? c.Permanent : null;

    /// <summary>The account store (#name, or ##name when global), null when the account is not loaded.</summary>
    public RegDb? AccountStore(int accountId, bool global) =>
        _accounts.TryGetValue(accountId, out var a) ? global ? a.Global : a.Local : null;

    /// <summary>The variable's uid (add_str of the name, then the array index).</summary>
    public long Uid(string name, uint index = 0) => RegDb.Uid(strings.Add(name), index);

    /// <summary>The name of a uid as rathena's str_data holds it.</summary>
    public string NameOf(long uid) => strings.GetString(RegDb.VarId(uid));

    // ---------------------------------------------------------------- accessors for other systems

    /// <summary>
    /// A variable of a loaded character, by its script name (e.g. "#CASHPOINTS", "##PREMIUM", "Zeny_spent"): the prefix
    /// picks the store like get_val_. Null when the character's stores are not loaded.
    /// </summary>
    public RegDb? StoreFor(int charId, string name)
    {
        if (name.Length == 0 || !_accountOf.TryGetValue(charId, out var aid)) return null;
        return name[0] switch
        {
            '@' => _chars.TryGetValue(charId, out var c) ? c.Temp : null,
            '#' => AccountStore(aid, name.Length > 1 && name[1] == '#'),
            '$' => Server,
            _ => CharacterStore(charId),
        };
    }

    public long GetNum(int charId, string name, uint index = 0) => StoreFor(charId, name)?.GetNum(Uid(name, index)) ?? 0;

    public byte[] GetStr(int charId, string name, uint index = 0) => StoreFor(charId, name)?.GetStr(Uid(name, index)) ?? [];

    /// <summary>pc_setreg-style write; false when the character's stores are not loaded.</summary>
    public bool SetNum(int charId, string name, long value, uint index = 0)
    {
        if (StoreFor(charId, name) is not { } db) return false;
        db.SetNum(Uid(name, index), value);
        return true;
    }

    public bool SetStr(int charId, string name, byte[] value, uint index = 0)
    {
        if (StoreFor(charId, name) is not { } db) return false;
        db.SetStr(Uid(name, index), value);
        return true;
    }
}
