// Ported from rathena (commit 1c33058), GPL-3.0:
//   src/common/mapindex.cpp:24-41   mapindex_getmapname
//   src/common/mapindex.cpp:110-121 mapindex_name2idx
//   src/common/mapindex.cpp:131-176 mapindex_init (db/map_index.txt + db/import/map_index.txt), mapindex_addmap
//   src/map/map.cpp:3672-3712       map_readfromcache (only the header and the size of each map)
//   src/map/map.cpp map_readallmaps (cache order db/import, db/re, db; maps without index or cache are removed)
//   src/map/map.cpp map_config_read (map:, delmap:, npc:, delnpc:, import:)
//
// Only what the NPC loader needs: which maps the map-server loads, their ids and sizes.
// Differences on purpose: the map cells are not decompressed; map_addmap's "clear" and
// delmap's "all" are handled, other map_athena.conf settings are ignored.
using System.Buffers.Binary;
using System.Text;

namespace RoServer.Scripting.Rathena;

public sealed record MapInfo(int Id, string Name, int Index, int Xs, int Ys);

public sealed class MapCatalog
{
    private const int MapNameLength = 12; // MAP_NAME_LENGTH (11 + NUL)
    private const int MapNameLengthExt = 16; // MAP_NAME_LENGTH_EXT
    private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
    private readonly Dictionary<string, MapInfo> _maps = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, MapInfo> Maps => _maps;
    public List<string> Messages { get; } = [];

    /// <summary>mapindex_getmapname: strips ".gat" and cuts to 11 characters.</summary>
    public static string NormalizeName(string s)
    {
        var len = Math.Min(s.Length, MapNameLengthExt);
        if (len == MapNameLengthExt) len--;
        if (len >= 4 && s.AsSpan(len - 4, 4).Equals(".gat", StringComparison.OrdinalIgnoreCase)) len -= 4;
        len = Math.Min(len, MapNameLength - 1);
        var cut = s[..len];
        var nul = cut.IndexOf('\0');
        return nul >= 0 ? cut[..nul] : cut;
    }

    /// <summary>mapindex_name2id: 0 when the map is not in map_index.txt.</summary>
    public int IndexOf(string name) => _index.GetValueOrDefault(NormalizeName(name));

    /// <summary>map_mapname2mapid: the loaded map, or null (-1).</summary>
    public MapInfo? Find(string name) => _maps.GetValueOrDefault(NormalizeName(name));

    /// <summary>
    /// Reads map_index.txt, the map: lines reachable from <paramref name="mapConfNames"/> (default
    /// conf/map_athena.conf) and the map caches. The npc:/delnpc: lines met on the way go to <paramref name="npcFiles"/>.
    /// </summary>
    public static MapCatalog Load(string rathenaRoot, NpcFileList? npcFiles = null, string dbPath = "re")
    {
        var cat = new MapCatalog();
        cat.ReadIndex(Path.Combine(rathenaRoot, "db", "map_index.txt"), true);
        cat.ReadIndex(Path.Combine(rathenaRoot, "db", "import", "map_index.txt"), false);

        var mapNames = new List<string>();
        cat.ReadMapConfig(rathenaRoot, "conf/map_athena.conf", mapNames, npcFiles, 0);

        var caches = new List<Dictionary<string, (int Xs, int Ys)>>();
        foreach (var rel in new[] { "db/import/map_cache.dat", $"db/{dbPath}/map_cache.dat", "db/map_cache.dat" })
        {
            var path = Path.Combine(rathenaRoot, rel);
            if (!File.Exists(path))
            {
                cat.Messages.Add($"Unable to open map cache file {rel}");
                continue;
            }
            caches.Add(ReadCache(File.ReadAllBytes(path)));
        }

        var id = 0;
        foreach (var name in mapNames)
        {
            (int Xs, int Ys) size = default;
            var found = false;
            foreach (var c in caches)
                if (c.TryGetValue(name, out size) && size.Xs > 0 && size.Ys > 0 && (long)size.Xs * size.Ys <= 512 * 512 /* MAX_MAP_SIZE */)
                {
                    found = true;
                    break;
                }
            var idx = cat.IndexOf(name);
            if (idx == 0 || !found)
            {
                cat.Messages.Add($"map {name} removed (index {idx}, in cache {found})");
                continue;
            }
            if (cat._maps.ContainsKey(name))
            {
                cat.Messages.Add($"Map {name} already loaded!");
                continue;
            }
            cat._maps[name] = new MapInfo(id++, name, idx, size.Xs, size.Ys);
        }
        return cat;
    }

