// item_db Stack limits (2026-12-16 leftovers that need no rAthena run): ADDITEM_STACKLIMIT and the Stack.Inventory /
// Cart / Storage / GuildStorage checks of pc_additem, pc_checkadditem, pc_cart_additem, storage_additem
// (rathena src/map/pc.cpp:5744-5753, 6006-6026, 6602-6631, src/map/storage.cpp:251-267, commit 1c33058). The guild
// storage case is GuildStorageTests.TheGuildStorageStackLimitHoldsTheItemBack.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class StackLimitTests
{
    private const int Ancilla = 12333, Jellopy = 909, Knife = 1201;

    private static readonly Lazy<ItemDb> Stacked = new(() =>
    {
        var dir = Directory.CreateTempSubdirectory("ro-stack-");
        try
        {
            Directory.CreateDirectory(Path.Combine(dir.FullName, "db"));
            // Jellopy: 5 a stack in the cart and both storages, not in the bag; a Knife cannot stack (amount becomes 0)
            File.WriteAllText(Path.Combine(dir.FullName, "db", "item_db.yml"), """
                Header:
                  Type: ITEM_DB
                  Version: 3
                Body:
                  - Id: 909
                    Stack:
                      Amount: 5
                      Cart: true
                      Storage: true
                      GuildStorage: true
                  - Id: 1201
                    Stack:
                      Amount: 3
                      Inventory: true
                """);
            return ItemDb.Load(new RathenaPaths(TestData.Paths.Root, dir.FullName));
        }
        finally
        {
            dir.Delete(recursive: true);
        }
    });

    /// <summary>The real item_db with the Jellopy / Knife stack entries above.</summary>
    public static ItemDb StackedItems() => Stacked.Value;

    [Fact]
    public void ItemDbReadsTheStackFlags()
    {
        var ancilla = TestData.Items.Get(Ancilla)!; // db/re/item_db_usable.yml:8581-8583
        Assert.Equal((3, true, false, false, false),
            (ancilla.StackAmount, ancilla.StackInventory, ancilla.StackCart, ancilla.StackStorage, ancilla.StackGuildStorage));
        var jellopy = StackedItems().Get(Jellopy)!;
        Assert.Equal((5, false, true, true, true),
            (jellopy.StackAmount, jellopy.StackInventory, jellopy.StackCart, jellopy.StackStorage, jellopy.StackGuildStorage));
        // itemdb.cpp:812-815: a non-stackable item gets amount 0 (the flag is still read)
        var knife = StackedItems().Get(Knife)!;
        Assert.Equal((0, true), (knife.StackAmount, knife.StackInventory));
        Assert.Equal(0, TestData.Items.Get(501)!.StackAmount); // no Stack node
    }

    [Fact]
    public void AncillaStopsAtThreeInTheBag()
    {
        var env = new MarketEnv();
        var p = env.AddPlayer(10, 10, out _);
        InventoryItem Item() => new() { NameId = Ancilla, Identify = true };
        // pc.cpp:6006-6009: more than Stack.Amount at once is ADDITEM_STACKLIMIT (7)
        Assert.Equal(AddItemResult.StackLimit, env.Run(() => InventoryOps.Add(p, env.Data, Item(), 4)));
        Assert.Equal(7, (int)AddItemResult.StackLimit);
        Assert.Equal(AddItemResult.Success, env.Run(() => InventoryOps.Add(p, env.Data, Item(), 2)));
        // pc.cpp:6026: on top of the stack it is ADDITEM_OVERAMOUNT (5)
        Assert.Equal(AddItemResult.OverAmount, env.Run(() => InventoryOps.Add(p, env.Data, Item(), 2)));
        Assert.Equal(AddItemResult.Success, env.Run(() => InventoryOps.Add(p, env.Data, Item(), 1)));
        Assert.Equal(3, InventoryOps.Count(p, Ancilla));
        // pc_checkadditem (pc.cpp:5744, 5753): the shops, trade, mail and checkweight see the same limit
        var d = env.Data.Items.Get(Ancilla)!;
        Assert.Equal(ItemViews.AddCheck.OverAmount, ItemViews.CheckAdd(p, d, 1));
        var q = env.AddPlayer(12, 10, out _);
        Assert.Equal(ItemViews.AddCheck.OverAmount, ItemViews.CheckAdd(q, d, 4));
        Assert.Equal(ItemViews.AddCheck.New, ItemViews.CheckAdd(q, d, 3));
    }

    [Fact]
    public void TheCartStackLimitTellsWeightOrCount()
    {
        var env = new MarketEnv(items: StackedItems());
        var p = env.AddPlayer(5, 5, out var client);
        Assert.True(env.Run(() => Cart.Set(env.World, p, 1, requireSkill: false)));
        var it = env.Give(p, Jellopy, 20); // Stack.Inventory is off: 20 fit in the bag
        Assert.Equal(20, it.Amount);
        client.Clear();
        // pc_cart_additem: 6 > 5 is ADDITEM_STACKLIMIT; clif_parse_PutItemToCart answers FAIL_WEIGHT (0) for it
        Assert.False(env.Run(() => Cart.Put(env.World, p, it.Index, 6)));
        Assert.Single(client.Of<ZcAckAdditemToCart>(), a => a.Result == 0);
        Assert.True(env.Run(() => Cart.Put(env.World, p, it.Index, 4)));
        client.Clear();
        // on top of the stack: ADDITEM_OVERAMOUNT, FAIL_COUNT (1)
        Assert.False(env.Run(() => Cart.Put(env.World, p, it.Index, 2)));
        Assert.Single(client.Of<ZcAckAdditemToCart>(), a => a.Result == 1);
        Assert.True(env.Run(() => Cart.Put(env.World, p, it.Index, 1)));
        Assert.Equal(5, CartState.Of(p).Items.Single().Amount);
        Assert.Equal(15, InventoryOps.Count(p, Jellopy));
    }

    [Fact]
    public void TheStorageStackLimitKeepsTheItemInTheBag()
    {
        var env = new MarketEnv(items: StackedItems());
        var p = env.AddPlayer(5, 5, out var client);
        var it = env.Give(p, Jellopy, 9);
        Assert.Equal(0, env.Run(() => Storage.Open(p, env.Data)));
        client.Clear();
        env.Run(() => Storage.Add(env.Map, p, it.Index + 2, 6)); // storage_additem returns 2 (storage.cpp:251-252)
        Assert.Empty(StorageState.Of(p).Items);
        Assert.Equal(9, InventoryOps.Count(p, Jellopy));
        Assert.Empty(client.Of<ZcNotifyPlayerchat>()); // no "This item cannot be stored." for the stack limit
        env.Run(() => Storage.Add(env.Map, p, it.Index + 2, 5));
        env.Run(() => Storage.Add(env.Map, p, it.Index + 2, 1)); // storage.cpp:267
        Assert.Equal(5, Assert.Single(StorageState.Of(p).Items).Amount);
        Assert.Equal(4, InventoryOps.Count(p, Jellopy));
    }
}
