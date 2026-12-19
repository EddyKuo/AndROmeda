// Ported from rAthena: upstream/rathena/src/map/path.cpp path_search (A* part,
// lines 269-433) and the BHEAP_* macros it uses (upstream/rathena/src/common/db.hpp:1508-1653),
// at commit 1c3305835. GPL-3.0, as rAthena. Kept step for step, including the
// 32x32 node table whose index collisions make some long paths fail, because
// the client runs the same search and the server must agree with it.
using RoServer.Core.Data;

namespace RoServer.Core.World;

/// <summary>rAthena directions (upstream/rathena/src/common/mmo.hpp enum directions).</summary>
public enum Dir : byte { North = 0, NorthWest = 1, West = 2, SouthWest = 3, South = 4, SouthEast = 5, East = 6, NorthEast = 7, Center = 8 }

public static class PathSearchPort
{
    public const int MoveCost = 10;          // path.hpp:11
    public const int MoveDiagonalCost = 14;  // path.hpp:12
    public const int MaxWalkPath = 32;       // path.hpp:14

    public static readonly int[] DirX = [0, -1, -1, -1, 0, 1, 1, 1];
    public static readonly int[] DirY = [1, 1, 0, -1, -1, -1, 0, 1];

    private static readonly Dir[,] WalkChoices =
    {
        { Dir.NorthWest, Dir.North, Dir.NorthEast },
        { Dir.West, Dir.Center, Dir.East },
        { Dir.SouthWest, Dir.South, Dir.SouthEast },
    };

    public static bool IsDiagonal(Dir d) => ((int)d & 1) == 1;

    private sealed class Node
    {
        public Node? Parent;
        public short X, Y, GCost, FCost;
        public bool Closed;
        public bool Used;
    }

    private static int CalcIndex(int x, int y) => (x + y * MaxWalkPath) & (MaxWalkPath * MaxWalkPath - 1);
    private static int Heuristic(int x0, int y0, int x1, int y1) => MoveCost * (Math.Abs(x1 - x0) + Math.Abs(y1 - y0));
    private static int Cmp(Node a, Node b) => a.FCost - b.FCost;

    /// <summary>
    /// Path from (x0,y0) to (x1,y1) as directions, or null. easy=true is rAthena's flag&amp;1
    /// (straight/diagonal line only). blocked(x, y) is the cell check (CELL_CHKNOPASS for walking).
    /// </summary>
    public static List<Dir>? Search(MapCells map, int x0, int y0, int x1, int y1, bool easy = false, Func<int, int, bool>? blocked = null)
    {
        blocked ??= (x, y) => !map.Walkable(x, y);
        if (x0 < 0 || x0 >= map.Width || y0 < 0 || y0 >= map.Height) return null;
        if (x1 < 0 || x1 >= map.Width || y1 < 0 || y1 >= map.Height || blocked(x1, y1)) return null;

        if (easy)
        {
            var dx = Math.Sign(x1 - x0);
            var dy = Math.Sign(y1 - y0);
            int x = x0, y = y0;
            var path = new List<Dir>();
            while (path.Count < MaxWalkPath)
            {
                path.Add(WalkChoices[-dy + 1, dx + 1]);
                x += dx;
                y += dy;
                if (x == x1) dx = 0;
                if (y == y1) dy = 0;
                if (dx == 0 && dy == 0) break;
                if (blocked(x, y)) break;
            }
            return x == x1 && y == y1 ? path : null;
        }

        var tp = new Node[MaxWalkPath * MaxWalkPath];
        for (var k = 0; k < tp.Length; k++) tp[k] = new Node();
        var heap = new List<Node>();
        var xs = map.Width - 1;
        var ys = map.Height - 1;

        var start = tp[CalcIndex(x0, y0)];
        start.X = (short)x0; start.Y = (short)y0; start.GCost = 0;
        start.FCost = (short)Heuristic(x0, y0, x1, y1);
        start.Used = true;
        Push(heap, start);

        Node current;
        for (;;)
        {
            var e = 0;
            var allowed = 0;
            if (heap.Count == 0) return null;
            current = heap[0];
            Pop(heap);
            int x = current.X, y = current.Y, g = current.GCost;
            current.Closed = true;
            if (x == x1 && y == y1) break;

            const int north = 1, west = 2, south = 4, east = 8;
            if (y < ys && !blocked(x, y + 1)) allowed |= north;
            if (y > 0 && !blocked(x, y - 1)) allowed |= south;
            if (x < xs && !blocked(x + 1, y)) allowed |= east;
            if (x > 0 && !blocked(x - 1, y)) allowed |= west;
            bool Chk(int d) => (allowed & d) == d;

            if (Chk(south | east) && !blocked(x + 1, y - 1)) e += Add(heap, tp, x + 1, y - 1, g + MoveDiagonalCost, current, Heuristic(x + 1, y - 1, x1, y1));
            if (Chk(east)) e += Add(heap, tp, x + 1, y, g + MoveCost, current, Heuristic(x + 1, y, x1, y1));
            if (Chk(north | east) && !blocked(x + 1, y + 1)) e += Add(heap, tp, x + 1, y + 1, g + MoveDiagonalCost, current, Heuristic(x + 1, y + 1, x1, y1));
            if (Chk(north)) e += Add(heap, tp, x, y + 1, g + MoveCost, current, Heuristic(x, y + 1, x1, y1));
            if (Chk(north | west) && !blocked(x - 1, y + 1)) e += Add(heap, tp, x - 1, y + 1, g + MoveDiagonalCost, current, Heuristic(x - 1, y + 1, x1, y1));
            if (Chk(west)) e += Add(heap, tp, x - 1, y, g + MoveCost, current, Heuristic(x - 1, y, x1, y1));
            if (Chk(south | west) && !blocked(x - 1, y - 1)) e += Add(heap, tp, x - 1, y - 1, g + MoveDiagonalCost, current, Heuristic(x - 1, y - 1, x1, y1));
            if (Chk(south)) e += Add(heap, tp, x, y - 1, g + MoveCost, current, Heuristic(x, y - 1, x1, y1));
            if (e != 0) return null;
        }

        var len = 0;
        for (var it = current; it.Parent is not null; it = it.Parent) len++;
        if (len > MaxWalkPath) return null;
        var result = new Dir[len];
        var j = len - 1;
        for (var it = current; j >= 0; it = it.Parent!, j--)
            result[j] = WalkChoices[-(it.Y - it.Parent!.Y) + 1, it.X - it.Parent.X + 1];
        return [.. result];
    }

