// "Maybe you meant:" after an unknown @command (battle_config feature.atcommand_suggestions, off by default).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/atcommand.cpp:11853-11925 atcommand_get_suggestions; src/config/core.hpp:18 MAX_SUGGESTIONS
//  - src/common/db.cpp:112 HASH_SIZE, 935-939 db_istring_cmp, 1057-1073 db_istring_hash, 1228-1330 dbit_obj_first /
//    dbit_obj_next: atcommand_db is a stridb (atcommand.cpp:12149), walked bucket by bucket, each bucket's tree in order
//    (in-order of a binary search tree is the comparator's order, whatever the balancing did)
//  - src/common/database.hpp:84-140 TypesafeYamlDatabase: atcommand_alias_db keeps its entries in a
//    std::unordered_map<std::string, ...>, so the alias part of the suggestions comes in that map's iteration order.
//
// The unordered_map order is the one of GCC's libstdc++ (std::hash<std::string> = _Hash_bytes with seed 0xc70f6907,
// _Prime_rehash_policy, nodes put at the front of their bucket, the rehash relinking of _M_rehash_aux). 推論: rAthena
// built on Linux with GCC, as the project's docker image does; the order was checked against g++ 13.3 (Ubuntu 24.04)
// with conf/atcommands.yml. MSVC builds walk the map in another order.
namespace RoServer.Core.Data;

public static class AtCommandSuggestions
{
    /// <summary>MAX_SUGGESTIONS (src/config/core.hpp:18).</summary>
    public const int MaxSuggestions = 10;
    /// <summary>ATCOMMAND_LENGTH (atcommand.hpp): the stridb's maxlen.</summary>
    private const int AtCommandLength = 50;
    /// <summary>HASH_SIZE (db.cpp:112).</summary>
    private const int HashSize = 256 + 27;

    private static readonly Lazy<IReadOnlyList<string>> DbOrder = new(() => [.. AtCommandNames.All
        .OrderBy(n => IStringHash(n) % HashSize)
        .ThenBy(n => n.ToLowerInvariant(), StringComparer.Ordinal)]);

    /// <summary>atcommand_db walked with db_iterator: the command names in that order.</summary>
    public static IReadOnlyList<string> AtCommandDbOrder => DbOrder.Value;

    /// <summary>
    /// atcommand_get_suggestions(sd, name, atcommand): the "Maybe you meant:" text (msg 205, a newline, then each
    /// suggestion followed by a space), or null when the feature is off or nothing matches. The caller sends it with
    /// clif_displaymessage, which splits it into lines. canUse is pc_can_use_command for a command name.
    /// </summary>
    public static string? Suggest(BattleConfig bc, PlayerGroupDb groups, string name, Func<string, bool> canUse, string maybeYouMeant)
    {
        if (bc.Get("feature.atcommand_suggestions", 0) == 0) return null;
        var suggestions = new List<string>(MaxSuggestions);
        var fullMatch = new List<string>(MaxSuggestions);
        // Build the matches (strstr is case-sensitive)
        foreach (var command in groups.PluginCommands.IsEmpty ? AtCommandDbOrder : DbOrderWith(groups.PluginCommands.Names))
        {
            var match = command.IndexOf(name, StringComparison.Ordinal);
            var usable = canUse(command);
            if (suggestions.Count < MaxSuggestions && match == 0 && usable) suggestions.Add(command);
            if (fullMatch.Count < MaxSuggestions && match > 0 && usable) fullMatch.Add(command);
        }
        foreach (var (command, aliases) in AliasDbOrder(groups.AliasEntries))
        {
            if (!canUse(command)) continue; // pc_can_use_command(sd, info->command->command, type)
            foreach (var alias in aliases)
            {
                var match = alias.IndexOf(name, StringComparison.Ordinal);
                if (suggestions.Count < MaxSuggestions && match == 0) suggestions.Add(alias);
                if (fullMatch.Count < MaxSuggestions && match > 0) fullMatch.Add(alias);
            }
        }
        if (suggestions.Count + fullMatch.Count == 0) return null;
        // Merge full match and prefix match results
        suggestions.AddRange(fullMatch.Take(MaxSuggestions - suggestions.Count));
        var buffer = new System.Text.StringBuilder(maybeYouMeant).Append('\n'); // msg 205 "Maybe you meant:"
        foreach (var s in suggestions) buffer.Append(s).Append(' ');
        return buffer.ToString();
    }

