// Fame ranking (the Blacksmith, Alchemist and Taekwon top 10). Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/common/mmo.hpp:90 (MAX_FAME), 173 (MAX_FAME_LIST), 839-843 (struct fame_list), 1150-1155 (enum e_rank)
//  - src/char/char.cpp:2008-2064 char_read_fame_list (the lists built from the `char` table: fame > 0, the listed
//    classes, ORDER BY fame DESC, LIMIT fame_list_size), 2068-2089 char_loadName
//  - src/char/char_mapif.cpp:102-153 chmapif_send_fame_list / chmapif_update_fame_list, 931-936
//    chmapif_parse_reqfamelist, 1112-1162 chmapif_parse_updfamelist (where a new fame value moves in the list)
//  - src/map/chrif.cpp:1188-1270 chrif_updatefamelist, chrif_buildfamelist, chrif_recvfamelist, chrif_updatefamelist_ack
//  - src/map/pc.cpp:92-94 (the map server's copy of the lists), 1106-1131 pc_famerank
// One process holds the char and map sides, so the lists live once, here, for every map actor: a lock guards them
// and no caller waits on another map. chrif_buildfamelist (a job change) reads the `char` table again through
// IFameStore; rathena saves the character first (chrif_save before chrif_buildfamelist, pc.cpp:11076-11079), and
// here the 60 s batched save may not have written it yet, so the values this server changed since it started
// (fame and class, Note) are laid over the rows read. Equal fame is ordered by char_id (the SQL ORDER BY of rathena
// leaves ties to the database).
// Left out: the fame_list_alchemist / fame_list_blacksmith / fame_list_taekwon size settings of char_athena.conf
// (the default, MAX_FAME_LIST 10, is used), RANK_KILLER (rathena keeps no killer list either).
namespace RoServer.Core.Social;

/// <summary>enum e_rank (mmo.hpp:1150-1155).</summary>
public enum FameRank { Blacksmith = 0, Alchemist = 1, Taekwon = 2, Killer = 3 }

/// <summary>struct fame_list: char id 0 marks an empty place.</summary>
public sealed record FameEntry(int CharId, int Fame, string Name)
{
    public static readonly FameEntry Empty = new(0, 0, "");
}

/// <summary>One `char` row as char_read_fame_list reads it (plus the class it filters on).</summary>
public sealed record FameRow(int CharId, int Fame, string Name, int Class);

/// <summary>The char server's side of the fame lists: the `char` rows with fame &gt; 0.</summary>
public interface IFameStore
{
    /// <summary>SELECT char_id, fame, name, class FROM char WHERE fame &gt; 0.</summary>
    Task<IReadOnlyList<FameRow>> ReadAsync();
}

public sealed class FameLists
{
    /// <summary>MAX_FAME_LIST (mmo.hpp:173).</summary>
    public const int MaxFameList = 10;
    /// <summary>MAX_FAME (mmo.hpp:90).</summary>
    public const int MaxFame = 1_000_000_000;

    // char.cpp:2019, 2034, 2049: the classes each list reads
    private static readonly string[][] ListJobs =
    [
        ["BLACKSMITH", "WHITESMITH", "BABY_BLACKSMITH", "MECHANIC", "MECHANIC_T", "BABY_MECHANIC", "MEISTER"],
        ["ALCHEMIST", "CREATOR", "BABY_ALCHEMIST", "GENETIC", "GENETIC_T", "BABY_GENETIC", "BIOLO"],
        ["TAEKWON", "BABY_TAEKWON"],
    ];

    private readonly object _lock = new();
    private readonly FameEntry[][] _lists = [NewList(), NewList(), NewList()];
    private readonly Dictionary<int, FameRank> _classRank = [];
    private readonly Dictionary<int, (int Fame, int Class, string Name)> _live = [];

    /// <summary>Where chrif_buildfamelist reads the `char` table; null (tests) rebuilds from what Load and Note saw.</summary>
    public IFameStore? Store { get; set; }

    /// <summary>The last rebuild started by <see cref="Rebuild"/> (tests wait on it).</summary>
    public Task LastRebuild { get; private set; } = Task.CompletedTask;

    /// <summary>Errors of a rebuild that runs in the background.</summary>
    public Action<Exception>? Log { get; set; }

    private IReadOnlyList<FameRow> _lastRows = [];

    private static FameEntry[] NewList() => Enumerable.Repeat(FameEntry.Empty, MaxFameList).ToArray();

    /// <summary>The job ids of char_read_fame_list's class filters, from the JOB_* constants.</summary>
    public void Configure(Data.JobDb jobs)
    {
        lock (_lock)
        {
            _classRank.Clear();
            for (var r = 0; r < ListJobs.Length; r++)
                foreach (var name in ListJobs[r])
                    if (jobs.JobIds.TryGetValue("JOB_" + name, out var id)) _classRank[id] = (FameRank)r;
        }
    }

    /// <summary>The list a character of this job id is read into (char_read_fame_list), null for none.</summary>
    public FameRank? ListOfClass(int jobId)
    {
        lock (_lock) return _classRank.TryGetValue(jobId, out var r) ? r : null;
    }

    // Ported from rathena src/char/char.cpp:2008-2064 (commit 1c33058), GPL-3.0
    /// <summary>char_read_fame_list + chrif_recvfamelist: build the three lists from the `char` rows.</summary>
    public void Load(IEnumerable<FameRow> rows)
    {
        lock (_lock) LoadLocked(rows.ToList());
    }

