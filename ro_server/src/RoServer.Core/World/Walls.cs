// Invisible walls (setwall, checkwall, delwall). Ported from rathena src/map/map.cpp (commit 1c33058), GPL-3.0:
// map_iwall_exist 3453-3456, map_iwall_nextxy 3458-3473, map_iwall_set 3475-3518, map_iwall_get 3520-3540,
// map_iwall_remove 3542-3563, map_cell2gat 3301-3310; clif_changemapcell (clif.cpp, ZC_UPDATE_MAPINFO to ALL_SAMEMAP).
//
// iwall_db is one table per world keyed by the wall name. The cells belong to the map, so they are changed on the map's
// actor (the caller posts the job there). clif_parse_LoadEndAck calls SendTo (RoServer.Host MapServer, clif.cpp:11090).
// Left out: iwall_num copied to instance maps (map.cpp:2863).
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Text;
using RoServer.Core.Data;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.World;

public static class Walls
{
    /// <summary>iwall_data: the cells from x,y going dir, size of them (cut at the first unwalkable cell).</summary>
    public sealed class Wall
    {
        public required MapInstance Map { get; init; }
        public required int X { get; init; }
        public required int Y { get; init; }
        public required int Dir { get; init; }
        public required bool Shootable { get; init; }
        public required string Name { get; init; }
        public int Size { get; set; }
    }

    private static readonly ConditionalWeakTable<GameWorld, ConcurrentDictionary<string, Wall>> Tables = new();
    private static ConcurrentDictionary<string, Wall> Table(GameWorld world) => Tables.GetValue(world, _ => new(StringComparer.Ordinal));

    /// <summary>map_iwall_exist.</summary>
    public static bool Exists(GameWorld world, string name) => Table(world).ContainsKey(name);

    /// <summary>map_iwall_nextxy: the cell pos steps from x,y in direction dir.</summary>
    public static (int X, int Y) NextXy(int x, int y, int dir, int pos)
    {
        int x1, y1;
        if (dir is 0 or 4) x1 = x; // Keep X (DIR_NORTH, DIR_SOUTH)
        else if (dir is > 0 and < 4) x1 = x - pos; // Going left
        else x1 = x + pos; // Going right
        if (dir is 2 or 6) y1 = y; // DIR_WEST, DIR_EAST
        else if (dir is > 2 and < 6) y1 = y - pos;
        else y1 = y + pos;
        return (x1, y1);
    }

    /// <summary>map_cell2gat: the .gat type the client shows for the cell.</summary>
    public static int GatType(MapCells cells, int x, int y)
    {
        var walk = cells.HasCell(x, y, MapCells.CellWalkable);
        var shoot = cells.HasCell(x, y, MapCells.CellShootable);
        var water = cells.HasCell(x, y, MapCells.CellWater);
        if (walk && shoot && !water) return 0;
        if (!walk && !shoot && !water) return 1;
        if (walk && shoot && water) return 3;
        if (!walk && shoot && !water) return 5;
        return 1; // default to 'wall' (map_cell2gat: cell has no matching gat type)
    }

    private static ZcUpdateMapinfo CellPacket(MapInstance map, MapCells cells, int x, int y) => new()
    {
        X = (short)x, Y = (short)y, Type = (short)GatType(cells, x, y),
        MapName = Encoding.ASCII.GetBytes(map.ClientName + ".gat"), // mapindex_getmapname_ext
    };

    private static void SendCell(MapInstance map, MapCells cells, int x, int y)
    {
        var p = CellPacket(map, cells, x, y);
        foreach (var sd in map.Players) sd.Send(p); // clif_changemapcell: ALL_SAMEMAP
    }

    /// <summary>
    /// map_iwall_set: false for size &lt; 1, a name in use or an unwalkable starting cell; else the cells become
    /// unwalkable (and shootable or not) up to the first unwalkable one. Run on the map's actor.
    /// </summary>
    public static bool Set(GameWorld world, MapInstance map, int x, int y, int size, int dir, bool shootable, string name)
    {
        if (size < 1 || map.Cells is not { } cells) return false;
        var table = Table(world);
        if (table.ContainsKey(name)) return false; // Already Exists
        if (!cells.Walkable(x, y)) return false; // Starting cell problem (CELL_CHKNOREACH)
        var wall = new Wall { Map = map, X = x, Y = y, Dir = dir, Shootable = shootable, Name = name };
        if (!table.TryAdd(name, wall)) return false;
        var i = 0;
        for (; i < size; i++)
        {
            var (x1, y1) = NextXy(x, y, dir, i);
            if (!cells.Walkable(x1, y1)) break; // Collision
            cells.SetCell(x1, y1, MapCells.CellWalkable, false);
            cells.SetCell(x1, y1, MapCells.CellShootable, shootable);
            SendCell(map, cells, x1, y1);
        }
        wall.Size = i;
        return true;
    }

    /// <summary>The wall of that name, for the caller to find its map before <see cref="Remove"/>.</summary>
    public static Wall? Get(GameWorld world, string name) => Table(world).GetValueOrDefault(name);

    /// <summary>map_iwall_remove: the cells become walkable and shootable again. Run on the wall's map actor.</summary>
    public static bool Remove(GameWorld world, string name)
    {
        if (!Table(world).TryRemove(name, out var wall)) return false; // Nothing to do
        if (wall.Map.Cells is not { } cells) return true;
        for (var i = 0; i < wall.Size; i++)
        {
            var (x1, y1) = NextXy(wall.X, wall.Y, wall.Dir, i);
            cells.SetCell(x1, y1, MapCells.CellShootable, true);
            cells.SetCell(x1, y1, MapCells.CellWalkable, true);
            SendCell(wall.Map, cells, x1, y1);
        }
        return true;
    }

    /// <summary>map_iwall_get: the wall cells of the player's map, to the player alone.</summary>
    public static void SendTo(GameWorld world, Player sd)
    {
        if (sd.Map is not { Cells: { } cells } map) return;
        foreach (var wall in Table(world).Values)
        {
            if (wall.Map != map) continue;
            for (var i = 0; i < wall.Size; i++)
            {
                var (x1, y1) = NextXy(wall.X, wall.Y, wall.Dir, i);
                sd.Send(CellPacket(map, cells, x1, y1));
            }
        }
    }
}