    /// <summary>
    /// atcommand_db with plugin commands added (as src/custom/atcommand_def.inc adds commands in rAthena): the same walk,
    /// bucket by bucket and in name order inside a bucket. Written for ro_server.
    /// </summary>
    private static IReadOnlyList<string> DbOrderWith(IEnumerable<string> plugin) => [.. AtCommandNames.All.Concat(plugin)
        .OrderBy(n => IStringHash(n) % HashSize)
        .ThenBy(n => n.ToLowerInvariant(), StringComparer.Ordinal)];

    /// <summary>db_istring_hash (db.cpp:1057-1073).</summary>
    public static uint IStringHash(string key)
    {
        uint hash = 0;
        for (var i = 0; i < key.Length && key[i] != 0; i++)
        {
            var c = key[i] is >= 'A' and <= 'Z' ? (char)(key[i] + 32) : key[i]; // TOLOWER
            hash = unchecked((hash * 33 + (byte)c) ^ (hash >> 24));
            if (i == AtCommandLength) break;
        }
        return hash;
    }

    // ------------------------------------------------------------------ libstdc++ std::unordered_map<std::string, T>

    /// <summary>The alias entries in the order the alias db's unordered_map gives them.</summary>
    public static IEnumerable<(string Command, IReadOnlyCollection<string> Aliases)> AliasDbOrder(
        IReadOnlyList<(string Command, IReadOnlyCollection<string> Aliases)> entries)
    {
        var byKey = new Dictionary<string, (string, IReadOnlyCollection<string>)>(StringComparer.Ordinal);
        foreach (var e in entries) byKey.TryAdd(e.Command, e);
        foreach (var key in UnorderedMapOrder(entries.Select(e => e.Command))) yield return byKey[key];
    }

    private sealed class Node<TKey>(TKey key, ulong hash)
    {
        public readonly TKey Key = key;
        public readonly ulong Hash = hash;
        public Node<TKey>? Next;
    }

    /// <summary>
    /// The keys of a libstdc++ std::unordered_map&lt;std::string, T&gt; filled with operator[] in this order, in its iteration
    /// order (a repeated key keeps its first place).
    /// </summary>
    public static List<string> UnorderedMapOrder(IEnumerable<string> keys) =>
        UnorderedMapOrder(keys, key => HashBytes(System.Text.Encoding.Latin1.GetBytes(key)), StringComparer.Ordinal);

    /// <summary>
    /// The same for integer keys: std::hash of an integral type is the value itself. rAthena's TypesafeYamlDatabase keeps
    /// its entries this way (database.hpp:86, 122 data[key] = ptr), e.g. mob_db, which mobdb_searchname walks (live batch 27).
    /// </summary>
    public static List<int> UnorderedMapOrder(IEnumerable<int> keys) => UnorderedMapOrder(keys, key => (ulong)(uint)key, EqualityComparer<int>.Default);

    private static List<TKey> UnorderedMapOrder<TKey>(IEnumerable<TKey> keys, Func<TKey, ulong> hashOf, IEqualityComparer<TKey> comparer)
    {
        var beforeBegin = new Node<TKey>(default!, 0);
        Node<TKey>?[] buckets = [null];
        ulong bucketCount = 1, elementCount = 0, nextResize = 0;
        var seen = new HashSet<TKey>(comparer);
        foreach (var key in keys)
        {
            if (!seen.Add(key)) continue; // operator[] finds it
            var node = new Node<TKey>(key, hashOf(key));
            // _M_insert_unique_node: _M_need_rehash, then _M_insert_bucket_begin
            if (NeedRehash(bucketCount, elementCount, 1, ref nextResize) is { } n)
            {
                buckets = Rehash(beforeBegin, n);
                bucketCount = n;
            }
            var bkt = node.Hash % bucketCount;
            if (buckets[bkt] is { } before)
            {
                node.Next = before.Next;
                before.Next = node;
            }
            else
            {
                node.Next = beforeBegin.Next;
                beforeBegin.Next = node;
                if (node.Next is { } former) buckets[former.Hash % bucketCount] = node;
                buckets[bkt] = beforeBegin;
            }
            elementCount++;
        }
        var order = new List<TKey>();
        for (var p = beforeBegin.Next; p is not null; p = p.Next) order.Add(p.Key);
        return order;
    }

