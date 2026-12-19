// Loads and saves script variables (PRD §4.3 D3, §5.4): character variables (name, name$) with the character,
// account variables (#name) and global account variables (##name) with the account, server variables ($name)
// on their own. Written for ro_server after rathena's storage (commit 1c33058), GPL-3.0:
//  - src/char/int_registry / char.cpp inter_accreg_fromsql, inter_charreg (char_reg_num / char_reg_str,
//    acc_reg_num / acc_reg_str, global_acc_reg_num / global_acc_reg_str: key, index, value)
//  - src/map/mapreg.cpp:183-268 script_load_mapreg / script_save_mapreg (only '$' names, '$@' stay in memory)
//
// Differences on purpose: a store is written whole (DELETE + INSERT) when its RegDb.Version changed since the last
// save, inside the character save's transaction; rathena sends each changed key. Keys are the names in lower case
// (names are case-insensitive, add_str). A character whose stores were never loaded is not written, so an
// empty in-memory store cannot wipe the table.
using System.Runtime.CompilerServices;
using Dapper;
using Npgsql;
using RoServer.Bootstrap;
using RoServer.Scripting.Rathena;
using RoServer.Scripting.Runtime;

namespace RoServer.Modules.Persistence;

public sealed class ScriptVarStore(Db db, ScriptVariables vars, Action<string>? log = null) : IScriptVarStore
{
    /// <summary>The varchar(254) / varchar(255) of rathena's value columns, in bytes.</summary>
    private const int RegStrLength = 254, MapRegStrLength = 255;
    /// <summary>The key column (varchar(32)).</summary>
    private const int KeyLength = 32;

    private readonly ConditionalWeakTable<RegDb, StrongBox<long>> _saved = new();

    public ScriptVariables Vars => vars;

    private sealed record Row(string Key, long Index, long? NumValue, byte[]? StrValue);

    // ---------------------------------------------------------------- characters and accounts

    /// <summary>pc_reg_received: the character's and the account's stores, read inside the login load.</summary>
    public async Task LoadCharAsync(NpgsqlConnection c, int charId, int accountId)
    {
        vars.Attach(charId, accountId);
        Fill(vars.CharacterStore(charId)!, await c.QueryAsync<Row>(
            "SELECT key, index, num_value, str_value FROM char_var WHERE char_id = @charId", new { charId }));
        var acc = (await c.QueryAsync<(bool Global, string Key, long Index, long? NumValue, byte[]? StrValue)>(
            "SELECT global, key, index, num_value, str_value FROM account_var WHERE account_id = @accountId", new { accountId })).ToList();
        Fill(vars.AccountStore(accountId, false)!, acc.Where(r => !r.Global).Select(r => new Row(r.Key, r.Index, r.NumValue, r.StrValue)));
        Fill(vars.AccountStore(accountId, true)!, acc.Where(r => r.Global).Select(r => new Row(r.Key, r.Index, r.NumValue, r.StrValue)));
    }

    /// <summary>
    /// Writes the changed stores of a loaded character inside the save transaction. Returns what the caller runs once
    /// the transaction committed: the stores are marked saved only then, so a rolled back save writes them again next
    /// time (Wave 0 P0-3). Null when nothing was written.
    /// </summary>
    public async Task<Action?> SaveCharAsync(NpgsqlConnection c, NpgsqlTransaction tx, int charId, int accountId)
    {
        if (!vars.IsLoaded(charId)) return null;
        Action? marks = null;
        if (vars.CharacterStore(charId) is { } ch && Changed(ch, out var v1))
        {
            await c.ExecuteAsync("DELETE FROM char_var WHERE char_id = @charId", new { charId }, tx);
            if (Columns(Rows(ch, RegStrLength)) is { } rows)
                await c.ExecuteAsync("INSERT INTO char_var (char_id, key, index, num_value, str_value) SELECT @charId, * FROM UNNEST(@keys, @indexes, @nums, @strs)",
                    new { charId, rows.keys, rows.indexes, rows.nums, rows.strs }, tx);
            marks += () => Mark(ch, v1);
        }
        foreach (var global in new[] { false, true })
        {
            if (vars.AccountStore(accountId, global) is not { } acc || !Changed(acc, out var v)) continue;
            await c.ExecuteAsync("DELETE FROM account_var WHERE account_id = @accountId AND global = @global", new { accountId, global }, tx);
            if (Columns(Rows(acc, RegStrLength)) is { } rows)
                await c.ExecuteAsync(
                    "INSERT INTO account_var (account_id, global, key, index, num_value, str_value) SELECT @accountId, @global, * FROM UNNEST(@keys, @indexes, @nums, @strs)",
                    new { accountId, global, rows.keys, rows.indexes, rows.nums, rows.strs }, tx);
            marks += () => Mark(acc, v);
        }
        return marks;
    }

