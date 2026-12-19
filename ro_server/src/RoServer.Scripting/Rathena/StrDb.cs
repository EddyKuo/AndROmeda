// Ported from rathena src/common/db.cpp (commit 1c33058), GPL-3.0:
//   112        HASH_SIZE
//   366-427    db_rotate_left, db_rotate_right
//   430-480    db_rebalance
//   492-620    db_rebalance_erase
//   714-747, 815-838  db_free_add / db_free_unlock (a removal during foreach is erased after it, in removal order)
//   917-921    db_string_cmp (strncmp with maxlen)
//   1031-1046  db_string_hash
//   1272-1330  dbit_obj_next (in-order: left tree, node, right tree)
//   1858-1950  db_obj_put (equal key: the data is replaced, the node stays)
//   2018-2063  db_obj_vforeach (pre-order: node, left, right)
//
// Only what ev_db and scriptlabel_db need: put, get, the two iteration orders and the removal npc_unload_ev does
// (ev_db->foreach(npc_unload_ev)). The order in which npc_event_doall runs OnInit (and npc_read_event_script builds
// the OnPCLoginEvent lists) is the hash/tree order of this structure, so it is reproduced exactly.
// Left out: the cache, statistics, a db_remove outside foreach (nothing calls one).
namespace RoServer.Scripting.Rathena;

/// <summary>A strdb (DB_STRING, case-sensitive) keyed by raw bytes.</summary>
public sealed class StrDb<T>(ushort maxLen)
{
    public const int HashSize = 256 + 27;

    private sealed class Node(byte[] key, T data)
    {
        public Node? Parent, Left, Right;
        public bool Red;
        public byte[] Key = key;
        public T Data = data;
    }

    private readonly Node?[] _ht = new Node?[HashSize];

    public int Count { get; private set; }

    /// <summary>db_string_hash.</summary>
    public static uint Hash(ReadOnlySpan<byte> k, ushort maxLen)
    {
        uint hash = 0;
        for (ushort i = 0; i < k.Length && k[i] != 0; ++i)
        {
            hash = unchecked((hash * 33 + k[i]) ^ (hash >> 24));
            if (i == maxLen) break;
        }
        return hash;
    }

    /// <summary>db_string_cmp: strncmp(key1, key2, maxlen).</summary>
    private int Cmp(byte[] a, byte[] b)
    {
        for (var i = 0; i < maxLen; i++)
        {
            int ca = i < a.Length ? a[i] : 0, cb = i < b.Length ? b[i] : 0;
            if (ca != cb) return ca - cb;
            if (ca == 0) return 0;
        }
        return 0;
    }

    public bool TryGet(byte[] key, out T value)
    {
        var node = _ht[Hash(key, maxLen) % HashSize];
        while (node is not null)
        {
            var c = Cmp(key, node.Key);
            if (c == 0) { value = node.Data; return true; }
            node = c < 0 ? node.Left : node.Right;
        }
        value = default!;
        return false;
    }

    /// <summary>db_obj_put: true when an entry with the same key was replaced.</summary>
    public bool Put(byte[] key, T data)
    {
        var hash = (int)(Hash(key, maxLen) % HashSize);
        Node? parent = null;
        var c = 0;
        for (var node = _ht[hash]; node is not null;)
        {
            c = Cmp(key, node.Key);
            if (c == 0)
            {
                // equal entry, replace
                node.Key = key;
                node.Data = data;
                return true;
            }
            parent = node;
            node = c < 0 ? node.Left : node.Right;
        }
        var n = new Node(key, data);
        Count++;
        if (c == 0)
        {
            // hash entry is empty
            n.Red = false;
            _ht[hash] = n;
        }
        else
        {
            n.Red = true;
            if (c < 0) parent!.Left = n; else parent!.Right = n;
            n.Parent = parent;
            if (parent.Red) Rebalance(n, ref _ht[hash]); // two consecutive RED nodes, must rebalance
        }
        return false;
    }

