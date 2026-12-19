// db/map_index.txt: the fixed map index rAthena stores for a map (PC_FEEL_* keeps it). Ported from rathena
// (commit 1c33058), GPL-3.0: src/common/mapindex.cpp:24-41 (mapindex_getmapname), 74-108 (mapindex_addmap),
// 110-121 (mapindex_name2idx), 123-129 (mapindex_idx2name), 131-176 (mapindex_init: db/map_index.txt then db/import/map_index.txt; a line
// without an index takes the previous index + 1, MAX_MAPINDEX 2000).
using System.Text;

namespace RoServer.Core.Data;

public sealed class MapIndexDb
{
    private const int MaxMapIndex = 2000; // mmo.hpp MAX_MAPINDEX
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly Dictionary<int, string> _names = new();

    public static MapIndexDb Empty { get; } = new();

    /// <summary>mapindex_name2id: 0 when the map is not listed.</summary>
    public int IndexOf(string name) => _index.GetValueOrDefault(NormalizeName(name));

    /// <summary>mapindex_id2name: "" when the index is not used.</summary>
    public string NameOf(int index) => _names.GetValueOrDefault(index, "");

    public int Count => _index.Count;

    public static MapIndexDb Load(RathenaPaths paths)
    {
        var db = new MapIndexDb();
        db.Read(paths.Resolve("db/map_index.txt"));
        db.Read(paths.Resolve("db/import/map_index.txt"));
        return db;
    }

    /// <summary>mapindex_getmapname: strips ".gat" and cuts to MAP_NAME_LENGTH - 1 characters.</summary>
    public static string NormalizeName(string s)
    {
        var len = Math.Min(s.Length, 15);
        if (len >= 4 && s.AsSpan(len - 4, 4).Equals(".gat", StringComparison.OrdinalIgnoreCase)) len -= 4;
        return s[..Math.Min(len, 11)];
    }

    private void Read(string path)
    {
        if (!File.Exists(path)) return;
        var last = -1;
        foreach (var raw in File.ReadLines(path, Encoding.Latin1))
        {
            if (raw.StartsWith("//", StringComparison.Ordinal)) continue;
            var parts = raw.Split((char[])[' ', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            var name = parts[0].Length > 11 ? parts[0][..11] : parts[0]; // sscanf %11s
            var index = parts.Length > 1 && int.TryParse(parts[1], out var v) ? v : last + 1;
            Add(index, name);
            last = index;
        }
    }

    private void Add(int index, string name)
    {
        if (index < 0 || index >= MaxMapIndex) return;
        var n = NormalizeName(name);
        if (n.Length == 0) return;
        if (_names.TryGetValue(index, out var old)) _index.Remove(old); // overriding an index
        _index[n] = index;
        _names[index] = n;
    }
}
