// Ported from rathena src/map/script.hpp:270-273 (struct reg_db), 348-352 (struct
// script_array) and src/map/script.cpp:2889-3125 (script_array_ensure_zero,
// script_array_size, script_array_highest_key, script_array_delete,
// script_array_remove_member, script_array_add_member, script_array_update)
// (commit 1c33058), GPL-3.0.
//
// A RegDb is one variable store: the vars of a scope (keyed by the 64-bit uid =
// string id | index << 32) and the list of used indexes per array. rAthena keeps
// numbers and strings in one map and tells them apart by the '$' postfix of the
// name; here they are two maps. Values that are 0 or "" are removed, as in rAthena.
//
// Thread safety (ro_server): server ($), NPC (.) and instance (') variables are reached from
// scripts running on several map actors at once, so every public member takes the store's lock
// for the time of one read or write. Nothing inside the lock calls out (no Game API call), so it
// cannot deadlock with the map actors. A sequence of calls (a whole array copy) is not atomic,
// which rAthena's single thread never had to care about. Version counts changes so the saver
// can skip stores that did not change (rathena's dirty flags of char_reg/mapreg).
namespace RoServer.Scripting.Rathena;

public sealed class RegDb
{
    private readonly Lock _gate = new();
    private Dictionary<long, long> Nums { get; } = [];
    private Dictionary<long, byte[]> Strs { get; } = [];
    /// <summary>script_array: string id -> the indexes in use (in insertion order).</summary>
    private Dictionary<int, List<uint>> Arrays { get; } = [];

    /// <summary>Increases on every change.</summary>
    public long Version { get; private set; }

    /// <summary>Every variable: (uid, number or null, string or null). A copy, taken under the lock.</summary>
    public List<(long Uid, long? Num, byte[]? Str)> Entries()
    {
        lock (_gate)
        {
            var list = new List<(long, long?, byte[]?)>(Nums.Count + Strs.Count);
            foreach (var (k, v) in Nums) list.Add((k, v, null));
            foreach (var (k, v) in Strs) list.Add((k, null, v));
            return list;
        }
    }

    public static long Uid(int id, uint index) => (long)(((ulong)(uint)id) | ((ulong)index << 32));
    public static int VarId(long uid) => (int)(uid & 0xffffffff);
    public static uint VarIndex(long uid) => (uint)((ulong)uid >> 32);

    public long GetNum(long uid) { lock (_gate) return Nums.GetValueOrDefault(uid); }
    public byte[]? GetStr(long uid) { lock (_gate) return Strs.GetValueOrDefault(uid); }

    public void SetNum(long uid, long value)
    {
        lock (_gate) SetNumLocked(uid, value);
    }

    private void SetNumLocked(long uid, long value)
    {
        Version++;
        if (value != 0)
        {
            Nums[uid] = value;
            if (VarIndex(uid) != 0) UpdateLocked(uid, false);
        }
        else
        {
            Nums.Remove(uid);
            if (VarIndex(uid) != 0) UpdateLocked(uid, true);
        }
    }

    public void SetStr(long uid, ReadOnlySpan<byte> value)
    {
        lock (_gate) SetStrLocked(uid, value);
    }

    private void SetStrLocked(long uid, ReadOnlySpan<byte> value)
    {
        Version++;
        if (value.Length > 0)
        {
            Strs[uid] = value.ToArray();
            if (VarIndex(uid) != 0) UpdateLocked(uid, false);
        }
        else
        {
            Strs.Remove(uid);
            if (VarIndex(uid) != 0) UpdateLocked(uid, true);
        }
    }

    /// <summary>script_array_update: records that a member was set or emptied.</summary>
    public void Update(long uid, bool empty)
    {
        lock (_gate) UpdateLocked(uid, empty);
    }

    private void UpdateLocked(long uid, bool empty)
    {
        var id = VarId(uid);
        var index = VarIndex(uid);
        if (Arrays.TryGetValue(id, out var sa))
        {
            var i = sa.IndexOf(index);
            if (i >= 0)
            {
                if (empty) RemoveMember(id, sa, i);
            }
            else if (!empty) sa.Add(index); // new entry
        }
        else if (!empty) Arrays[id] = [index]; // we only move to create if not empty
    }

    /// <summary>script_array_remove_member (deletes the array when it was the last member).</summary>
    private void RemoveMember(int id, List<uint> sa, int idx)
    {
        if (sa.Count == 1) Arrays.Remove(id);
        else sa.RemoveAt(idx);
    }

    /// <summary>
    /// script_array_ensure_zero: index 0 of an array is a plain variable, so whether it is a
    /// member is checked from its value. <paramref name="isString"/> is the '$' postfix.
    /// </summary>
    public void EnsureZero(int id, bool isString)
    {
        lock (_gate) EnsureZeroLocked(id, isString);
    }

    private void EnsureZeroLocked(int id, bool isString)
    {
        var uid = Uid(id, 0);
        var insert = isString ? Strs.GetValueOrDefault(uid) is { Length: > 0 } : Nums.GetValueOrDefault(uid) != 0;
        if (Arrays.TryGetValue(id, out var sa))
        {
            var i = sa.IndexOf(0);
            if (i >= 0)
            {
                if (!insert) RemoveMember(id, sa, i);
                return;
            }
            sa.Add(0);
        }
        else if (insert) UpdateLocked(uid, false);
    }

    /// <summary>script_array_highest_key: highest used index + 1 (what getarraysize returns).</summary>
    public uint HighestKey(int id, bool isString)
    {
        lock (_gate) return HighestKeyLocked(id, isString);
    }

    private uint HighestKeyLocked(int id, bool isString)
    {
        EnsureZeroLocked(id, isString);
        if (!Arrays.TryGetValue(id, out var sa)) return 0;
        uint highest = 0;
        foreach (var m in sa) if (m > highest) highest = m;
        return sa.Count > 0 ? highest + 1 : 0;
    }

    /// <summary>script_array_size: number of members.</summary>
    public uint Size(int id) { lock (_gate) return Arrays.TryGetValue(id, out var sa) ? (uint)sa.Count : 0; }

    public void Clear()
    {
        lock (_gate) ClearLocked();
    }

    private void ClearLocked()
    {
        Version++;
        Nums.Clear();
        Strs.Clear();
        Arrays.Clear();
    }
}
