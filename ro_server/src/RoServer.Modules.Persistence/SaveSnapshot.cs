// A copy of what gets saved, taken on the player's map queue so the database
// write can run elsewhere (PRD §3.2 #8). New items get their DbId from the
// insert; Apply copies those ids back to the live items on the map queue.
// Sequence orders snapshots of one character: PlayerStore never writes a snapshot
// older than one it already wrote (an autosave taken before a trade must not undo it).
using System.Runtime.CompilerServices;
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class SaveSnapshot : IPlayerSnapshot, IEconomySnapshot
{
    private static long _next;

    private readonly List<(InventoryItem Live, InventoryItem Copy)> _items;
    private readonly List<(InventoryItem Live, InventoryItem Copy)> _storage;
    public CharacterRow Character { get; }
    public int AccountId { get; }
    public long Sequence { get; }
    public IReadOnlyList<InventoryItem> Inventory => _items.ConvertAll(i => i.Copy);
    /// <summary>Account storage (item container 2); null when it was never loaded (nothing is written then).</summary>
    public IReadOnlyList<InventoryItem>? Storage => _storageLoaded ? _storage.ConvertAll(i => i.Copy) : null;
    /// <summary>Quest log; null when it was never loaded.</summary>
    public IReadOnlyList<QuestEntry>? Quests { get; }
    private readonly bool _storageLoaded;
    private readonly StorageState _storageState;
    private bool _storageWritten;
    public IReadOnlyDictionary<int, int> Skills { get; }
    public IReadOnlyList<Hotkey> Hotkeys { get; }
    /// <summary>The pet that is out of its egg (chrif_save -> intif_save_petdata); null without one.</summary>
    public PetRecord? Pet { get; }
    /// <summary>Achievements, cash and Kafra points, bank vault (M5Persistence).</summary>
    public M5Snapshot M5 { get; }
    /// <summary>The homunculus, the mercenary and the mercenary guild counters (CompanionStore.cs).</summary>
    public CompanionSnapshot Companions { get; }
    /// <summary>Warp Portal memo points and running skill cooldowns (SkillStore.cs).</summary>
    public SkillSnapshot SkillMisc { get; }
    /// <summary>The status changes kept over logout (ScDataStore.cs, Core/Status/ScData.cs).</summary>
    public IReadOnlyList<RoServer.Core.Status.ScDataRow> ScData { get; }
    /// <summary>The bonus_script entries with their time left (BonusScriptStore.cs, Core/Status/BonusScripts.cs).</summary>
    public IReadOnlyList<RoServer.Core.Status.BonusScriptRow> BonusScripts { get; }
    /// <summary>The open shop for the vendings tables (null: none, the rows are deleted).</summary>
    public RoServer.Core.Items.AutotradeShop? Shop { get; }
    /// <summary>The open buying store for the buyingstores tables (null: none, the rows are deleted).</summary>
    public RoServer.Core.Items.AutotradeBuyingStore? BuyingStore { get; }

    /// <summary>Call on the player's map queue. lastMap: the map the player was just taken off (logout), for its clock and data.</summary>
    public SaveSnapshot(Player p, RoServer.Core.World.MapInstance? lastMap = null)
    {
        var where = p.Map ?? p.PendingMap ?? lastMap;
        var now = where?.Now ?? 0;
        Sequence = Interlocked.Increment(ref _next);
        _written = Written.GetValue(p, static _ => new StrongBox<long>());
        p.SaveTo(p.Character, lastMap);
        Character = p.Character.Clone();
        AccountId = p.AccountId;
        _items = p.Inventory.Select(i => (i, i.Clone())).ToList();
        var storage = StorageState.Of(p);
        _storageLoaded = storage.Loaded;
        _storageState = storage;
        // an item as the database has it keeps the copy of that write: a storage may hold tens of thousands (R8-1)
        _storage = storage.Items.ConvertAll(i => (i, Committed.TryGetValue(i, out var row) && row.SameSavedFields(i) ? row : i.Clone()));
        Quests = QuestLog.Of(p).Loaded ? QuestLog.Of(p).Snapshot() : null;
        Skills = new Dictionary<int, int>(p.Skills);
        Hotkeys = p.Hotkeys.Select(h => new Hotkey { Slot = h.Slot, IsSkill = h.IsSkill, Id = h.Id, Level = h.Level }).ToList();
        Pet = PetOwnerState.Of(p).Pet?.Record.ForWrite(); // versioned: PetStore.WriteAsync skips stale copies
        M5 = M5Snapshot.Capture(p);
        Companions = CompanionSnapshot.Capture(p, now);
        SkillMisc = SkillSnapshot.Capture(p, now);
        ScData = RoServer.Core.Status.ScData.Capture(p, now, where?.Data); // chrif_save_scdata
        // chrif_bsdata_save; lastMap is given on logout only (quit: the BSF_REM_ON_LOGOUT entries go first)
        BonusScripts = RoServer.Core.Status.BonusScripts.Capture(p, now, where?.Data, quit: lastMap is not null);
        Shop = RoServer.Core.Items.Autotrade.Capture(p, where); // vending_openvending / vending_update (Persistence/AutotradeStore.cs)
        BuyingStore = RoServer.Core.Items.Autotrade.CaptureBuyingStore(p, where); // buyingstore_create / buyingstore_trade
    }

    /// <summary>
    /// The row the database holds for a live item (its id and its fields; the copy is not changed any more), set when a
    /// save commits (review C2). Two snapshots can be taken before the first one's Apply runs; the second must reuse the
    /// row the first inserted, not insert again (and delete the first row). PlayerStore writes one snapshot of a
    /// character at a time, so the value here is always the row of the newest committed write.
    /// </summary>
    private static readonly ConditionalWeakTable<InventoryItem, InventoryItem> Committed = new();

    /// <summary>
    /// The row ids of an account storage as the newest committed write (or the load) left them; none after a write that
    /// failed, whose outcome is not certain when the connection broke at COMMIT: the next save then writes every row.
    /// Read and set under the character's save gate. Code review R8-1: a save writes only what differs.
    /// </summary>
    private static readonly ConditionalWeakTable<StorageState, HashSet<long>> StorageRows = new();

    /// <summary>The storage was just read from the database into state (PlayerStore.LoadAsync).</summary>
    internal static void StorageRead(StorageState state)
    {
        foreach (var it in state.Items) Committed.AddOrUpdate(it, it.Clone());
        StorageRows.AddOrUpdate(state, state.Items.Select(i => i.DbId).ToHashSet());
    }

    /// <summary>
    /// The storage to write with the ids of the rows that are in the database as they are, or null when there is nothing
    /// to write: not loaded, or nothing changed since the newest committed write. Under the gate, after ResolveIds.
    /// </summary>
    internal (IReadOnlyList<InventoryItem> Items, HashSet<long> Unchanged)? StorageToWrite()
    {
        if (!_storageLoaded) return null;
        var unchanged = new HashSet<long>();
        if (StorageRows.TryGetValue(_storageState, out var rows))
        {
            foreach (var (live, copy) in _storage)
                if (Committed.TryGetValue(live, out var row) && row.DbId == copy.DbId && rows.Contains(row.DbId)
                    && (ReferenceEquals(row, copy) || row.SameSavedFields(copy))) unchanged.Add(row.DbId);
            if (unchanged.Count == rows.Count && unchanged.Count == _storage.Count) return null;
        }
        _storageWritten = true;
        return (_storage.ConvertAll(i => i.Copy), unchanged);
    }

    /// <summary>
    /// The newest snapshot of a Player that was written. PlayerStore keeps the same by character while it is online and
    /// forgets it when it leaves (Unload); this goes with the Player, so a snapshot taken before the logout that gets to
    /// the store after it is still known as old (code review R9-3). Read and set under the character's save gate.
    /// </summary>
    private static readonly ConditionalWeakTable<Player, StrongBox<long>> Written = new();
    private readonly StrongBox<long> _written;

    /// <summary>A newer snapshot of the same login is in the database: this one must not be written.</summary>
    internal bool Outdated => _written.Value > Sequence;

    private IEnumerable<(InventoryItem Live, InventoryItem Copy)> Pairs => _storageLoaded ? _items.Concat(_storage) : _items;

    /// <summary>Before the write (under the character's save gate): copies take the row id of the newest committed write.</summary>
    internal long[] ResolveIds()
    {
        var before = Pairs.Select(x => x.Copy.DbId).ToArray();
        foreach (var (live, copy) in Pairs)
            if (Committed.TryGetValue(live, out var row)) copy.DbId = row.DbId;
        return before;
    }

    /// <summary>The write was rolled back: ids it inserted do not exist.</summary>
    internal void RestoreIds(long[] before)
    {
        var i = 0;
        foreach (var (_, copy) in Pairs) copy.DbId = before[i++];
        StorageRows.Remove(_storageState);
    }

    /// <summary>After the commit (still under the gate).</summary>
    internal void Commit()
    {
        foreach (var (live, copy) in _storageWritten ? Pairs : _items)
            if (copy.DbId != 0 && !(Committed.TryGetValue(live, out var row) && ReferenceEquals(row, copy))) Committed.AddOrUpdate(live, copy);
        if (_storageWritten) StorageRows.AddOrUpdate(_storageState, _storage.Select(x => x.Copy.DbId).ToHashSet());
        _written.Value = Sequence;
    }

    /// <summary>
    /// Call on the player's map queue after the save. Live items take the id of the newest committed
    /// write, whichever snapshot that was; an older snapshot applied later cannot put back a stale id.
    /// </summary>
    public void Apply()
    {
        Companions.Apply();
        foreach (var (live, copy) in Pairs)
        {
            if (Committed.TryGetValue(live, out var row)) live.DbId = row.DbId;
            else if (live.DbId == 0 && copy.DbId != 0) live.DbId = copy.DbId;
        }
    }
}
