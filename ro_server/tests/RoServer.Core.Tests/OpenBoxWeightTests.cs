using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

/// <summary>
/// pc_isUseitem at rathena commit 1c33058 (pc.cpp:6392-6415): a box (item_db Flags.Container, item->flag.group) or an
/// IT_CASH item cannot be opened at open_box_weight_rate (RENEWAL 90, battle.cpp:8392) or with 10 or fewer free slots;
/// RENEWAL sends MSI_PICKUP_FAILED_ITEMCREATE in red.
/// </summary>
public sealed class OpenBoxWeightTests
{
    [Fact]
    public void ItemDbReadsTheContainerFlag()
    {
        Assert.True(TestData.Items.Get("Old_Blue_Box")!.Container); // item_db_usable.yml Flags.Container: true
        Assert.False(TestData.Items.Get("Red_Potion")!.Container);
    }

    [Fact]
    public void ABoxCannotBeOpenedAtTheOpenBoxWeightRate()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var box = env.Data.Items.Get("Old_Blue_Box")!;
        var potion = env.Data.Items.Get("Red_Potion")!;
        Assert.Equal(90, env.Data.Battle.Get("open_box_weight_rate", -1));
        p.Status.MaxWeight = 10000;

        p.Status.Weight = 8999; // 89%
        Assert.True(ItemUse.IsUsable(env.Map, p, box));
        Assert.Empty(client.Of<ZcMsgColor>());

        p.Status.Weight = 9000; // 90%: pc_getpercentweight >= open_box_weight_rate
        Assert.False(ItemUse.IsUsable(env.Map, p, box));
        var msg = Assert.Single(client.Of<ZcMsgColor>());
        Assert.Equal((ItemUse.MsiPickupFailedItemCreate, 0x0000FFu), ((int)msg.MsgId, msg.Color));
        Assert.True(ItemUse.IsUsable(env.Map, p, potion)); // not a box: no weight check here
    }

    [Fact]
    public void ACashItemIsCheckedLikeABox()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var cash = env.Data.Items.Get("PR_Team_Box")!; // Type: Cash without Flags.Container
        Assert.Equal((ItemType.Cash, false), (cash.Type, cash.Container));
        p.Status.MaxWeight = 10000;
        p.Status.Weight = 9500;
        Assert.False(ItemUse.IsUsable(env.Map, p, cash));
        Assert.Single(client.Of<ZcMsgColor>());
        p.Status.Weight = 0;
        Assert.True(ItemUse.IsUsable(env.Map, p, cash));
    }

    [Fact]
    public void ABoxNeedsElevenFreeSlots()
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        var box = env.Data.Items.Get("Old_Blue_Box")!;
        p.Character.InventorySlots = 100;
        for (var i = 0; i < 89; i++) p.Inventory.Add(new InventoryItem { Index = i, NameId = 1201, Amount = 1, Identify = true });
        Assert.True(ItemUse.IsUsable(env.Map, p, box)); // 11 free

        p.Inventory.Add(new InventoryItem { Index = 89, NameId = 1201, Amount = 1, Identify = true });
        Assert.False(ItemUse.IsUsable(env.Map, p, box)); // 10 free: pc_inventoryblank <= 10
        var msg = Assert.Single(client.Of<ZcMsgColor>());
        Assert.Equal(ItemUse.MsiPickupFailedItemCreate, (int)msg.MsgId);
    }
}