    private void ReadIndex(string path, bool required)
    {
        if (!File.Exists(path))
        {
            if (required) throw new FileNotFoundException("Unable to read mapindex config file", path);
            return;
        }
        var last = -1;
        foreach (var raw in File.ReadLines(path, Encoding.Latin1))
        {
            if (raw.StartsWith("//", StringComparison.Ordinal)) continue;
            // sscanf(line, "%11s\t%d", map_name, &index)
            var s = raw.AsSpan().TrimStart(" \t\r\n\v\f");
            var end = 0;
            while (end < s.Length && end < 11 && !char.IsWhiteSpace(s[end])) end++;
            if (end == 0) continue;
            var name = s[..end].ToString();
            var rest = s[end..].TrimStart(" \t\r\n\v\f");
            int index;
            var digits = 0;
            if (rest.Length > 0 && (rest[0] == '-' || rest[0] == '+')) digits++;
            while (digits < rest.Length && char.IsAsciiDigit(rest[digits])) digits++;
            if (digits > 0 && int.TryParse(rest[..digits], out var v)) index = v;
            else index = last + 1;
            AddMap(index, name);
            last = index;
        }
    }

    /// <summary>mapindex_addmap.</summary>
    private void AddMap(int index, string name)
    {
        if (index < 0 || index >= 2000) return; // MAX_MAPINDEX
        var n = NormalizeName(name);
        if (n.Length == 0) return;
        foreach (var (k, v) in _index)
            if (v == index) { _index.Remove(k); break; } // overriding index
        _index[n] = index; // strdb_iput
    }

    private void ReadMapConfig(string root, string rel, List<string> maps, NpcFileList? npcFiles, int depth)
    {
        var path = Path.Combine(root, rel);
        if (depth > 32 || !File.Exists(path))
        {
            Messages.Add($"Map configuration file not found at: {rel}");
            return;
        }
        foreach (var (w1, w2) in NpcFileList.ConfLines(path))
        {
            if (w1.Equals("map", StringComparison.OrdinalIgnoreCase))
            {
                if (w2.Equals("clear", StringComparison.OrdinalIgnoreCase)) maps.Clear();
                else maps.Add(NormalizeName(w2));
            }
            else if (w1.Equals("delmap", StringComparison.OrdinalIgnoreCase))
            {
                if (w2.Equals("all", StringComparison.OrdinalIgnoreCase)) maps.Clear();
                else maps.RemoveAll(m => m.Equals(NormalizeName(w2), StringComparison.OrdinalIgnoreCase));
            }
            else if (w1.Equals("npc", StringComparison.OrdinalIgnoreCase)) npcFiles?.Add(w2, rel);
            else if (w1.Equals("delnpc", StringComparison.OrdinalIgnoreCase)) npcFiles?.Remove(w2);
            else if (w1.Equals("import", StringComparison.OrdinalIgnoreCase)) ReadMapConfig(root, w2, maps, npcFiles, depth + 1);
        }
    }

    /// <summary>map_cache.dat: header {uint32 file_size; uint16 map_count; pad}, then {name[12]; int16 xs, ys; int32 len; data}.</summary>
    private static Dictionary<string, (int, int)> ReadCache(byte[] buf)
    {
        var result = new Dictionary<string, (int, int)>(StringComparer.Ordinal);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(buf.AsSpan(4));
        var p = 8;
        for (var i = 0; i < count && p + 20 <= buf.Length; i++)
        {
            var nameBytes = buf.AsSpan(p, MapNameLength);
            var nul = nameBytes.IndexOf((byte)0);
            var name = Encoding.Latin1.GetString(nul >= 0 ? nameBytes[..nul] : nameBytes);
            int xs = BinaryPrimitives.ReadInt16LittleEndian(buf.AsSpan(p + 12));
            int ys = BinaryPrimitives.ReadInt16LittleEndian(buf.AsSpan(p + 14));
            var len = BinaryPrimitives.ReadInt32LittleEndian(buf.AsSpan(p + 16));
            result.TryAdd(name, (xs, ys)); // the first entry wins (strcmp loop breaks at the first match)
            p += 20 + len;
        }
        return result;
    }
}
