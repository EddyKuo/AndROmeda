// Loads and saves what a player carries: inventory (item, item_card, item_option),
// account storage (item container 2), quests, skills and hotkeys. Saving writes item
// rows in place by item.id so an item keeps its id (D1); rows no longer held are
// deleted. One transaction per save (D5); an economy change writes all its players
// in one transaction (CommitEconomy, PRD §3.2 #8).
using Dapper;
using Npgsql;
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Quests;
using RoServer.Core.Units;

namespace RoServer.Modules.Persistence;

public sealed class PlayerStore(Db db, CharStore chars) : IPlayerStore
{
    /// <summary>Script variables loaded and saved with the character (null when NPC scripts are not loaded).</summary>
    public ScriptVarStore? ScriptVars { get; set; }

    /// <summary>The world, for the homunculus and mercenary a load attaches (CompanionStore.cs); null skips them.</summary>
    public RoServer.Core.World.GameWorld? World { get; set; }

    /// <summary>
    /// The character left and its last save is done: per-character state kept outside Player goes (the script
    /// variables, and the save queue, gate and written sequence, Wave 0 P0-4). When a save is still queued or running
    /// they stay, and so do the script variables: the queued save still writes char_var / account_var (ScriptVarStore
    /// skips a character whose variables are gone); a later save creates the save state again.
    /// </summary>
    public void Unload(int charId)
    {
        if (_queues.TryGetValue(charId, out var q))
            lock (q)
            {
                if (q.Running || q.Next is not null) return;
                _queues.TryRemove(KeyValuePair.Create(charId, q));
            }
        // the gate is taken so no save holds it; it is not disposed: it never made a wait handle, and a caller that
        // already looked it up may still wait on it
        if (_saving.TryGetValue(charId, out var gate))
        {
            if (!gate.Wait(0)) return;
            _saving.TryRemove(KeyValuePair.Create(charId, gate));
            gate.Release();
        }
        _written.TryRemove(charId, out _);
        ScriptVars?.Unload(charId); // only once no save is queued or running (code review round 4, R4-1)
    }

    /// <summary>Whether the store still keeps per-character save state for charId (tests).</summary>
    public bool Tracks(int charId) => _queues.ContainsKey(charId) || _saving.ContainsKey(charId) || _written.ContainsKey(charId);

    public const short Inventory = 0;
    public const short StorageContainer = 2;

    /// <summary>Test hook (MCP fault_inject db_fail): the next economy writes fail before commit.</summary>
    public DbFaults Faults { get; } = new();

    private readonly object _holdLock = new();
    private TaskCompletionSource? _hold;
    private TaskCompletionSource? _drained;
    private int _writing;