    private static int Add(List<Node> heap, Node[] tp, int x, int y, int g, Node parent, int h)
    {
        var n = tp[CalcIndex(x, y)];
        if (n.Used && n.X == x && n.Y == y)
        {
            if (g < n.GCost)
            {
                n.GCost = (short)g;
                n.Parent = parent;
                n.FCost = (short)(g + h);
                if (n.Closed) Push(heap, n);
                else if (Update(heap, n)) return 1;
                n.Closed = false;
            }
            return 0;
        }
        // rAthena: `if (tp[i].x || tp[i].y) return 1;` - an occupied slot (not (0,0)) is an error.
        if (n.Used && (n.X != 0 || n.Y != 0)) return 1;
        n.X = (short)x; n.Y = (short)y; n.GCost = (short)g; n.Parent = parent; n.FCost = (short)(g + h);
        n.Closed = false; n.Used = true;
        Push(heap, n);
        return 0;
    }

    // BHEAP_PUSH2: append, then sift towards the root while the parent is strictly greater.
    private static void Push(List<Node> heap, Node n)
    {
        heap.Add(n);
        SiftDown(heap, 0, heap.Count - 1);
    }

    // BHEAP_POP2: move the last element to the root and run BHEAP_SIFTUP from 0.
    private static void Pop(List<Node> heap)
    {
        var last = heap[^1];
        heap.RemoveAt(heap.Count - 1);
        if (heap.Count == 0) return;
        heap[0] = last;
        SiftUp(heap, 0);
    }

    private static bool Update(List<Node> heap, Node n)
    {
        var i = heap.IndexOf(n);
        if (i < 0) return true;
        SiftDown(heap, 0, i);
        SiftUp(heap, i);
        return false;
    }

    private static void SiftDown(List<Node> heap, int startIdx, int idx)
    {
        var i = idx;
        while (i > startIdx)
        {
            var parent = (i - 1) / 2;
            if (Cmp(heap[parent], heap[i]) <= 0) break;
            (heap[parent], heap[i]) = (heap[i], heap[parent]);
            i = parent;
        }
    }

    // BHEAP_SIFTUP: walk the hole down to a leaf always taking the smaller child (left on ties),
    // then sift back up from there.
    private static void SiftUp(List<Node> heap, int idx)
    {
        var i = idx;
        var l = i * 2 + 1;
        while (l < heap.Count)
        {
            var r = i * 2 + 2;
            if (r >= heap.Count || Cmp(heap[l], heap[r]) < 0)
            {
                (heap[i], heap[l]) = (heap[l], heap[i]);
                i = l;
            }
            else
            {
                (heap[i], heap[r]) = (heap[r], heap[i]);
                i = r;
            }
            l = i * 2 + 1;
        }
        SiftDown(heap, idx, i);
    }
}