    /// <summary>_Hashtable::_M_rehash_aux (unique keys): relink every node into the new buckets.</summary>
    private static Node<TKey>?[] Rehash<TKey>(Node<TKey> beforeBegin, ulong n)
    {
        var newBuckets = new Node<TKey>?[n];
        var p = beforeBegin.Next;
        beforeBegin.Next = null;
        ulong bbeginBkt = 0;
        while (p is not null)
        {
            var next = p.Next;
            var bkt = p.Hash % n;
            if (newBuckets[bkt] is null)
            {
                p.Next = beforeBegin.Next;
                beforeBegin.Next = p;
                newBuckets[bkt] = beforeBegin;
                if (p.Next is not null) newBuckets[bbeginBkt] = p;
                bbeginBkt = bkt;
            }
            else
            {
                p.Next = newBuckets[bkt]!.Next;
                newBuckets[bkt]!.Next = p;
            }
            p = next;
        }
        return newBuckets;
    }

    /// <summary>_Prime_rehash_policy::_M_need_rehash with max_load_factor 1: the new bucket count, or null.</summary>
    private static ulong? NeedRehash(ulong nBkt, ulong nElt, ulong nIns, ref ulong nextResize)
    {
        if (nElt + nIns <= nextResize) return null;
        double minBkts = Math.Max(nElt + nIns, nextResize != 0 ? 0UL : 11UL);
        if (minBkts >= nBkt) return NextBkt(Math.Max((ulong)Math.Floor(minBkts) + 1, nBkt * 2), ref nextResize);
        nextResize = (ulong)Math.Floor((double)nBkt);
        return null;
    }

    private static readonly byte[] FastBkt = [2, 2, 2, 3, 5, 5, 7, 7, 11, 11, 11, 11, 13, 13];

    /// <summary>__prime_list from index 6 (libstdc++ hashtable-aux.cc), as far as g++ 13.3's _M_next_bkt gives it below 5000.</summary>
    private static readonly ulong[] Primes =
    [
        17, 19, 23, 29, 31, 37, 41, 43, 47, 53, 59, 61, 67, 71, 73, 79, 83, 89, 97, 103, 109, 113, 127, 137, 139, 149, 157,
        167, 179, 193, 199, 211, 227, 241, 257, 277, 293, 313, 337, 359, 383, 409, 439, 467, 503, 541, 577, 619, 661, 709,
        761, 823, 887, 953, 1031, 1109, 1193, 1289, 1381, 1493, 1613, 1741, 1879, 2029, 2179, 2357, 2549, 2753, 2971, 3209,
        3469, 3739, 4027, 4349, 4703, 5087,
    ];

    /// <summary>_Prime_rehash_policy::_M_next_bkt.</summary>
    private static ulong NextBkt(ulong n, ref ulong nextResize)
    {
        if (n < (ulong)FastBkt.Length)
        {
            if (n == 0) return 1;
            nextResize = FastBkt[n];
            return FastBkt[n];
        }
        foreach (var p in Primes)
        {
            if (p < n) continue;
            nextResize = p;
            return p;
        }
        // past the table (more than ~5000 alias entries): the next odd number with no smaller factor (推論: a prime of the
        // real list may be larger)
        for (var c = n | 1; ; c += 2)
        {
            var prime = true;
            for (ulong d = 3; d * d <= c; d += 2) if (c % d == 0) { prime = false; break; }
            if (!prime) continue;
            nextResize = c;
            return c;
        }
    }

    /// <summary>std::_Hash_bytes (libstdc++ hash_bytes.cc, 64-bit size_t) with std::hash&lt;std::string&gt;'s seed.</summary>
    public static ulong HashBytes(ReadOnlySpan<byte> buf, ulong seed = 0xc70f6907UL)
    {
        const ulong mul = (0xc6a4a793UL << 32) + 0x5bd1e995UL;
        var len = (ulong)buf.Length;
        var lenAligned = buf.Length & ~7;
        var hash = unchecked(seed ^ (len * mul));
        for (var p = 0; p < lenAligned; p += 8)
        {
            var data = unchecked(ShiftMix(System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(buf.Slice(p, 8)) * mul) * mul);
            hash ^= data;
            hash = unchecked(hash * mul);
        }
        if ((len & 7) != 0)
        {
            ulong data = 0; // load_bytes: the last bytes, little-endian
            for (var n = buf.Length - 1; n >= lenAligned; n--) data = (data << 8) + buf[n];
            hash ^= data;
            hash = unchecked(hash * mul);
        }
        hash = unchecked(ShiftMix(hash) * mul);
        return ShiftMix(hash);

        static ulong ShiftMix(ulong v) => v ^ (v >> 47);
    }
}
