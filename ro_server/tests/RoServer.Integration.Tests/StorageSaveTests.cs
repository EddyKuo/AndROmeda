// Code review round 8, R8-1b / R9-1: a save leaves the account storage's rows alone when nothing in it changed and writes
// only the rows that differ otherwise, in a fixed number of statements. xmin, the transaction that wrote a row, tells
// which rows a save touched.
using System.Diagnostics;
using Dapper;
using RoServer.Bootstrap;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Modules.Persistence;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection3.Name)]
public sealed class StorageSaveTests(ServerFixture f)
{
    private const int RedPotion = 501, Knife = 1201;

    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }

    private PlayerStore NewStore() => new(f.Db, f.Store.Chars);

    private async Task<Player> LoadAsync(int accountId, int charId)
    {
        var p = new Player(new NullClient(), accountId, 0, (await f.Store.Chars.GetAsync(charId))!);
        await NewStore().LoadAsync(p);
        return p;
    }

    /// <summary>A character that is not online whose storage holds count knives, saved and loaded again.</summary>
    private async Task<Player> WithStorageAsync(int count)
    {
        var user = "s" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations);
        var cid = await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "S" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, []);
        var p = await LoadAsync(aid, cid);
        for (var i = 0; i < count; i++) Box(p).Add(new InventoryItem { NameId = Knife, Amount = 1, Index = i, Cards = [4001, 0, 0, i % 3] });
        await SaveAsync(NewStore(), p);
        return await LoadAsync(aid, cid);
    }

    private static List<InventoryItem> Box(Player p) => StorageState.Of(p).Items;

    private static async Task SaveAsync(PlayerStore store, Player p)
    {
        var s = new SaveSnapshot(p);
        await store.SaveManyAsync([s]);
        s.Apply();
    }

    /// <summary>Row id -> the transaction that wrote it.</summary>
    private async Task<Dictionary<long, string>> RowsAsync(Player p)
    {
        await using var c = await f.Db.OpenAsync();
        return (await c.QueryAsync<(long, string)>("SELECT id, xmin::text FROM item WHERE account_id = @aid AND container = 2 ORDER BY id", new { aid = p.AccountId }))
            .ToDictionary(r => r.Item1, r => r.Item2);
    }

    private static string Describe(IEnumerable<InventoryItem> items) => string.Join("\n", items.OrderBy(i => i.DbId).Select(i =>
        $"{i.DbId} {i.NameId}x{i.Amount} {i.Equip} {i.Identify} {i.Refine} {i.Attribute} [{string.Join(',', i.Cards)}] {i.CrafterCharId} "
        + $"[{string.Join(',', i.Options.Select(o => $"{o.Id}/{o.Value}/{o.Param}"))}] {i.ExpireTime:O} {i.Favorite} {i.Bound} {i.UniqueId} {i.EquipSwitch} {i.EnchantGrade}"));

    private async Task AssertStoredAsync(Player p) => Assert.Equal(Describe(Box(p)), Describe(Box(await LoadAsync(p.AccountId, p.CharId))));

    [Fact]
    public async Task AnUnchangedStorageIsNotWritten()
    {
        var p = await WithStorageAsync(20);
        var before = await RowsAsync(p);
        Assert.Equal(20, before.Count);
        p.Character.Zeny = 777; // an NPC buy: zeny and an inventory item
        p.Inventory.Add(new InventoryItem { NameId = RedPotion, Amount = 3 });
        await SaveAsync(NewStore(), p);
        Assert.Equal(before, await RowsAsync(p));
        var again = await LoadAsync(p.AccountId, p.CharId);
        Assert.Equal((777, 3), (again.Character.Zeny, again.Inventory.Single(i => i.NameId == RedPotion).Amount));
    }

    [Fact]
    public async Task OnlyTheChangedRowsAreWritten()
    {
        var p = await WithStorageAsync(20);
        var store = NewStore();
        var before = await RowsAsync(p);
        var (edited, optioned, removed) = (Box(p)[2], Box(p)[5], Box(p)[9]);
        (edited.Refine, edited.Bound, edited.UniqueId, edited.EnchantGrade, edited.Favorite, edited.Identify) = (7, 1, 1234567890123, 3, true, false);
        (edited.Equip, edited.EquipSwitch, edited.Attribute, edited.CrafterCharId) = (2, 34, 1, 150001);
        edited.ExpireTime = new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        optioned.Options = [new ItemOption { Id = 1, Value = 10, Param = 0 }, new ItemOption { Id = 7, Value = -3, Param = 2 }];
        optioned.Cards[0] = 0;
        Box(p).Remove(removed);
        var put = new InventoryItem { NameId = RedPotion, Amount = 50, Index = 20 };
        Box(p).Add(put);
        await SaveAsync(store, p);

        Assert.True(put.DbId > before.Keys.Max());
        var after = await RowsAsync(p);
        Assert.False(after.ContainsKey(removed.DbId));
        Assert.Equal(new[] { edited.DbId, optioned.DbId, put.DbId }.Order(),
            after.Where(r => !before.TryGetValue(r.Key, out var x) || x != r.Value).Select(r => r.Key).Order());
        await AssertStoredAsync(p);

        await SaveAsync(store, p); // nothing changed since
        Assert.Equal(after, await RowsAsync(p));
    }

    [Fact] // the statements of a save do not grow with the storage or the inventory (one per item before)
    public async Task TheNumberOfStatementsDoesNotFollowTheNumberOfItems()
    {
        async Task<int> Statements(int items)
        {
            var p = await WithStorageAsync(items);
            for (var i = 0; i < items / 5; i++) p.Inventory.Add(new InventoryItem { NameId = Knife, Amount = 1, Index = i });
            await SaveAsync(NewStore(), p);
            foreach (var it in Box(p)) it.Refine++;
            Box(p).RemoveAt(0);
            Box(p).Add(new InventoryItem { NameId = RedPotion, Amount = 1, Index = 999 });
            foreach (var it in p.Inventory) it.Refine++;
            return await CountStatements(() => SaveAsync(NewStore(), p));
        }
        var few = await Statements(10);
        Assert.True(few > 5, $"{few} statements seen");
        Assert.Equal(few, await Statements(400));
    }

    /// <summary>Commands Npgsql ran for this call only (the servers of other collections run in the same process).</summary>
    private static async Task<int> CountStatements(Func<Task> run)
    {
        var n = 0;
        using var root = new Activity("count");
        root.SetIdFormat(ActivityIdFormat.W3C);
        root.ActivityTraceFlags = ActivityTraceFlags.Recorded;
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == "Npgsql",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = a => { if (a.TraceId == root.TraceId && a.GetTagItem("db.statement") is not null) Interlocked.Increment(ref n); },
        };
        ActivitySource.AddActivityListener(listener);
        root.Start();
        await run();
        root.Stop();
        return n;
    }

    [Fact] // review C2 / IL-4 as before: an item whose row is gone gets a new row, changed or not
    public async Task RowsThatWentMissingAreInsertedAgain()
    {
        var p = await WithStorageAsync(6);
        var (untouched, changed) = (Box(p)[1], Box(p)[3]);
        await using (var c = await f.Db.OpenAsync())
            await c.ExecuteAsync("DELETE FROM item WHERE id = ANY(@ids)", new { ids = new[] { untouched.DbId, changed.DbId } });
        changed.Amount = 2;
        await SaveAsync(NewStore(), p);
        Assert.Equal(6, (await RowsAsync(p)).Count);
        await AssertStoredAsync(p);
    }

    [Fact] // a save that failed leaves no trace in what the next one believes is stored
    public async Task AFailedSaveIsMadeUpByTheNextOne()
    {
        var p = await WithStorageAsync(5);
        var store = NewStore();
        var before = await RowsAsync(p);
        Box(p)[0].Refine = 9;
        Box(p).RemoveAt(4);
        Box(p).Add(new InventoryItem { NameId = RedPotion, Amount = 4, Index = 4 });
        store.Faults.Arm(1);
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveManyAsync([new SaveSnapshot(p)]));
        Assert.Equal(before, await RowsAsync(p));
        await SaveAsync(store, p);
        await AssertStoredAsync(p);
    }

    [Fact] // the connection broke at COMMIT: the server says failed, the database has it; the change is taken back in memory
    public async Task AfterAnUncertainFailureEveryRowIsWritten()
    {
        var p = await WithStorageAsync(5);
        var store = NewStore();
        store.Faults.Arm(1);
        await Assert.ThrowsAnyAsync<Exception>(() => store.SaveManyAsync([new SaveSnapshot(p)]));
        await using (var c = await f.Db.OpenAsync()) // what the lost commit left there
            await c.ExecuteAsync("UPDATE item SET amount = 99 WHERE id = @id", new { id = Box(p)[2].DbId });
        await SaveAsync(store, p);
        await AssertStoredAsync(p);
    }

    [Fact] // two snapshots taken before the first one's Apply (an autosave behind a map change)
    public async Task TwoSnapshotsInFlightWriteEachRowOnce()
    {
        var p = await WithStorageAsync(3);
        var store = NewStore();
        Box(p).Add(new InventoryItem { NameId = RedPotion, Amount = 1, Index = 3 });
        var first = new SaveSnapshot(p);
        Box(p)[3].Amount = 2;
        var second = new SaveSnapshot(p);
        await store.SaveManyAsync([first]);
        await store.SaveManyAsync([second]);
        first.Apply();
        second.Apply();
        Assert.Equal(4, (await RowsAsync(p)).Count);
        await AssertStoredAsync(p);
        Box(p)[3].Amount = 1; // back to what the first one wrote: still a change
        await SaveAsync(store, p);
        await AssertStoredAsync(p);
    }

    [Fact] // the same object comes back after its row was deleted while another one leaves: the count alone would hide it
    public async Task AnItemThatLeftAndCameBackIsStoredAgain()
    {
        var p = await WithStorageAsync(3);
        var store = NewStore();
        var it = Box(p)[1];
        Box(p).Remove(it);
        await SaveAsync(store, p);
        Box(p).Add(it);
        Box(p).RemoveAt(0);
        await SaveAsync(store, p);
        Assert.Equal(2, (await RowsAsync(p)).Count);
        await AssertStoredAsync(p);
    }
}