    /// <summary>The character left and was saved: its stores (and its @ variables) are freed.</summary>
    public void Unload(int charId) => vars.Forget(charId);

    // ---------------------------------------------------------------- mapreg

    /// <summary>script_load_mapreg: the '$' variables, before OnInit runs.</summary>
    public async Task LoadServerAsync()
    {
        await using var c = await db.OpenAsync();
        Fill(vars.Server, await c.QueryAsync<Row>("SELECT key, index, num_value, str_value FROM server_var"));
    }

    /// <summary>script_save_mapreg: the '$' variables ('$@' stay in memory), when they changed.</summary>
    public async Task SaveServerAsync()
    {
        if (!Changed(vars.Server, out var v)) return;
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await c.ExecuteAsync("DELETE FROM server_var", transaction: tx);
        if (Columns(Rows(vars.Server, MapRegStrLength).Where(r => !r.Key.StartsWith("$@", StringComparison.Ordinal))) is { } rows)
            await c.ExecuteAsync("INSERT INTO server_var (key, index, num_value, str_value) SELECT * FROM UNNEST(@keys, @indexes, @nums, @strs)",
                new { rows.keys, rows.indexes, rows.nums, rows.strs }, tx);
        await tx.CommitAsync();
        Mark(vars.Server, v);
    }

    // ---------------------------------------------------------------- rows

    private void Fill(RegDb store, IEnumerable<Row> rows)
    {
        foreach (var r in rows)
        {
            if (r.Index is < 0 or > uint.MaxValue - 1) continue;
            var uid = vars.Uid(r.Key, (uint)r.Index);
            if (r.StrValue is not null) store.SetStr(uid, r.StrValue);
            else store.SetNum(uid, r.NumValue ?? 0);
        }
        Mark(store, store.Version);
    }

    private IEnumerable<Row> Rows(RegDb store, int strMax)
    {
        foreach (var (uid, num, str) in store.Entries())
        {
            var key = vars.NameOf(uid).ToLowerInvariant();
            if (key.Length == 0 || key.Length > KeyLength)
            {
                log?.Invoke($"script variable '{key}' is longer than {KeyLength} bytes and is not saved");
                continue;
            }
            long index = RegDb.VarIndex(uid);
            if (str is not null)
            {
                if (str.Length == 0) continue;
                yield return new Row(key, index, null, str.Length > strMax ? str[..strMax] : str);
            }
            else if (num is { } n && n != 0) yield return new Row(key, index, n, null);
        }
    }

    /// <summary>
    /// The rows as one array per column for INSERT ... SELECT FROM UNNEST: one statement per store instead of one per
    /// variable (code review §4.3 A4), the rows in the same order. Null when there are none.
    /// </summary>
    private static (string[] keys, long[] indexes, long?[] nums, byte[]?[] strs)? Columns(IEnumerable<Row> rows)
    {
        var list = rows.ToList();
        if (list.Count == 0) return null;
        return ([.. list.Select(r => r.Key)], [.. list.Select(r => r.Index)], [.. list.Select(r => r.NumValue)], [.. list.Select(r => r.StrValue)]);
    }

    private bool Changed(RegDb store, out long version)
    {
        version = store.Version;
        return !_saved.TryGetValue(store, out var box) || box.Value != version;
    }

    private void Mark(RegDb store, long version) => _saved.AddOrUpdate(store, new StrongBox<long>(version));
}
