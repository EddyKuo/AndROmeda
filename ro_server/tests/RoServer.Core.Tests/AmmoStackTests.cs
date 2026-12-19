// item_data::isStackable (rathena src/map/itemdb.cpp:4932-4942, commit 1c33058): ammo is equipment but stacks,
// and clif_inventorylist (clif.cpp:3082) lists it with the normal items. Found by giving an archer 100 arrows
// in the ro_client acceptance run: each arrow took its own inventory slot.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class AmmoStackTests
{
    [Fact]
    public void AmmoStacksButWeaponsAndPetEggsDoNot()
    {
        var items = TestData.Data().Items;
        Assert.Equal(ItemType.Ammo, items.Get("Arrow")!.Type);
        Assert.True(InventoryOps.IsStackable(items.Get("Arrow")!));
        Assert.True(InventoryOps.IsStackable(items.Get("Red_Gemstone")!));
        Assert.False(InventoryOps.IsStackable(items.Get("Bow")!));
        Assert.False(InventoryOps.IsStackable(items.Get("Cotton_Shirt")!));
    }

    [Fact]
    public void ArrowsAreListedAsOneNormalStack()
    {
        var items = TestData.Data().Items;
        var arrow = items.Get("Arrow")!;
        var list = ItemViews.List([new InventoryItem { NameId = arrow.Id, Amount = 160, Index = 0, Identify = true }], items, 0).ToList();
        var normal = Assert.Single(list.OfType<ZcInventoryItemlistNormal>());
        Assert.Equal(160, Assert.Single(normal.Items).Count);
        Assert.Empty(list.OfType<ZcInventoryItemlistEquip>());
    }
}