    private static void RotateLeft(Node node, ref Node? root)
    {
        var y = node.Right!;
        node.Right = y.Left;
        if (y.Left is not null) y.Left.Parent = node;
        y.Parent = node.Parent;
        if (node == root) root = y;
        else if (node == node.Parent!.Left) node.Parent.Left = y;
        else node.Parent.Right = y;
        y.Left = node;
        node.Parent = y;
    }

    private static void RotateRight(Node node, ref Node? root)
    {
        var y = node.Left!;
        node.Left = y.Right;
        if (y.Right is not null) y.Right.Parent = node;
        y.Parent = node.Parent;
        if (node == root) root = y;
        else if (node == node.Parent!.Right) node.Parent.Right = y;
        else node.Parent.Left = y;
        y.Right = node;
        node.Parent = y;
    }

    private static void Rebalance(Node node, ref Node? root)
    {
        node.Red = true;
        while (node != root && node.Parent!.Red)
        {
            var gp = node.Parent.Parent!;
            if (node.Parent == gp.Left)
            {
                var y = gp.Right;
                if (y is { Red: true })
                {
                    node.Parent.Red = false;
                    y.Red = false;
                    gp.Red = true;
                    node = gp;
                }
                else
                {
                    if (node == node.Parent.Right)
                    {
                        node = node.Parent;
                        RotateLeft(node, ref root);
                    }
                    node.Parent!.Red = false;
                    node.Parent.Parent!.Red = true;
                    RotateRight(node.Parent.Parent, ref root);
                }
            }
            else
            {
                var y = gp.Left;
                if (y is { Red: true })
                {
                    node.Parent.Red = false;
                    y.Red = false;
                    gp.Red = true;
                    node = gp;
                }
                else
                {
                    if (node == node.Parent.Left)
                    {
                        node = node.Parent;
                        RotateRight(node, ref root);
                    }
                    node.Parent!.Red = false;
                    node.Parent.Parent!.Red = true;
                    RotateLeft(node.Parent.Parent, ref root);
                }
            }
        }
        root!.Red = false; // the root can and should always be black
    }

    /// <summary>
    /// ev_db->foreach(func) where func calls db_remove for the entries it matches: they are erased after the walk, in
    /// the order the walk found them (db_free_add, then db_free_unlock -> db_rebalance_erase). Returns how many.
    /// </summary>
    public int RemoveWhere(Func<T, bool> match)
    {
        var found = new List<(Node Node, int Bucket)>();
        for (var i = 0; i < HashSize; i++)
            foreach (var n in PreOrder(_ht[i]))
                if (match(n.Data)) found.Add((n, i));
        foreach (var (n, i) in found) RebalanceErase(n, ref _ht[i]);
        Count -= found.Count;
        return found.Count;
    }

    private static IEnumerable<Node> PreOrder(Node? node)
    {
        var list = new List<Node>();
        while (node is not null)
        {
            list.Add(node);
            if (node.Left is not null) { node = node.Left; continue; }
            if (node.Right is not null) { node = node.Right; continue; }
            while (node is not null)
            {
                var parent = node.Parent;
                if (parent is { Right: not null } && parent.Left == node)
                {
                    node = parent.Right;
                    break;
                }
                node = parent;
            }
        }
        return list;
    }

