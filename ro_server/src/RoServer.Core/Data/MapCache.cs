// Map cells from rAthena's map cache (port of the reader in
// upstream/rathena/src/map/map.cpp:156-167, 3280-3299, 3672-3712).
// File: u32 file_size, u16 map_count, 2 bytes padding; then per map
// char name[12], i16 xs, i16 ys, i32 len, len bytes of zlib-compressed
// .gat cell types. Renewal loads db/map_cache.dat, then db/re/map_cache.dat
// whose maps replace the same names (map_athena.conf / map.cpp map_readallmaps).
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace RoServer.Core.Data;

public sealed class MapCells
{
    public MapCells(string name, int width, int height, byte[] gat)
    {
        Name = name;
        Width = width;
        Height = height;
        Gat = gat;
    }

    public string Name { get; }
    public int Width { get; }
    public int Height { get; }
    /// <summary>Raw .gat type per cell, x + y * Width.</summary>
    public byte[] Gat { get; }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>map_gat2cell: types 1 and 5 are not walkable (unless setcell changed the cell).</summary>
    public bool Walkable(int x, int y) => InBounds(x, y) && (_cells is { } c ? (c[x + y * Width] & (1 << CellWalkable)) != 0 : Gat[x + y * Width] is not (1 or 5));

    /// <summary>Types 1 block projectiles; 5 (gap) lets them through (unless setcell changed the cell).</summary>
    public bool Shootable(int x, int y) => InBounds(x, y) && (_cells is { } c ? (c[x + y * Width] & (1 << CellShootable)) != 0 : Gat[x + y * Width] != 1);

    // Ported from rathena src/map/map.cpp:3402-3429 map_setcell and map_gat2cell (commit 1c33058), GPL-3.0.
    // cell_t (map.hpp:748-761): the bit of each flag in the per-cell word, made from the .gat on the first setcell.
    public const int CellWalkable = 0, CellShootable = 1, CellWater = 2, CellNpc = 3, CellBasilica = 4, CellLandProtector = 5,
        CellNoVending = 6, CellNoChat = 7, CellMaelstrom = 8, CellIceWall = 9, CellNoBuyingStore = 10;

    private ushort[]? _cells;

    /// <summary>
    /// The cells of one map instance: the same .gat (read only) with its own setcell layer, so a setcell on one
    /// world's or instance's map does not reach another (map->cell belongs to the map in rathena).
    /// </summary>
    public MapCells ForMap() => new(Name, Width, Height, Gat);

    /// <summary>map_addinstancemap: a copy under a new name with the current cell flags (memcpy of map->cell).</summary>
    public MapCells CopyAs(string name) => new(name, Width, Height, (byte[])Gat.Clone()) { _cells = (ushort[]?)_cells?.Clone() };

    /// <summary>map_getcell for a cell_t flag (CELL_CHK*: the flag itself).</summary>
    public bool HasCell(int x, int y, int cell)
    {
        if (!InBounds(x, y) || cell < 0 || cell > CellNoBuyingStore) return false;
        if (_cells is { } c) return (c[x + y * Width] & (1 << cell)) != 0;
        var gat = Gat[x + y * Width];
        return cell switch
        {
            CellWalkable => gat is not (1 or 5),
            CellShootable => gat != 1,
            CellWater => gat == 3,
            _ => false,
        };
    }

    /// <summary>map_setcell: sets or clears one cell_t flag. Returns false for a cell off the map or an unknown flag.</summary>
    public bool SetCell(int x, int y, int cell, bool flag)
    {
        if (!InBounds(x, y) || cell < 0 || cell > CellNoBuyingStore) return false;
        if (_cells is null)
        {
            var c = new ushort[Gat.Length];
            for (var i = 0; i < c.Length; i++) // map_gat2cell
                c[i] = (ushort)((Gat[i] is not (1 or 5) ? 1 << CellWalkable : 0) | (Gat[i] != 1 ? 1 << CellShootable : 0)
                                | (Gat[i] == 3 ? 1 << CellWater : 0));
            _cells = c;
        }
        var j = x + y * Width;
        if (flag) _cells[j] |= (ushort)(1 << cell);
        else _cells[j] &= (ushort)~(1 << cell);
        return true;
    }
}

public static class MapCache
{
    public static Dictionary<string, MapCells> Load(RathenaPaths paths)
    {
        var maps = new Dictionary<string, MapCells>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in new[] { "db/map_cache.dat", "db/re/map_cache.dat", "db/import/map_cache.dat" })
        {
            var path = paths.Resolve(file);
            if (File.Exists(path))
                foreach (var m in Read(File.ReadAllBytes(path)))
                    maps[m.Name] = m;
        }
        return maps;
    }

    public static IEnumerable<MapCells> Read(byte[] data)
    {
        var count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(4));
        var p = 8;
        for (var i = 0; i < count; i++)
        {
            var nameEnd = Array.IndexOf(data, (byte)0, p, 12);
            var name = Encoding.ASCII.GetString(data, p, (nameEnd < 0 ? p + 12 : nameEnd) - p);
            var xs = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p + 12));
            var ys = BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(p + 14));
            var len = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(p + 16));
            p += 20;
            if (xs > 0 && ys > 0)
            {
                var cells = new byte[xs * ys];
                using var z = new ZLibStream(new MemoryStream(data, p, len), CompressionMode.Decompress);
                z.ReadExactly(cells);
                yield return new MapCells(name, xs, ys, cells);
            }
            p += len;
        }
    }
}
