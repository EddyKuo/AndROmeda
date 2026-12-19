// rathena's map blocks: every unit of a map sits in the list of the BLOCK_SIZE x BLOCK_SIZE block under it, monsters
// in a list of their own (map_data.block / block_mob). The area searches walk the blocks row by row and each block's
// list from its head, and a unit that goes into a block goes in at the head, so the order units are found in, and so
// the order of packets and of target choices, is rathena's. This is also the grid the searches use instead of a scan
// of every unit of the map.
// Skill units (BL_SKILL, Skills/SkillUnitBlocks.cs) are in the non-monster blocks too, but only the searches that ask for
// them (skills: true; a player's BL_ALL walk) return them. Every search collects into the map's bl_list first.
// Ported from rathena src/map/map.cpp (commit 1c33058), GPL-3.0:
//   120 BLOCK_SIZE; 125-127 bl_list / bl_list_count; 407-458 map_addblock (head insert, BL_MOB into block_mob); 464-506 map_delblock;
//   518-560 map_moveblock (delblock + addblock only when the block changes);
//   719-791 map_foreachinrangeV and 837-911 map_foreachinareaV (all non-monster blocks first, then the monster blocks,
//     by = y0/BLOCK_SIZE .. y1/BLOCK_SIZE outer, bx inner, the units collected into bl_list before any is processed);
//   1077-1199 map_foreachinmovearea (one walk over the blocks, each block's normal list then its monster list);
//   1601-1636 map_foreachinmap (every block of the map, non-monsters first).
// Differences on purpose: an NPC that is disabled stays in its block like rathena's but is not Listed, so the searches
// leave it out as before (it is not in Units either); a unit off its map's bounds while its X and Y are set one after
// the other is filed under the nearest block until both are set.
using RoServer.Core.Units;

namespace RoServer.Core.World;

public sealed partial class MapInstance
{
    private int _bxs, _bys;
    private Unit?[] _block = [], _blockMob = [];

    private void InitBlocks()
    {
        _bxs = (Cells.Width + Unit.BlockSize - 1) / Unit.BlockSize; // map.cpp:4002-4003 (map_readallmaps: bxs, bys)
        _bys = (Cells.Height + Unit.BlockSize - 1) / Unit.BlockSize;
        _block = new Unit?[_bxs * _bys];
        _blockMob = new Unit?[_bxs * _bys];
    }

    private int BlockOf(int x, int y)
    {
        var bx = Math.Clamp(x / Unit.BlockSize, 0, _bxs - 1);
        var by = Math.Clamp(y / Unit.BlockSize, 0, _bys - 1);
        return bx + by * _bxs;
    }

    /// <summary>map_addblock: the unit goes in at the head of its block's list.</summary>
    internal void AddBlock(Unit u)
    {
        if (u.BlockMap == this) return;
        u.BlockMap?.DelBlock(u);
        var list = u is Mob ? _blockMob : _block;
        var pos = BlockOf(u.X, u.Y);
        u.BlockIndex = pos;
        u.BlockPrev = null;
        u.BlockNext = list[pos];
        if (u.BlockNext is { } n) n.BlockPrev = u;
        list[pos] = u;
        u.BlockMap = this;
    }

    /// <summary>map_delblock.</summary>
    internal void DelBlock(Unit u)
    {
        if (u.BlockMap != this) return;
        var list = u is Mob ? _blockMob : _block;
        if (u.BlockNext is { } n) n.BlockPrev = u.BlockPrev;
        if (u.BlockPrev is { } p) p.BlockNext = u.BlockNext;
        else list[u.BlockIndex] = u.BlockNext;
        u.BlockNext = u.BlockPrev = null;
        u.BlockMap = null;
    }

    /// <summary>map_moveblock's list part: called by Unit.X / Y. Another block: off the old list, onto the new one's head.</summary>
    internal void UnitMoved(Unit u)
    {
        if (BlockOf(u.X, u.Y) == u.BlockIndex) return;
        DelBlock(u);
        AddBlock(u);
    }

    // bl_list / bl_list_count (map.cpp:125-127): every search collects into this one buffer of the map (one actor, one
    // thread, like rathena's single static array) from bl_list_count on, runs over what it collected, then sets the count
    // back (map.cpp:724, 781-788). A search made while another one is still going through its part (a callback that
    // searches again) collects above it, so the outer part stays as it was.
    private Unit?[] _blList = new Unit?[256];
    private int _blCount;

