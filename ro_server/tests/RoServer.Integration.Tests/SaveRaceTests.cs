// Review C2 (fd9ec6c): two saves of one character whose snapshots were both taken
// before the first save's Apply ran. The second save used to delete the row the first
// one inserted and insert a new one; the first Apply then put the deleted id back on
// the live item, and the next save deleted the surviving row: the item was gone.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Modules.Persistence;
using RoServer.Bootstrap;

namespace RoServer.Integration.Tests;

[Collection(ServerCollection.Name)]
public sealed class SaveRaceTests(ServerFixture f)
{
    private async Task<(Player Live, PlayerStore Store, Db Db, CharStore Chars)> OfflinePlayerAsync()
    {
        var user = "s" + Guid.NewGuid().ToString("N")[..10];
        var aid = await f.Server.Accounts.CreateAsync(user, "secret", 'M', f.Config.PasswordIterations);
        var cid = await f.Server.Chars.CreateAsync(new CharacterRow
        {
            AccountId = aid, CharNum = 0, Name = "S" + user[1..], Str = 5, Agi = 5, Vit = 5, Int = 5, Dex = 5, Luk = 5,
            MaxHp = 40, Hp = 40, MaxSp = 11, Sp = 11, Hair = 1,
            LastMap = "prontera", LastX = 156, LastY = 191, SaveMap = "prontera", SaveX = 156, SaveY = 191, Sex = "M",
        }, [new StartItem(501, 5, 0)]);
        var db = new Db(f.Config.Database);
        var chars = new CharStore(db);
        var store = new PlayerStore(db, chars);
        var p = new Player(new NullClient(), aid, 0, (await chars.GetAsync(cid))!);
        await store.LoadAsync(p);
        return (p, store, db, chars);
    }

    private static async Task<List<InventoryItem>> ReloadAsync(Db db, CharStore chars, Player p)
    {
        var again = new Player(new NullClient(), p.AccountId, 0, (await chars.GetAsync(p.CharId))!);
        await new PlayerStore(db, chars).LoadAsync(again);
        return again.Inventory;
    }

    private static InventoryItem NewItem(Player p, int nameId) =>
        new() { NameId = nameId, Amount = 1, Identify = true, Index = p.Inventory.Count };

    [Fact]
    public async Task SecondSnapshotBeforeFirstApplyKeepsTheItem()
    {
        var (p, store, db, chars) = await OfflinePlayerAsync();
        var sword = NewItem(p, 1201);
        p.Inventory.Add(sword);

        // autosave and map-change save, both taken before either Apply
        var s1 = new SaveSnapshot(p);
        var s2 = new SaveSnapshot(p);
        await store.SaveAsync(s1);
        await store.SaveAsync(s2);
        s1.Apply();
        s2.Apply();
        Assert.NotEqual(0, sword.DbId);

        var s3 = new SaveSnapshot(p);
        await store.SaveAsync(s3);
        s3.Apply();

        var rows = (await ReloadAsync(db, chars, p)).Where(i => i.NameId == 1201).ToList();
        Assert.Single(rows);
        Assert.Equal(sword.DbId, rows[0].DbId);
    }

    [Fact]
    public async Task OverlappingSavesCoalesceAndApplyInAnyOrder()
    {
        var (p, store, db, chars) = await OfflinePlayerAsync();
        var a = NewItem(p, 1201);
        var b = NewItem(p, 2301);
        p.Inventory.Add(a);
        var s1 = new SaveSnapshot(p);
        p.Inventory.Add(b);
        var s2 = new SaveSnapshot(p);
        var s3 = new SaveSnapshot(p);

        await Task.WhenAll(store.SaveAsync(s1), store.SaveAsync(s2), store.SaveAsync(s3));
        // the newest Apply runs first, the oldest last: no stale id may win
        s3.Apply();
        s1.Apply();
        s2.Apply();
        Assert.NotEqual(0, a.DbId);
        Assert.NotEqual(0, b.DbId);

        for (var i = 0; i < 3; i++)
        {
            var s = new SaveSnapshot(p);
            await store.SaveAsync(s);
            s.Apply();
        }
        var loaded = await ReloadAsync(db, chars, p);
        Assert.Equal(a.DbId, Assert.Single(loaded, i => i.NameId == 1201).DbId);
        Assert.Equal(b.DbId, Assert.Single(loaded, i => i.NameId == 2301).DbId);
        Assert.Equal(5, Assert.Single(loaded, i => i.NameId == 501).Amount);
    }

    [Fact]
    public async Task ASaveThatComesAfterTheLogoutDoesNotUndoIt()
    {
        // code review R9-3: an autosave or map change save took its snapshot, the character left (a newer snapshot, then
        // Unload), and only now the older one gets to the store
        var (p, store, _, chars) = await OfflinePlayerAsync();
        p.Character.Zeny = 100;
        var late = new SaveSnapshot(p);
        p.Character.Zeny = 40;
        await store.SaveAsync(new SaveSnapshot(p));
        store.Unload(p.CharId);
        await store.SaveAsync(late);
        Assert.Equal(40, (await chars.GetAsync(p.CharId))!.Zeny);
        await store.SaveManyAsync([late]);
        Assert.Equal(40, (await chars.GetAsync(p.CharId))!.Zeny);

        // the next login goes on from there
        var again = new Player(new NullClient(), p.AccountId, 0, (await chars.GetAsync(p.CharId))!);
        await store.LoadAsync(again);
        again.Character.Zeny = 55;
        await store.SaveAsync(new SaveSnapshot(again));
        Assert.Equal(55, (await chars.GetAsync(p.CharId))!.Zeny);
    }

    private sealed class NullClient : RoServer.Core.IClient
    {
        public void Send(RoServer.Protocol.IPacket packet) { }
        public void Disconnect() { }
    }
}
