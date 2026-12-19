// Ported from rathena src/map/script.cpp:207-230 (str_data, str_buf, str_num) and
// 650-760 (calc_hash, get_str, search_str, add_str) (commit 1c33058), GPL-3.0.
//
// Differences on purpose:
// - The ELF hash buckets (str_hash) are replaced by a dictionary keyed by the
//   ASCII-lowercased name. Ids are still handed out in order of first use
//   (str_num++), so a name gets the same id as in rAthena when the same
//   strings are added in the same order; the hash only sped up lookups.
// - Names are kept as raw bytes; the dictionary key is a Latin-1 string of
//   the lowercased bytes, which round-trips every byte value.
// - Search and Add take a lock: at run time add_str is called from scripts on several map
//   actors (setd, getd, getunitdata, getinventorylist, monster, achievement ARGn, variables loaded
//   from the database), see RegDb.cs. NPC and item scripts run on many map actors at once without
//   any other lock (ItemScriptRunner.Run); ItemScriptConcurrencyTests checks Add under contention.
//   The StrData fields are written only by ScriptParser (startup, or under ItemScriptRunner.Gate);
//   a running script only reads C_FUNC / C_INT / C_PARAM entries, which a parse never touches (ScriptParser.D).
namespace RoServer.Scripting.Rathena;

/// <summary>One str_data entry: a name and what it currently means to the parser.</summary>
public sealed class StrData
{
    public COp Type;
    public int Backpatch = -1;
    public int Label = -1;
    public long Val;
    public bool Deprecated;
    public byte[] Name = [];
    /// <summary>The replacement constant named by a deprecation (str_data.name).</summary>
    public string? ConstantName;
}

public sealed class StringTable
{
    /// <summary>LABEL_NEXTLINE = 1, LABEL_START (script.hpp:142).</summary>
    public const int LabelNextLine = 1, LabelStart = 2;

    private readonly List<StrData> _data = [];
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    public StringTable()
    {
        _data.Add(new StrData()); // 0: unused
        _data.Add(new StrData()); // 1: LABEL_NEXTLINE ('-' label fix-ups)
    }

    /// <summary>str_num: the next id to be assigned.</summary>
    public int Count { get { lock (_gate) return _data.Count; } }

    public StrData this[int id] { get { lock (_gate) return _data[id]; } }

    /// <summary>get_str: the name as first added (first-seen spelling wins).</summary>
    public byte[] GetStr(int id) => this[id].Name;

    public string GetString(int id) => CType.Latin1(this[id].Name);

    /// <summary>search_str: id of the name (case-insensitive), or -1.</summary>
    public int Search(ReadOnlySpan<byte> name)
    {
        var key = CType.LowerKey(name);
        lock (_gate) return _index.TryGetValue(key, out var id) ? id : -1;
    }

    public int Search(string name) => Search(CType.Bytes(name));

    /// <summary>add_str: id of the name, adding it when new.</summary>
    public int Add(ReadOnlySpan<byte> name)
    {
        var key = CType.LowerKey(name);
        var bytes = name.ToArray();
        lock (_gate)
        {
            if (_index.TryGetValue(key, out var id)) return id;
            id = _data.Count;
            _data.Add(new StrData { Type = COp.C_NOP, Name = bytes });
            _index.Add(key, id);
            return id;
        }
    }

    public int Add(string name) => Add(CType.Bytes(name));
}