    private void BlPush(Unit u)
    {
        if (_blCount == _blList.Length) Array.Resize(ref _blList, _blList.Length * 2);
        _blList[_blCount++] = u;
    }

    /// <summary>bl_list_count = blockcount: the part from start goes (cleared, so it holds no unit alive).</summary>
    private void BlRelease(int start)
    {
        Array.Clear(_blList, start, _blCount - start);
        _blCount = start;
    }

    /// <summary>The part of bl_list from start, as a list of its own, then released.</summary>
    private List<Unit> BlToList(int start)
    {
        var into = new List<Unit>(_blCount - start);
        for (var i = start; i < _blCount; i++) into.Add(_blList[i]!);
        BlRelease(start);
        return into;
    }

    /// <summary>
    /// One search's part of bl_list: collected when made, gone back to the map when the foreach over it ends. A ref struct,
    /// so it only lives in the foreach of the method that made it (no LINQ, no field): nested searches end first, which
    /// keeps bl_list_count's stack order. Units taken off the map meanwhile are still listed (callers check like before).
    /// </summary>
    public ref struct BlUnits
    {
        private readonly MapInstance _map;
        private readonly int _start, _end;
        private int _i;

        internal BlUnits(MapInstance map, int start)
        {
            _map = map;
            _start = start;
            _end = map._blCount;
            _i = start - 1;
        }

        public readonly int Count => _end - _start;
        public readonly BlUnits GetEnumerator() => this;
        public readonly Unit Current => _map._blList[_i]!;
        public bool MoveNext() => ++_i < _end;
        public readonly void Dispose() => _map.BlRelease(_start);
    }

    /// <summary>
    /// map_foreachinareaV / map_foreachinallarea collection (map.cpp:868-894): the listed units in [x0, x1] x [y0, y1]
    /// (clipped to the map), non-monsters first, then monsters, each pass block row by block row. skills adds the skill
    /// units (BL_SKILL), which sit in the non-monster blocks among the players and NPCs.
    /// </summary>
    public List<Unit> UnitsInArea(int x0, int y0, int x1, int y1, bool others = true, bool mobs = true, bool skills = false)
    {
        Actor.CheckAccess();
        var start = _blCount;
        CollectArea(x0, y0, x1, y1, others, mobs, skills);
        return BlToList(start);
    }

    /// <summary>map_foreachinrange / map_foreachinallrange: the square of range cells around (x, y) (no CIRCULAR_AREA).</summary>
    public List<Unit> UnitsInRange(int x, int y, int range, bool others = true, bool mobs = true, bool skills = false) =>
        UnitsInArea(x - range, y - range, x + range, y + range, others, mobs, skills);

    /// <summary>UnitsInArea into bl_list, for a foreach that ends before the caller's next search does.</summary>
    internal BlUnits ForArea(int x0, int y0, int x1, int y1, bool others = true, bool mobs = true, bool skills = false)
    {
        Actor.CheckAccess();
        var start = _blCount;
        CollectArea(x0, y0, x1, y1, others, mobs, skills);
        return new BlUnits(this, start);
    }

    /// <summary>UnitsInRange into bl_list.</summary>
    internal BlUnits ForRange(int x, int y, int range, bool others = true, bool mobs = true, bool skills = false) =>
        ForArea(x - range, y - range, x + range, y + range, others, mobs, skills);

    /// <summary>Units (map_foreachinmap) into bl_list.</summary>
    internal BlUnits ForMap(bool others = true, bool mobs = true)
    {
        Actor.CheckAccess();
        var start = _blCount;
        if (_units.Count != 0)
        {
            if (others) CollectAll(_block);
            if (mobs) CollectAll(_blockMob);
        }
        return new BlUnits(this, start);
    }

    private void CollectArea(int x0, int y0, int x1, int y1, bool others, bool mobs, bool skills)
    {
        if (x0 > x1) (x0, x1) = (x1, x0);
        if (y0 > y1) (y0, y1) = (y1, y0);
        x0 = Math.Max(x0, 0);
        y0 = Math.Max(y0, 0);
        x1 = Math.Min(x1, Cells.Width - 1);
        y1 = Math.Min(y1, Cells.Height - 1);
        if (x0 > x1 || y0 > y1) return;
        if (others || skills) CollectPass(_block, x0, y0, x1, y1, others, skills);
        if (mobs) CollectPass(_blockMob, x0, y0, x1, y1, true, false);
    }

