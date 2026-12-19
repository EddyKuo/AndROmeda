// Which cells of a map a character can stand on, for the crawler's @warp (Crawl.cs): an NPC behind a counter or a wall
// (alberta_in's Merchant#mer, moc_prydb1's Thief Guide#thief) has no free cell next to it, and @warp to a blocked cell
// lands on a random one, sometimes on a portal. Read from rathena's db/map_cache.dat and db/re/map_cache.dat (the
// renewal file wins), the files ro_server loads (RoServer.Core/Data/MapCache.cs): a header {uint32 file size,
// uint16 map count, 2 bytes}, then per map {char name[12], int16 xs, int16 ys, int32 length, zlib-compressed .gat
// types, one byte a cell}. Types 1 and 5 are walls and cliffs, everything else can be walked on.
using System.IO.Compression;
using System.Text;

namespace RoServer.Diff;

public static class MapCells
{
    private static readonly Lazy<Dictionary<string, (int W, int H, byte[] Gat)>> Maps = new(Load);

    /// <summary>The map's width and height; null when the map cache was not found or has no such map.</summary>
    public static (int W, int H)? Size(string map) => Maps.Value.TryGetValue(map, out var m) ? (m.W, m.H) : null;

    /// <summary>The free cells within range of (x, y), the nearest first; empty when the map cache was not found.</summary>
    public static IEnumerable<(int X, int Y)> FreeAround(string map, int x, int y, int range)
    {
        if (!Maps.Value.TryGetValue(map, out var m)) yield break;
        var cells = new List<(int X, int Y, int D, int R)>();
        for (var dy = -range; dy <= range; dy++)
            for (var dx = -range; dx <= range; dx++)
            {
                int cx = x + dx, cy = y + dy;
                if (cx < 1 || cy < 1 || cx >= m.W || cy >= m.H || m.Gat[cx + cy * m.W] is 1 or 5) continue;
                cells.Add((cx, cy, Math.Max(Math.Abs(dx), Math.Abs(dy)), Math.Abs(dx) + Math.Abs(dy)));
            }
        foreach (var c in cells.OrderBy(c => c.D).ThenBy(c => c.R)) yield return (c.X, c.Y);
    }

    private static Dictionary<string, (int W, int H, byte[] Gat)> Load()
    {
        var maps = new Dictionary<string, (int, int, byte[])>(StringComparer.OrdinalIgnoreCase);
        var db = Find();
        if (db is null) return maps;
        foreach (var file in new[] { Path.Combine(db, "map_cache.dat"), Path.Combine(db, "re", "map_cache.dat") })
        {
            if (!File.Exists(file)) continue;
            var d = File.ReadAllBytes(file);
            var count = BitConverter.ToUInt16(d, 4);
            var at = 8;
            for (var i = 0; i < count && at + 20 <= d.Length; i++)
            {
                var name = Encoding.ASCII.GetString(d, at, 12).TrimEnd('\0');
                int w = BitConverter.ToInt16(d, at + 12), h = BitConverter.ToInt16(d, at + 14), len = BitConverter.ToInt32(d, at + 16);
                at += 20;
                using var z = new ZLibStream(new MemoryStream(d, at, len), CompressionMode.Decompress);
                var gat = new byte[w * h];
                z.ReadExactly(gat);
                maps[name] = (w, h, gat);
                at += len;
            }
        }
        return maps;
    }

    /// <summary>upstream/rathena/db (or ro_server/rathena/db) above the working directory or the program.</summary>
    private static string? Find()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                // a clone of the repo has only the ro_server/rathena junction
                foreach (var db in new[] { Path.Combine(dir.FullName, "upstream", "rathena", "db"), Path.Combine(dir.FullName, "ro_server", "rathena", "db") })
                    if (File.Exists(Path.Combine(db, "map_cache.dat"))) return db;
            }
        return null;
    }
}