    /// <summary>db_rebalance_erase: takes node out of the tree and restores the red-black properties.</summary>
    private static void RebalanceErase(Node node, ref Node? root)
    {
        var y = node;
        Node? x, xParent;
        // Select where to change the tree
        if (y.Left is null) x = y.Right; // no left
        else if (y.Right is null) x = y.Left; // no right
        else
        {
            // both exist, go to the leftmost node of the right sub-tree
            y = y.Right;
            while (y.Left is not null) y = y.Left;
            x = y.Right;
        }

        // Remove the node from the tree
        if (y != node)
        {
            // both child existed: put the left of 'node' in the left of 'y'
            node.Left!.Parent = y;
            y.Left = node.Left;
            if (y != node.Right)
            {
                // 'y' is not the direct child of 'node': put 'x' in the old position of 'y'
                xParent = y.Parent;
                if (x is not null) x.Parent = y.Parent;
                y.Parent!.Left = x;
                // put the right of 'node' in 'y'
                y.Right = node.Right;
                node.Right!.Parent = y;
            }
            else xParent = y; // 'y' is a direct child of 'node'
            // link 'y' and the parent of 'node'
            if (root == node) root = y;
            else if (node.Parent!.Left == node) node.Parent.Left = y;
            else node.Parent.Right = y;
            y.Parent = node.Parent;
            // switch colors
            (y.Red, node.Red) = (node.Red, y.Red);
            y = node;
        }
        else
        {
            // one child did not exist: put x in node's position
            xParent = y.Parent;
            if (x is not null) x.Parent = y.Parent;
            if (root == node) root = x;
            else if (node.Parent!.Left == node) node.Parent.Left = x;
            else node.Parent.Right = x;
        }

        // Restore the RED-BLACK properties
        if (y.Red) return;
        while (x != root && (x is null || !x.Red))
        {
            if (x == xParent!.Left)
            {
                var w = xParent.Right!;
                if (w.Red)
                {
                    w.Red = false;
                    xParent.Red = true;
                    RotateLeft(xParent, ref root);
                    w = xParent.Right!;
                }
                if ((w.Left is null || !w.Left.Red) && (w.Right is null || !w.Right.Red))
                {
                    w.Red = true;
                    x = xParent;
                    xParent = xParent.Parent;
                }
                else
                {
                    if (w.Right is null || !w.Right.Red)
                    {
                        if (w.Left is not null) w.Left.Red = false;
                        w.Red = true;
                        RotateRight(w, ref root);
                        w = xParent.Right!;
                    }
                    w.Red = xParent.Red;
                    xParent.Red = false;
                    if (w.Right is not null) w.Right.Red = false;
                    RotateLeft(xParent, ref root);
                    break;
                }
            }
            else
            {
                var w = xParent.Left!;
                if (w.Red)
                {
                    w.Red = false;
                    xParent.Red = true;
                    RotateRight(xParent, ref root);
                    w = xParent.Left!;
                }
                if ((w.Right is null || !w.Right.Red) && (w.Left is null || !w.Left.Red))
                {
                    w.Red = true;
                    x = xParent;
                    xParent = xParent.Parent;
                }
                else
                {
                    if (w.Left is null || !w.Left.Red)
                    {
                        if (w.Right is not null) w.Right.Red = false;
                        w.Red = true;
                        RotateLeft(w, ref root);
                        w = xParent.Left!;
                    }
                    w.Red = xParent.Red;
                    xParent.Red = false;
                    if (w.Left is not null) w.Left.Red = false;
                    RotateRight(xParent, ref root);
                    break;
                }
            }
        }
        if (x is not null) x.Red = false;
    }

    /// <summary>db_foreach order: buckets in order, each tree node, left, right.</summary>
    public IEnumerable<(byte[] Key, T Data)> ForEach()
    {
        var list = new List<(byte[], T)>();
        for (var i = 0; i < HashSize; i++)
        {
            var node = _ht[i];
            while (node is not null)
            {
                list.Add((node.Key, node.Data));
                if (node.Left is not null) { node = node.Left; continue; }
                if (node.Right is not null) { node = node.Right; continue; }
                while (node is not null)
                {
                    var parent = node.Parent;
                    if (parent is { Right: not null } && parent.Left == node)
                    {
                        node = parent.Right;
                        break;
                    }
                    node = parent;
                }
            }
        }
        return list;
    }

    /// <summary>db_iterator order (dbi_first/dbi_next): buckets in order, each tree in order.</summary>
    public IEnumerable<(byte[] Key, T Data)> InOrder()
    {
        var list = new List<(byte[], T)>();
        for (var i = 0; i < HashSize; i++) Walk(_ht[i]);
        return list;

        void Walk(Node? n)
        {
            if (n is null) return;
            Walk(n.Left);
            list.Add((n.Key, n.Data));
            Walk(n.Right);
        }
    }
}