    private void LoadLocked(IReadOnlyList<FameRow> rows)
    {
        _lastRows = rows;
        var byChar = rows.ToDictionary(r => r.CharId);
        foreach (var (id, v) in _live) // what this server changed and may not have saved yet
            byChar[id] = new FameRow(id, v.Fame, v.Name.Length > 0 ? v.Name : byChar.GetValueOrDefault(id)?.Name ?? "", v.Class);
        for (var r = 0; r < _lists.Length; r++)
        {
            var list = NewList();
            var i = 0;
            foreach (var row in byChar.Values
                         .Where(x => x.Fame > 0 && _classRank.TryGetValue(x.Class, out var k) && (int)k == r)
                         .OrderByDescending(x => x.Fame).ThenBy(x => x.CharId).Take(MaxFameList))
                list[i++] = new FameEntry(row.CharId, row.Fame, Cut(row.Name));
            _lists[r] = list;
        }
    }

    /// <summary>safestrncpy into name[NAME_LENGTH]: 23 bytes at most.</summary>
    private static string Cut(string name) => name.Length > 23 ? name[..23] : name;

    /// <summary>The latest fame and class of a character this server changed (pc_addfame, pc_jobchange).</summary>
    public void Note(int charId, int fame, int jobId, string name)
    {
        lock (_lock) _live[charId] = (fame, jobId, name);
    }

    // Ported from rathena src/char/char_mapif.cpp:1112-1162 (commit 1c33058), GPL-3.0
    /// <summary>
    /// chmapif_parse_updfamelist (chrif_updatefamelist): a character of list <paramref name="type"/> now has
    /// <paramref name="fame"/> points. The same quirks as rathena: someone already on the list is moved to the first
    /// place whose points are &lt;= the new value, and a ranker who loses points stays until the next rebuild.
    /// </summary>
    public void Update(int charId, int fame, FameRank type, string name)
    {
        if (type is not (FameRank.Blacksmith or FameRank.Alchemist or FameRank.Taekwon)) return;
        lock (_lock)
        {
            var list = _lists[(int)type];
            var size = list.Length;
            var playerPos = Array.FindIndex(list, e => e.CharId == charId);
            if (playerPos < 0) playerPos = size;
            var famePos = Array.FindIndex(list, e => e.Fame <= fame);
            if (famePos < 0) famePos = size;
            if (playerPos == size && famePos == size) return; // not on list and not enough fame to get on it
            if (famePos == playerPos) // same position
            {
                list[playerPos] = list[playerPos] with { Fame = fame };
                return;
            }
            if (playerPos == size) // new ranker - not in the list
            {
                ArrMove(list, size - 1, famePos);
                list[famePos] = new FameEntry(charId, fame, Cut(name)); // char_loadName
            }
            else // already in the list
            {
                if (famePos == size) --famePos; // move to the end of the list
                ArrMove(list, playerPos, famePos);
                list[famePos] = list[famePos] with { Fame = fame };
            }
        }
    }

    /// <summary>ARR_MOVE(from, to, arr): the element at from goes to to, the ones between shift by one.</summary>
    private static void ArrMove(FameEntry[] arr, int from, int to)
    {
        if (from == to) return;
        var e = arr[from];
        if (from > to) Array.Copy(arr, to, arr, to + 1, from - to);
        else Array.Copy(arr, from + 1, arr, from, to - from);
        arr[to] = e;
    }

    // Ported from rathena src/map/pc.cpp:1106-1131 (commit 1c33058), GPL-3.0
    /// <summary>pc_famerank: the place (1-10) of the character on the list, 0 when not on it.</summary>
    public int Rank(int charId, FameRank type)
    {
        if (type is not (FameRank.Blacksmith or FameRank.Alchemist or FameRank.Taekwon) || charId == 0) return 0;
        lock (_lock)
        {
            var i = Array.FindIndex(_lists[(int)type], e => e.CharId == charId);
            return i + 1;
        }
    }

    /// <summary>A copy of one list (10 places; char id 0 = empty); empty for RANK_KILLER.</summary>
    public FameEntry[] Snapshot(FameRank type)
    {
        if (type is not (FameRank.Blacksmith or FameRank.Alchemist or FameRank.Taekwon)) return NewList();
        lock (_lock) return (FameEntry[])_lists[(int)type].Clone();
    }

    // Ported from rathena src/map/chrif.cpp:1201-1209 and src/char/char_mapif.cpp:931-936 (commit 1c33058), GPL-3.0
    /// <summary>
    /// chrif_buildfamelist -> chmapif_parse_reqfamelist: read the `char` table again and rebuild the lists. Runs in
    /// the background; the caller (a map actor) does not wait.
    /// </summary>
    public Task Rebuild()
    {
        var task = RebuildAsync();
        LastRebuild = task;
        return task;
    }

    private async Task RebuildAsync()
    {
        try
        {
            IReadOnlyList<FameRow> rows;
            if (Store is { } store) rows = await store.ReadAsync().ConfigureAwait(false);
            else lock (_lock) rows = _lastRows;
            lock (_lock) LoadLocked(rows);
        }
        catch (Exception ex) { Log?.Invoke(ex); }
    }
}
