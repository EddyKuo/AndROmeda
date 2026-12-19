// Test tooling for the NPC coverage gate (PRD §9.4 V4), not in rAthena: the crawler puts the database back before each
// dialog path (db_restore), but the NPC variables (.name, kept with the script, ScriptCode.Local) and the server's temp
// variables ($@name, mapreg_db) live only in memory, so a path used to start from whatever the paths before it left
// there. A snapshot copies both; restoring it puts them back as they were. The permanent server variables ($name) are
// left alone: db_restore puts back their table and the crawler resets the ones a variant set (Crawl.cs).
// The scripts are the ones ScriptCoverage registered, so snapshots are taken only while coverage is recorded.
using System.Collections.Concurrent;
using RoServer.Scripting.Rathena;

namespace RoServer.Scripting.Runtime;

public sealed class ScriptVarSnapshots(ScriptVariables vars)
{
    private sealed record Store(RegDb Db, List<(long Uid, long? Num, byte[]? Str)> Entries);

    private readonly ConcurrentDictionary<string, List<Store>> _saved = new(StringComparer.Ordinal);

    /// <summary>Copies every NPC variable and every $@ variable under name; returns the number of variables copied.</summary>
    public int Take(string name)
    {
        List<Store> stores = [new(vars.Server, vars.Server.Entries().Where(e => IsTemp(e.Uid)).ToList())];
        foreach (var code in ScriptCoverage.Codes.Distinct()) stores.Add(new(code.Local, code.Local.Entries()));
        _saved[name] = stores;
        return stores.Sum(s => s.Entries.Count);
    }

    /// <summary>Puts the variables of snapshot name back; false when there is none by that name.</summary>
    public bool Restore(string name)
    {
        if (!_saved.TryGetValue(name, out var stores)) return false;
        foreach (var (db, entries) in stores)
        {
            // drop what was set since (for the server store only the $@ variables), then write the copy back
            foreach (var (uid, num, _) in db.Entries())
            {
                if (db == vars.Server && !IsTemp(uid)) continue;
                if (num is not null) db.SetNum(uid, 0); else db.SetStr(uid, []);
            }
            foreach (var (uid, num, str) in entries)
            {
                if (num is { } n) db.SetNum(uid, n);
                else if (str is not null) db.SetStr(uid, str);
            }
        }
        return true;
    }

    private bool IsTemp(long uid) => vars.Strings.GetString(RegDb.VarId(uid)).StartsWith("$@", StringComparison.Ordinal);
}