    /// <summary>
    /// Test hook: once the saves being written are done, the per-character saves (autosave, logout, map change:
    /// SaveAsync) wait until the returned handle is disposed; they queue and coalesce as usual meanwhile. The economy
    /// commits (SaveManyAsync) still write. A db_snapshot / db_diff pair taken while holding sees only the writes the
    /// test makes: an autosave in between writes the bonus_script time left again (chrif_bsdata_save), so a diff
    /// would depend on its timing (Integration EconomyTests / MarketWireTests, local batch 34).
    /// </summary>
    public async Task<IDisposable> HoldSavesAsync()
    {
        Task drained;
        lock (_holdLock)
        {
            if (_hold is not null) throw new InvalidOperationException("saves are held already");
            _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            drained = _writing == 0 ? Task.CompletedTask : (_drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
        }
        await drained;
        return new SaveHold(this);
    }

    private sealed class SaveHold(PlayerStore store) : IDisposable
    {
        private int _done;
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _done, 1) != 0) return;
            TaskCompletionSource hold;
            lock (store._holdLock) (hold, store._hold) = (store._hold!, null);
            hold.SetResult();
        }
    }

    private async Task EnterWriteAsync()
    {
        while (true)
        {
            Task wait;
            lock (_holdLock)
            {
                if (_hold is null) { _writing++; return; }
                wait = _hold.Task;
            }
            await wait;
        }
    }

    private void ExitWrite()
    {
        lock (_holdLock)
            if (--_writing == 0 && _drained is { } d) { _drained = null; d.SetResult(); }
    }

    private sealed record ItemRow(long Id, int Nameid, int Amount, int Equip, bool Identify, short Refine, short Attribute,
        int? CrafterCharId, DateTime? ExpireTime, bool Favorite, short Bound, long UniqueId, int EquipSwitch, short Enchantgrade);
    private sealed record CardRow(long ItemId, short Slot, int CardId);
    private sealed record OptionRow(long ItemId, short Slot, short OptionId, short Value, short Param);
    private sealed record HotkeyRow(short Hotkey, short Type, int ItemskillId, short SkillLvl);

    private sealed record QuestRow(int QuestId, short State, long Time, int Count1, int Count2, int Count3);

    public async Task LoadAsync(Player p)
    {
        await using var c = await db.OpenAsync();
        // One round trip for the rows keyed by the character and the account, one for the cards and options of both
        // containers: the login sent 11 queries one after another here, and in a relog storm each of them queued
        // for the pool again (G6 with 500 bots, 2026-12-12).
        List<ItemRow> inventory, storage;
        await using (var m = await c.QueryMultipleAsync(
            $"""
            {ItemSelect} WHERE char_id = @cid AND container = 0 ORDER BY id;
            {ItemSelect} WHERE account_id = @aid AND container = 2 ORDER BY id;
            SELECT quest_id, state, time, count1, count2, count3 FROM quest WHERE char_id = @cid ORDER BY quest_id;
            SELECT id, lv FROM skill WHERE char_id = @cid;
            SELECT hotkey, type, itemskill_id, skill_lvl FROM hotkey WHERE char_id = @cid;
            """, new { cid = p.CharId, aid = p.AccountId }))
        {
            inventory = (await m.ReadAsync<ItemRow>()).ToList();
            storage = (await m.ReadAsync<ItemRow>()).ToList();
            QuestLog.Of(p).Load((await m.ReadAsync<QuestRow>())
                .Select(q => new QuestEntry { QuestId = q.QuestId, State = (QuestState)q.State, Time = (uint)q.Time, Count = [q.Count1, q.Count2, q.Count3] }));
            foreach (var (id, lv) in await m.ReadAsync<(short, short)>())
                p.Skills[id] = lv;
            foreach (var h in await m.ReadAsync<HotkeyRow>())
                p.Hotkeys.Add(new Hotkey { Slot = h.Hotkey, IsSkill = h.Type == 1, Id = h.ItemskillId, Level = h.SkillLvl });
        }
        var (cards, options) = await LoadCardsAndOptionsAsync(c, [.. inventory.Select(i => i.Id), .. storage.Select(i => i.Id)]);
        p.Inventory.AddRange(ToItems(inventory, cards, options));
        StorageState.Of(p).Load(ToItems(storage, cards, options));
        SaveSnapshot.StorageRead(StorageState.Of(p));
        if (ScriptVars is { } sv) await sv.LoadCharAsync(c, p.CharId, p.AccountId); // pc_reg_received
        await M5Persistence.LoadAsync(c, p);
        await new PetStore(db).LoadActiveAsync(c, p); // intif_request_petdata (PetStore.cs)
        await CompanionStore.LoadAsync(c, p, World); // homunculus and mercenary (CompanionStore.cs)
        await SkillStore.LoadAsync(c, p); // memo points and skill cooldowns (SkillStore.cs)
        await ScDataStore.LoadAsync(c, p); // chrif_scdata_request: the saved status changes (ScDataStore.cs)
        await BonusScriptStore.LoadAsync(c, p); // chrif_bsdata_request: the saved bonus_script entries (BonusScriptStore.cs)
    }

    private const string ItemSelect = """
        SELECT id, nameid, amount, equip, identify, refine, attribute, crafter_char_id, expire_time, favorite, bound,
               unique_id, equip_switch, enchantgrade
        FROM item
        """;

    internal static async Task<List<InventoryItem>> LoadItemsAsync(NpgsqlConnection c, string where, int owner)
    {
        var items = (await c.QueryAsync<ItemRow>($"{ItemSelect} WHERE {where} ORDER BY id", new { owner })).ToList();
        var (cards, options) = await LoadCardsAndOptionsAsync(c, [.. items.Select(i => i.Id)]);
        return ToItems(items, cards, options);
    }

    private sealed record OwnedItemRow(long Owner, long Id, int Nameid, int Amount, int Equip, bool Identify, short Refine, short Attribute,
        int? CrafterCharId, DateTime? ExpireTime, bool Favorite, short Bound, long UniqueId, int EquipSwitch, short Enchantgrade)
    {
        public ItemRow Item => new(Id, Nameid, Amount, Equip, Identify, Refine, Attribute, CrafterCharId, ExpireTime, Favorite, Bound, UniqueId, EquipSwitch, Enchantgrade);
    }

    /// <summary>
    /// The items of several owners of one container (mail attachments: ownerColumn mail_id), each owner's list as
    /// LoadItemsAsync would give it (ORDER BY id), with two queries for all of them instead of two per owner.
    /// </summary>
    internal static async Task<Dictionary<long, List<InventoryItem>>> LoadItemsByOwnerAsync(NpgsqlConnection c, string ownerColumn, short container, long[] owners)
    {
        var result = new Dictionary<long, List<InventoryItem>>();
        if (owners.Length == 0) return result;
        var rows = (await c.QueryAsync<OwnedItemRow>(
            $"""
            SELECT {ownerColumn} AS owner, id, nameid, amount, equip, identify, refine, attribute, crafter_char_id, expire_time, favorite, bound,
                   unique_id, equip_switch, enchantgrade
            FROM item WHERE {ownerColumn} = ANY(@owners) AND container = @container ORDER BY id
            """, new { owners, container })).ToList();
        var (cards, options) = await LoadCardsAndOptionsAsync(c, [.. rows.Select(r => r.Id)]);
        foreach (var group in rows.GroupBy(r => r.Owner))
            result[group.Key] = ToItems([.. group.Select(r => r.Item)], cards, options);
        return result;
    }

    /// <summary>item_card and item_option of these items, in one round trip.</summary>
    private static async Task<(ILookup<long, CardRow> Cards, ILookup<long, OptionRow> Options)> LoadCardsAndOptionsAsync(NpgsqlConnection c, long[] ids)
    {
        if (ids.Length == 0) return (Array.Empty<CardRow>().ToLookup(r => r.ItemId), Array.Empty<OptionRow>().ToLookup(r => r.ItemId));
        await using var m = await c.QueryMultipleAsync(
            """
            SELECT item_id, slot, card_id FROM item_card WHERE item_id = ANY(@ids);
            SELECT item_id, slot, option_id, value, param FROM item_option WHERE item_id = ANY(@ids) ORDER BY slot;
            """, new { ids });
        var cards = (await m.ReadAsync<CardRow>()).ToLookup(r => r.ItemId);
        var options = (await m.ReadAsync<OptionRow>()).ToLookup(r => r.ItemId);
        return (cards, options);
    }

    private static List<InventoryItem> ToItems(List<ItemRow> items, ILookup<long, CardRow> cards, ILookup<long, OptionRow> options)
    {
        var index = 0;
        var list = new List<InventoryItem>();
        foreach (var r in items)
        {
            var it = new InventoryItem
            {
                DbId = r.Id, Index = index++, NameId = r.Nameid, Amount = r.Amount, Equip = (uint)r.Equip, Identify = r.Identify,
                Refine = (byte)r.Refine, Attribute = (byte)r.Attribute, CrafterCharId = r.CrafterCharId, ExpireTime = r.ExpireTime,
                Favorite = r.Favorite, Bound = (byte)r.Bound, UniqueId = r.UniqueId, EquipSwitch = (uint)r.EquipSwitch, EnchantGrade = (byte)r.Enchantgrade,
            };
            foreach (var card in cards[r.Id]) it.Cards[card.Slot] = card.CardId;
            it.Options = options[r.Id].Select(o => new ItemOption { Id = o.OptionId, Value = o.Value, Param = (byte)o.Param }).ToArray();
            list.Add(it);
        }
        return list;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, SemaphoreSlim> _saving = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, long> _written = new();

    private SemaphoreSlim Gate(int charId) => _saving.GetOrAdd(charId, _ => new SemaphoreSlim(1, 1));

    /// <summary>A newer state of the character is in the database (under its gate).</summary>
    private bool Covered(SaveSnapshot s) =>
        s.Outdated || (_written.TryGetValue(s.Character.CharId, out var last) && last > s.Sequence);

    /// <summary>Per character: one save in flight, the newest waiting snapshot behind it (review C2).</summary>
    private sealed class SaveQueue
    {
        public bool Running;
        public SaveSnapshot? Next;
        public TaskCompletionSource? NextDone;
    }

    private readonly System.Collections.Concurrent.ConcurrentDictionary<int, SaveQueue> _queues = new();

    /// <summary>
    /// Saves a snapshot; saves of the same character never overlap (autosave vs. map change vs. logout) and
    /// never go back in time. One write is in flight per character; snapshots arriving meanwhile coalesce
    /// into the newest one, and every caller's task completes when a snapshot at least as new is written.
    /// </summary>
    /// <summary>IPlayerStore.Capture: a SaveSnapshot.</summary>
    public IPlayerSnapshot Capture(Player p, RoServer.Core.World.MapInstance? lastMap = null) => new SaveSnapshot(p, lastMap);

    Task IPlayerStore.SaveAsync(IPlayerSnapshot snapshot) => SaveAsync((SaveSnapshot)snapshot);

    public Task SaveAsync(SaveSnapshot s)
    {
        var q = _queues.GetOrAdd(s.Character.CharId, _ => new SaveQueue());
        TaskCompletionSource done;
        bool start;
        lock (q)
        {
            if (q.Next is null || q.Next.Sequence < s.Sequence) q.Next = s; // the newest state covers older ones
            done = q.NextDone ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            start = !q.Running;
            q.Running = true;
        }
        if (start) _ = Task.Run(() => DrainAsync(q));
        return done.Task;
    }

    private async Task DrainAsync(SaveQueue q)
    {
        while (true)
        {
            SaveSnapshot s;
            TaskCompletionSource done;
            lock (q)
            {
                if (q.Next is null) { q.Running = false; return; }
                (s, done) = (q.Next, q.NextDone!);
                (q.Next, q.NextDone) = (null, null);
            }
            Exception? error = null;
            try { await WriteOneAsync(s); }
            catch (Exception ex) { error = ex; }
            // Running goes false before the callers hear the save is done: a logout continuation that runs Unload at
            // once must not find the queue still running and keep the save state for good (code review round 5, R5-6)
            bool last;
            lock (q)
            {
                last = q.Next is null;
                if (last) q.Running = false;
            }
            if (error is null) done.SetResult();
            else done.SetException(error);
            if (AfterSaveDone is { } hook) await hook();
            if (last) return;
        }
    }

    /// <summary>
    /// Test hook: awaited by the save loop after it completed a SaveAsync task, before it looks at the queue again
    /// (a test holds it to run Unload in the gap a fast continuation can hit, R5-6).
    /// </summary>
    public Func<Task>? AfterSaveDone { get; set; }

    private async Task WriteOneAsync(SaveSnapshot s)
    {
        await EnterWriteAsync();
        try { await WriteOneNowAsync(s); }
        finally { ExitWrite(); }
    }

    private async Task WriteOneNowAsync(SaveSnapshot s)
    {
        var gate = Gate(s.Character.CharId);
        await gate.WaitAsync();
        var before = s.ResolveIds();
        try
        {
            if (Covered(s)) return;
            await using var c = await db.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            var afterCommit = new List<Action>();
            await WriteAsync(c, tx, s, afterCommit);
            await tx.CommitAsync();
            s.Commit();
            _written[s.Character.CharId] = s.Sequence;
            foreach (var a in afterCommit) a();
        }
        catch
        {
            s.RestoreIds(before);
            throw;
        }
        finally { gate.Release(); }
    }

    /// <summary>
    /// Writes several players in ONE transaction (trade, storage, NPC shop). Throws when it failed; nothing was written then.
    /// Gates are taken in char id order so two commits never wait on each other. extra writes more rows in the same
    /// transaction before it commits (MarketStore: cart and mail rows).
    /// </summary>
    public async Task SaveManyAsync(IReadOnlyList<SaveSnapshot> snaps, Func<NpgsqlConnection, NpgsqlTransaction, Task>? extra = null)
    {
        var gates = snaps.Select(s => s.Character.CharId).Distinct().Order().Select(Gate).ToList();
        foreach (var g in gates) await g.WaitAsync();
        var before = snaps.Select(s => s.ResolveIds()).ToList(); // review C2: reuse rows a save not applied yet inserted
        try
        {
            await using var c = await db.OpenAsync();
            await using var tx = await c.BeginTransactionAsync();
            var afterCommit = new List<Action>();
            // never go back in time (as WriteOneAsync): a snapshot older than the one in the database is covered by it
            var written = snaps.Where(s => !Covered(s)).ToList();
            foreach (var s in written) await WriteAsync(c, tx, s, afterCommit);
            if (extra is not null) await extra(c, tx);
            Faults.ThrowIfArmed();
            await tx.CommitAsync();
            foreach (var s in written)
            {
                s.Commit();
                _written[s.Character.CharId] = s.Sequence;
            }
            foreach (var a in afterCommit) a();
        }
        catch
        {
            for (var i = 0; i < snaps.Count; i++) snaps[i].RestoreIds(before[i]);
            throw;
        }
        finally
        {
            foreach (var g in gates) g.Release();
        }
    }

    /// <param name="afterCommit">What runs once the transaction committed (the script variable stores marked saved).</param>
    private async Task WriteAsync(NpgsqlConnection c, NpgsqlTransaction tx, SaveSnapshot s, List<Action> afterCommit)
    {
        await SaveAsync(s.Character, s.Inventory, s.Skills, s.Hotkeys, c, tx);
        if (ScriptVars is { } sv && await sv.SaveCharAsync(c, tx, s.Character.CharId, s.Character.AccountId) is { } marks) // char and account variables
            afterCommit.Add(marks);
        if (s.StorageToWrite() is { } storage) await SaveItemsAsync(c, tx, StorageContainer, "account_id", s.AccountId, storage.Items, storage.Unchanged);
        await M5Persistence.WriteAsync(c, tx, s.M5);
        if (s.Pet is { } pet) await PetStore.WriteAsync(c, tx, pet); // chrif_save saves the pet that is out
        await CompanionStore.WriteAsync(c, tx, s.Companions); // the homunculus and mercenary (CompanionStore.cs)
        await SkillStore.WriteAsync(c, tx, s.SkillMisc); // memo points and skill cooldowns (SkillStore.cs)
        await ScDataStore.WriteAsync(c, tx, s.AccountId, s.Character.CharId, s.ScData); // chrif_save_scdata (ScDataStore.cs)
        await BonusScriptStore.WriteAsync(c, tx, s.Character.CharId, s.BonusScripts); // chrif_bsdata_save (BonusScriptStore.cs)
        await AutotradeStore.WriteAsync(c, tx, s.Character.CharId, s.Shop); // the vendings rows (AutotradeStore.cs)
        await AutotradeStore.WriteBuyingStoreAsync(c, tx, s.Character.CharId, s.BuyingStore); // the buyingstores rows
        if (s.Quests is not { } quests) return;
        await c.ExecuteAsync("DELETE FROM quest WHERE char_id = @cid", new { cid = s.Character.CharId }, tx);
        foreach (var q in quests)
            await c.ExecuteAsync(
                "INSERT INTO quest (char_id, quest_id, state, time, count1, count2, count3) VALUES (@cid, @QuestId, @state, @time, @c1, @c2, @c3)",
                new { cid = s.Character.CharId, q.QuestId, state = (short)q.State, time = (long)q.Time, c1 = q.Count[0], c2 = q.Count[1], c3 = q.Count[2] }, tx);
    }

    /// <summary>Writes the character row, inventory, skills and hotkeys in one transaction.</summary>
    public async Task SaveAsync(CharacterRow ch, IReadOnlyList<InventoryItem> inventory, IReadOnlyDictionary<int, int> skills, IReadOnlyList<Hotkey> hotkeys)
    {
        await using var c = await db.OpenAsync();
        await using var tx = await c.BeginTransactionAsync();
        await SaveAsync(ch, inventory, skills, hotkeys, c, tx);
        await tx.CommitAsync();
    }

    /// <summary>
    /// Rows of one container owned by ownerColumn = owner: kept rows updated, new rows inserted, the rest deleted, one
    /// statement each whatever the number of items (code review R8-1: one statement per item before). unchanged: ids of
    /// rows known to be in the database as the items are; they are only looked for, not written.
    /// </summary>
    internal static async Task SaveItemsAsync(NpgsqlConnection c, NpgsqlTransaction tx, short container, string ownerColumn, int owner,
        IReadOnlyList<InventoryItem> items, IReadOnlySet<long>? unchanged = null)
    {
        var stored = (await c.QueryAsync<long>($"SELECT id FROM item WHERE {ownerColumn} = @owner AND container = @container", new { owner, container }, tx)).ToHashSet();
        var gone = stored.Except(items.Select(i => i.DbId)).ToArray();
        if (gone.Length > 0) await c.ExecuteAsync("DELETE FROM item WHERE id = ANY(@gone)", new { gone }, tx);

        var changed = new Dictionary<long, InventoryItem>(); // two items on one row id (never expected): the last one wins
        foreach (var it in items)
            if (stored.Contains(it.DbId) && unchanged?.Contains(it.DbId) != true) changed[it.DbId] = it;
        if (changed.Count > 0)
        {
            var updated = (await c.QueryAsync<long>(
                $"""
                UPDATE item i SET nameid = n.nameid, amount = n.amount, equip = n.equip, identify = n.identify, refine = n.refine, attribute = n.attribute,
                    crafter_char_id = n.crafter_char_id, expire_time = n.expire_time, favorite = n.favorite, bound = n.bound, unique_id = n.unique_id,
                    equip_switch = n.equip_switch, enchantgrade = n.enchantgrade
                FROM UNNEST({ItemArrays}) AS n(id, {ItemColumns})
                WHERE i.id = n.id AND i.{ownerColumn} = @owner AND i.container = @container
                RETURNING i.id
                """, ItemArgs([.. changed.Values], owner, container), tx)).ToHashSet();
            stored.IntersectWith(updated.Concat(unchanged ?? (IEnumerable<long>)[]));
        }

        var added = items.Where(it => !stored.Contains(it.DbId)).ToList();
        if (added.Count > 0)
        {
            foreach (var it in added)
                if (it.DbId != 0) // review C2 / IL-4: the row is gone (or belongs elsewhere). Never drop the item silently: insert it again.
                    Console.Error.WriteLine($"save: item row {it.DbId} ({it.NameId}) missing for {ownerColumn} {owner}; inserting a new row");
            // the ids first: RETURNING gives no order to match the rows to the items by
            var ids = (await c.QueryAsync<long>("SELECT nextval(pg_get_serial_sequence('item', 'id')) FROM generate_series(1, @n)", new { n = added.Count }, tx)).Order().ToList();
            for (var k = 0; k < ids.Count; k++) added[k].DbId = ids[k];
            await c.ExecuteAsync(
                $"""
                INSERT INTO item (container, {ownerColumn}, id, {ItemColumns}) OVERRIDING SYSTEM VALUE
                SELECT @container, @owner, * FROM UNNEST({ItemArrays})
                """, ItemArgs(added, owner, container), tx);
        }
        await SaveCardsAndOptionsAsync(c, tx, unchanged is null ? items : [.. changed.Values.Union(added)]);
    }

    /// <summary>The item columns SaveItemsAsync writes, in the order of ItemArrays (after the id).</summary>
    private const string ItemColumns =
        "nameid, amount, equip, identify, refine, attribute, crafter_char_id, expire_time, favorite, bound, unique_id, equip_switch, enchantgrade";

    private const string ItemArrays =
        "@Ids, @NameIds, @Amounts, @Equips, @Identifies, @Refines, @Attributes, @Crafters, @Expires::timestamptz[], @Favorites, @Bounds, @UniqueIds, @EquipSwitches, @Grades";

    private static object ItemArgs(IReadOnlyList<InventoryItem> items, int owner, short container)
    {
        T[] Column<T>(Func<InventoryItem, T> of) => [.. items.Select(of)];
        return new
        {
            owner, container, Ids = Column(i => i.DbId), NameIds = Column(i => i.NameId), Amounts = Column(i => i.Amount), Equips = Column(i => (int)i.Equip),
            Identifies = Column(i => i.Identify), Refines = Column(i => (short)i.Refine), Attributes = Column(i => (short)i.Attribute),
            Crafters = Column(i => i.CrafterCharId), Expires = Column(i => i.ExpireTime), Favorites = Column(i => i.Favorite), Bounds = Column(i => (short)i.Bound),
            UniqueIds = Column(i => i.UniqueId), EquipSwitches = Column(i => (int)i.EquipSwitch), Grades = Column(i => (short)i.EnchantGrade),
        };
    }

    /// <summary>
    /// item_card and item_option of the items just written: their old rows go and the current ones are inserted, with
    /// one DELETE and one INSERT ... UNNEST per table (code review §4.3 A4; before Wave 1 one statement per card and per
    /// option). The rows are the same, in the same order. Two items on one row id (never expected) keep the old per-item
    /// statements, where the last one wins.
    /// </summary>
    private static async Task SaveCardsAndOptionsAsync(NpgsqlConnection c, NpgsqlTransaction tx, IReadOnlyList<InventoryItem> items)
    {
        if (items.Count == 0) return;
        var ids = items.Select(i => i.DbId).ToArray();
        if (ids.Distinct().Count() != ids.Length)
        {
            foreach (var it in items)
            {
                await c.ExecuteAsync("DELETE FROM item_card WHERE item_id = @DbId; DELETE FROM item_option WHERE item_id = @DbId", new { it.DbId }, tx);
                for (short s = 0; s < 4; s++)
                    if (it.Cards[s] != 0)
                        await c.ExecuteAsync("INSERT INTO item_card (item_id, slot, card_id) VALUES (@DbId, @s, @card)", new { it.DbId, s, card = it.Cards[s] }, tx);
                for (short s = 0; s < it.Options.Length; s++)
                    await c.ExecuteAsync("INSERT INTO item_option (item_id, slot, option_id, value, param) VALUES (@DbId, @s, @Id, @Value, @Param)",
                        new { it.DbId, s, it.Options[s].Id, it.Options[s].Value, Param = (short)it.Options[s].Param }, tx);
            }
            return;
        }
        await c.ExecuteAsync("DELETE FROM item_card WHERE item_id = ANY(@ids); DELETE FROM item_option WHERE item_id = ANY(@ids)", new { ids }, tx);
        var cards = items.SelectMany(it => Enumerable.Range(0, 4).Where(s => it.Cards[s] != 0).Select(s => (Item: it.DbId, Slot: (short)s, Card: it.Cards[s]))).ToList();
        if (cards.Count > 0)
            await c.ExecuteAsync("INSERT INTO item_card (item_id, slot, card_id) SELECT * FROM UNNEST(@items, @slots, @cards)",
                new { items = cards.Select(x => x.Item).ToArray(), slots = cards.Select(x => x.Slot).ToArray(), cards = cards.Select(x => x.Card).ToArray() }, tx);
        var options = items.SelectMany(it => it.Options.Select((o, s) => (Item: it.DbId, Slot: (short)s, o.Id, o.Value, Param: (short)o.Param))).ToList();
        if (options.Count > 0)
            await c.ExecuteAsync("INSERT INTO item_option (item_id, slot, option_id, value, param) SELECT * FROM UNNEST(@items, @slots, @ids, @values, @params)",
                new
                {
                    items = options.Select(x => x.Item).ToArray(), slots = options.Select(x => x.Slot).ToArray(), ids = options.Select(x => x.Id).ToArray(),
                    values = options.Select(x => x.Value).ToArray(), @params = options.Select(x => x.Param).ToArray(),
                }, tx);
    }

    private async Task SaveAsync(CharacterRow ch, IReadOnlyList<InventoryItem> inventory, IReadOnlyDictionary<int, int> skills, IReadOnlyList<Hotkey> hotkeys,
        NpgsqlConnection c, NpgsqlTransaction tx)
    {
        await chars.SaveAsync(ch, c, tx);
        await SaveItemsAsync(c, tx, Inventory, "char_id", ch.CharId, inventory);
        await c.ExecuteAsync("DELETE FROM skill WHERE char_id = @cid", new { cid = ch.CharId }, tx);
        if (skills.Count > 0) // one INSERT ... UNNEST, the rows in the same order (code review §4.3 A4)
            await c.ExecuteAsync("INSERT INTO skill (char_id, id, lv) SELECT @cid, * FROM UNNEST(@ids, @lvs)",
                new { cid = ch.CharId, ids = skills.Select(s => (short)s.Key).ToArray(), lvs = skills.Select(s => (short)s.Value).ToArray() }, tx);
        await c.ExecuteAsync("DELETE FROM hotkey WHERE char_id = @cid", new { cid = ch.CharId }, tx);
        if (hotkeys.Count > 0)
            await c.ExecuteAsync("INSERT INTO hotkey (char_id, hotkey, type, itemskill_id, skill_lvl) SELECT @cid, * FROM UNNEST(@slots, @types, @ids, @levels)",
                new
                {
                    cid = ch.CharId, slots = hotkeys.Select(h => (short)h.Slot).ToArray(), types = hotkeys.Select(h => (short)(h.IsSkill ? 1 : 0)).ToArray(),
                    ids = hotkeys.Select(h => h.Id).ToArray(), levels = hotkeys.Select(h => (short)h.Level).ToArray(),
                }, tx);
    }

    public async Task<int> CountItemsAsync(int charId)
    {
        await using var c = await db.OpenAsync();
        return await c.ExecuteScalarAsync<int>("SELECT count(*) FROM item WHERE char_id = @charId", new { charId });
    }
}