    private void CollectPass(Unit?[] list, int x0, int y0, int x1, int y1, bool listed, bool skills)
    {
        for (var by = y0 / Unit.BlockSize; by <= y1 / Unit.BlockSize; by++)
            for (var bx = x0 / Unit.BlockSize; bx <= x1 / Unit.BlockSize; bx++)
                for (var u = list[bx + by * _bxs]; u is not null; u = u.BlockNext)
                    if ((u.Listed ? listed : skills && u is Skills.SkillUnitBl) && u.X >= x0 && u.X <= x1 && u.Y >= y0 && u.Y <= y1)
                        BlPush(u);
    }

    /// <summary>The first player on the map (Players' order) with this char id, without a copy of the list.</summary>
    internal Player? PlayerByChar(int charId)
    {
        Actor.CheckAccess();
        if (_units.Count == 0) return null;
        foreach (var head in _block)
            for (var u = head; u is not null; u = u.BlockNext)
                if (u.Listed && u is Player p && p.CharId == charId) return p;
        return null;
    }

    /// <summary>
    /// map_foreachinmap (map.cpp:1601-1636): every listed unit, non-monsters first, block by block. Straight into the list
    /// (sized to the map's units) rather than through bl_list: the result is a copy anyway, and going through bl_list
    /// wrote every unit of the map twice and cleared the buffer after. perf3 measured that on the hard AI tick.
    /// </summary>
    private List<Unit> CollectMap(bool others, bool mobs)
    {
        var into = new List<Unit>(_units.Count);
        if (_units.Count == 0) return into;
        if (others) CollectAllInto(into, _block);
        if (mobs) CollectAllInto(into, _blockMob);
        return into;
    }

    private static void CollectAllInto(List<Unit> into, Unit?[] list)
    {
        foreach (var head in list)
            for (var u = head; u is not null; u = u.BlockNext)
                if (u.Listed) into.Add(u);
    }

    private void CollectAll(Unit?[] list)
    {
        foreach (var head in list)
            for (var u = head; u is not null; u = u.BlockNext)
                if (u.Listed) BlPush(u);
    }

    /// <summary>
    /// map_foreachinmovearea (map.cpp:1077-1199): the units that leave (dx, dy from the old cell) or come into (-dx, -dy
    /// from the new cell) the AREA_SIZE square of center as it moves. One walk over the blocks, a block's non-monster list
    /// then its monster list; players only unless all (unit_walktoxy_timer's sd ? BL_ALL : BL_PC, unit.cpp:621, 631).
    /// BL_ALL takes the skill units too, in the non-monster list among the others.
    /// </summary>
    private BlUnits MoveArea(Unit center, int cx, int cy, int range, int dx, int dy, bool all)
    {
        var start = _blCount;
        if (range == 0 || (dx == 0 && dy == 0)) return new BlUnits(this, start);
        int x0 = cx - range, x1 = cx + range, y0 = cy - range, y1 = cy + range;
        var line = dx == 0 || dy == 0;
        if (line)
        {
            if (dx == 0)
            {
                if (dy < 0) y0 = y1 + dy + 1; // Moving south
                else y1 = y0 + dy - 1; // North
            }
            else if (dx < 0) x0 = x1 + dx + 1; // West
            else x1 = x0 + dx - 1; // East
        }
        x0 = Math.Max(x0, 0);
        y0 = Math.Max(y0, 0);
        x1 = Math.Min(x1, Cells.Width - 1);
        y1 = Math.Min(y1, Cells.Height - 1);
        if (x0 > x1 || y0 > y1) return new BlUnits(this, start);
        for (var by = y0 / Unit.BlockSize; by <= y1 / Unit.BlockSize; by++)
            for (var bx = x0 / Unit.BlockSize; bx <= x1 / Unit.BlockSize; bx++)
            {
                var pos = bx + by * _bxs;
                for (var u = _block[pos]; u is not null; u = u.BlockNext)
                    if ((u.Listed ? all || u is Player : all && u is Skills.SkillUnitBl) && u != center && Take(u)) BlPush(u);
                if (all)
                    for (var u = _blockMob[pos]; u is not null; u = u.BlockNext)
                        if (u.Listed && u != center && Take(u)) BlPush(u);
            }
        return new BlUnits(this, start);

        bool Take(Unit u)
        {
            if (u.X < x0 || u.X > x1 || u.Y < y0 || u.Y > y1) return false;
            return line || (dx > 0 && u.X < x0 + dx) || (dx < 0 && u.X > x1 + dx) || (dy > 0 && u.Y < y0 + dy) || (dy < 0 && u.Y > y1 + dy);
        }
    }
}
