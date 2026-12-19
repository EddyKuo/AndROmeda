// guild_member_withdraw's BOUND_ITEMS step, guild_retrieveitembound (rathena src/map/guild.cpp:1321-1360, commit
// 1c33058), local batch 29. Online: pc_bound_chk(BOUND_GUILD), the members with the guild storage open are closed,
// each item goes through storage_guild_additem (messages, log rows) and pc_delitem(..., 0, 4, LOG_TYPE_GSTORAGE)
// whether it fitted or not, then storage_guild_storageclose. Offline: the storage users are closed, then
// mapif_parse_itembound_retrieve (src/char/int_storage.cpp:270-396) and storage_guild_additem2 (src/map/storage.cpp:
// 794-832). The storage is read when it was not loaded (deviation: rathena's empty max_amount 0 entry drops the items).
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class GuildBoundItemTests
{
    private const int Jellopy = 909, Knife = 1201, RedPotion = 501;

    private static async Task<(GuildTestWorld T, Player A, FakeClient Ca, Player B, FakeClient Cb, int Id)> Guild(int baseId, int storageLv = 1,
        Data.ItemDb? items = null)
    {
        var t = new GuildTestWorld(items);
        var a = t.Online(baseId, out var ca);
        var b = t.Online(baseId + 1, out var cb);
        var id = await t.Create(a, "Bound" + baseId);
        t.Join(a, b, id);
        t.World.Guilds.Read(() => t.World.Guilds.Find(id)!.SkillLv[GuildStorage.GdGuildStorage - Data.GuildDb.SkillBase] = storageLv);
        ca.Clear();
        cb.Clear();
        return (t, a, ca, b, cb, id);
    }

    private static void Put(Player p, int index, int nameId, int amount, byte bound, uint equip = 0) =>
        p.Inventory.Add(new InventoryItem { Index = index, NameId = nameId, Amount = amount, Bound = bound, Identify = true, Equip = equip });

    /// <summary>Opens the storage for who and waits for the load.</summary>
    private static async Task OpenStorage(GuildTestWorld t, Player who, int guildId)
    {
        t.Map.Actor.Post(() => GuildStorage.Open(who, t.World));
        t.Pump();
        await TestWait.Until(() => GuildStorage.IsOpen(who), between: t.Pump);
        Assert.True(GuildStorage.IsOpen(who));
        Assert.NotNull(t.World.Guilds.FindStorage(guildId));
    }

    [Fact]
    public async Task LeavingOnlineMovesTheGuildBoundItemsIntoTheGuildStorage()
    {
        var (t, a, ca, b, cb, id) = await Guild(163001);
        Put(b, 0, Jellopy, 3, 2);
        Put(b, 1, Knife, 1, 2, equip: 2); // worn: pc_delitem unequips it
        Put(b, 2, RedPotion, 4, 0);
        Put(b, 3, RedPotion, 1, 1); // BOUND_ACCOUNT stays
        await OpenStorage(t, a, id); // someone is in guild storage: closed
        ca.Clear();

        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();

        Assert.Equal([2, 3], b.Inventory.Select(i => i.Index).Order().ToArray());
        var dels = cb.Of<ZcDeleteItemFromBody>();
        Assert.Equal([(4, 2, 3), (4, 3, 1)], dels.Select(d => ((int)d.DeleteType, (int)d.Index, (int)d.Count)).ToArray()); // reason 4
        Assert.Equal(2, cb.Of<ZcAddItemToStore>().Count()); // clif_storageitemadded to the member
        Assert.Single(cb.Of<ZcCloseStore>()); // storage_guild_storageclose(sd)
        Assert.False(GuildStorage.IsOpen(a));
        Assert.Single(ca.Of<ZcCloseStore>());

        var box = t.World.Guilds.FindStorage(id)!;
        Assert.False(box.Status);
        Assert.Equal([(Jellopy, 3, 0u), (Knife, 1, 2u)], box.Items.OrderBy(i => i.Index).Select(i => (i.NameId, i.Amount, i.Equip)).ToArray()); // memcpy keeps equip
        Assert.Equal(2, (await t.Storage.LoadAsync(id)).Count); // written with the inventory
        var log = await t.Storage.ReadLogAsync(id, 10);
        Assert.Equal(2, log.Count);
        Assert.All(log, l => Assert.Equal(b.Character.Name, l.Name));
    }

    [Fact]
    public async Task AStorageThatWasNotLoadedIsReadFirst()
    {
        var (t, _, _, b, cb, id) = await Guild(163011);
        var old = new InventoryItem { Index = 0, NameId = Jellopy, Amount = 2, Identify = true };
        t.Storage.Commit(b, new GuildStorageBox { GuildId = id, MaxAmount = 200, Items = { old } }, []);
        Assert.Null(t.World.Guilds.FindStorage(id));
        Put(b, 0, Jellopy, 3, 2);
        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();
        var box = t.World.Guilds.FindStorage(id)!;
        Assert.Equal(200, box.MaxAmount);
        // compare_item: the bound copy is a different item (bound differs), so it takes its own slot
        Assert.Equal([(Jellopy, 2), (Jellopy, 3)], box.Items.OrderBy(i => i.Index).Select(i => (i.NameId, i.Amount)).ToArray());
        Assert.Empty(b.Inventory);
        Assert.Single(cb.Of<ZcCloseStore>());
    }

    [Fact]
    public async Task WithoutAGuildStorageTheItemsAreStillTakenAway()
    {
        var (t, _, _, b, cb, id) = await Guild(163021, storageLv: 0);
        Put(b, 0, Jellopy, 3, 2);
        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();
        Assert.Empty(b.Inventory); // pc_delitem runs whether storage_guild_additem worked or not
        Assert.Empty(t.World.Guilds.FindStorage(id)!.Items);
        Assert.Empty(cb.Of<ZcAddItemToStore>());
        Assert.Single(cb.Of<ZcDeleteItemFromBody>());
    }

    [Fact]
    public async Task WithoutBoundItemsNothingHappens()
    {
        var (t, a, ca, b, cb, id) = await Guild(163031);
        Put(b, 0, Jellopy, 3, 0);
        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();
        Assert.Single(b.Inventory);
        Assert.Empty(cb.Of<ZcCloseStore>());
        Assert.Null(t.World.Guilds.FindStorage(id)); // guild2storage is never reached
    }

    [Fact]
    public async Task AnExpelledOnlineMemberLosesThemToo()
    {
        var (t, a, _, b, cb, id) = await Guild(163041);
        Put(b, 0, Jellopy, 3, 2);
        Assert.True(t.World.Guilds.Expel(a, id, b.AccountId, b.CharId, "out"));
        t.Pump();
        Assert.Empty(b.Inventory);
        Assert.Equal(3, Assert.Single(t.World.Guilds.FindStorage(id)!.Items).Amount);
        Assert.Single(cb.Of<ZcCloseStore>());
    }

    [Fact]
    public async Task AFailedWriteKeepsTheItems()
    {
        var (t, _, _, b, cb, id) = await Guild(163051);
        Put(b, 0, Jellopy, 3, 2);
        t.Storage.FailNext = true;
        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();
        Assert.Equal(3, Assert.Single(b.Inventory).Amount);
        Assert.Empty(t.World.Guilds.FindStorage(id)!.Items);
        Assert.Empty(cb.Of<ZcDeleteItemFromBody>()); // the held packets are dropped
        Assert.Null(b.Character.GuildId); // the member still left
    }

    [Fact]
    public async Task AnUnstorableBoundItemPrintsMsg264AndStillGoes()
    {
        var (t, _, _, b, cb, id) = await Guild(163061);
        b.Inventory.Add(new InventoryItem { Index = 0, NameId = Jellopy, Amount = 1, Bound = 2, Identify = true, ExpireTime = DateTime.UtcNow.AddDays(1) });
        Assert.True(t.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        t.Pump();
        Assert.Empty(b.Inventory);
        Assert.Empty(t.World.Guilds.FindStorage(id)!.Items);
        Assert.Contains(t.Msg(264), GuildTestWorld.Lines(cb)); // This item cannot be stored.
    }

    // ---- offline ---------------------------------------------------------------------------------

    /// <summary>A guild whose second member (charId baseId+1) is not online.</summary>
    private static async Task<(GuildTestWorld T, Player A, FakeClient Ca, int OfflineCid, int OfflineAid, int Id)> GuildWithOffline(int baseId,
        Data.ItemDb? items = null)
    {
        var (t, a, ca, b, _, id) = await Guild(baseId, items: items);
        var (cid, aid) = (b.CharId, b.AccountId);
        t.Map.Actor.Post(() => t.Map.Remove(b, VanishType.OutOfSight));
        t.Pump();
        t.World.Guilds.Logout(b); // unit_free
        t.World.RemoveOnline(b);
        t.Pump();
        await Task.CompletedTask;
        Assert.Null(t.World.OnlineByChar(cid));
        ca.Clear();
        return (t, a, ca, cid, aid, id);
    }

    [Fact]
    public async Task AnOfflineMemberExpelledLeavesTheBoundItemsInTheGuildStorage()
    {
        var (t, a, ca, cid, aid, id) = await GuildWithOffline(163071);
        t.Storage.OfflineInventories[cid] =
        [
            new InventoryItem { Index = 0, NameId = Jellopy, Amount = 2, Bound = 2, Identify = true },
            new InventoryItem { Index = 1, NameId = RedPotion, Amount = 5, Bound = 0, Identify = true },
        ];
        await OpenStorage(t, a, id);
        ca.Clear();
        Assert.True(t.World.Guilds.Expel(a, id, aid, cid, "out"));
        Assert.False(GuildStorage.IsOpen(a)); // closed before the char server is asked
        Assert.Single(ca.Of<ZcCloseStore>());
        await t.World.Guilds.FlushAsync();
        var box = t.World.Guilds.FindStorage(id)!;
        Assert.Equal((Jellopy, 2), box.Items.Select(i => (i.NameId, i.Amount)).Single());
        Assert.Equal(RedPotion, Assert.Single(t.Storage.OfflineInventories[cid]).NameId);
        Assert.Equal(2, (await t.Storage.LoadAsync(id)).Single().Amount);
        Assert.Empty(ca.Of<ZcAddItemToStore>()); // storage_guild_additem2 sends nothing
    }

    [Fact]
    public async Task OfflineTheStorageIsReadAndStacksAreCutToTheLimit()
    {
        // storage_guild_additem2: amount = min(amount, stack.amount - have); Jellopy stacks to 5 in the guild storage here
        var (t, a, _, cid, aid, id) = await GuildWithOffline(163081, StackLimitTests.StackedItems());
        t.Storage.Commit(a, new GuildStorageBox { GuildId = id, MaxAmount = 200, Items = { new InventoryItem { Index = 0, NameId = Jellopy, Amount = 4, Bound = 2, Identify = true } } }, []);
        t.Storage.OfflineInventories[cid] =
        [
            new InventoryItem { Index = 0, NameId = Jellopy, Amount = 3, Bound = 2, Identify = true },
            new InventoryItem { Index = 1, NameId = Jellopy, Amount = 1, Bound = 2, Identify = true, ExpireTime = DateTime.UtcNow.AddDays(1) }, // refused
        ];
        Assert.Null(t.World.Guilds.FindStorage(id));
        Assert.True(t.World.Guilds.Expel(a, id, aid, cid, "out"));
        await t.World.Guilds.FlushAsync();
        var box = t.World.Guilds.FindStorage(id)!;
        Assert.Equal(5, Assert.Single(box.Items).Amount);
        Assert.Empty(t.Storage.OfflineInventories[cid]); // taken from the char either way
    }

    [Fact]
    public async Task AFailedOfflineWriteChangesNothing()
    {
        var (t, a, _, cid, aid, id) = await GuildWithOffline(163091);
        t.Storage.OfflineInventories[cid] = [new InventoryItem { Index = 0, NameId = Jellopy, Amount = 2, Bound = 2, Identify = true }];
        t.Storage.FailNext = true;
        Assert.True(t.World.Guilds.Expel(a, id, aid, cid, "out"));
        await t.World.Guilds.FlushAsync();
        Assert.Empty(t.World.Guilds.FindStorage(id)!.Items);
        Assert.Single(t.Storage.OfflineInventories[cid]);
        Assert.Null(t.World.Guilds.Find(id)!.Members.FirstOrDefault(m => m.CharId == cid));
    }
}
