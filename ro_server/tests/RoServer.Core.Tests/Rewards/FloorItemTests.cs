using RoServer.Core.Battle;
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.Rewards;

public sealed class FloorItemTests
{
    private const int Jellopy = 909;

    private static FloorItem Drop(RewardEnv env, int x, int y, int first = 0, int second = 0, int third = 0, MobData? mob = null) =>
        env.Run(() => FloorItems.Add(env.Map, env.Data, new InventoryItem { NameId = Jellopy, Amount = 1 }, 3, x, y,
            first, second, third, 0, mob, true, Dir.Center, BlType.Pc, new ScriptedRandom()))!;

    [Fact]
    public void NewDropsFallAndPlayersComingIntoSightSeeThem()
    {
        var env = new RewardEnv(TestData.Battle);
        var near = env.AddPlayer(12, 12, out var nearClient);
        var far = env.AddPlayer(40, 10, out var farClient);
        var item = Drop(env, 10, 10);
        Assert.InRange(item.Id, FloorItems.MinFloorItem, FloorItems.MaxFloorItem - 1);
        var fall = Assert.Single(nearClient.Of<ZcItemFallEntry>());
        Assert.Equal(((uint)item.Id, (uint)Jellopy, (short)3, (short)10, (short)10), (fall.Itaid, fall.Itid, fall.Count, fall.X, fall.Y));
        Assert.Equal((ushort)ItemType.Etc, fall.Type);
        Assert.Empty(farClient.Of<ZcItemFallEntry>());

        // Someone arriving next to it gets ZC_ITEM_ENTRY.
        env.AddPlayer(15, 15, out var lateClient, clear: false);
        Assert.Single(lateClient.Of<ZcItemEntry>(), x => x.Aid == item.Id);
        // Walking into sight shows it, walking out removes it.
        env.WalkTo(far, 22, 10);
        var entry = Assert.Single(farClient.Of<ZcItemEntry>());
        Assert.Equal(((uint)item.Id, (ushort)10, (ushort)10, (ushort)3, (byte)1), (entry.Aid, entry.X, entry.Y, entry.Amount, entry.Identify));
        env.WalkTo(far, 40, 10);
        Assert.Contains(farClient.Of<ZcItemDisappear>(), x => x.ItemAid == item.Id);
        Assert.NotNull(near);
    }

    [Fact]
    public void ItemsVanishAfterTheirLifetime()
    {
        var env = new RewardEnv(TestData.Battle);
        env.AddPlayer(12, 12, out var client);
        var item = Drop(env, 10, 10);
        env.Advance(59_999);
        Assert.Same(item, env.Run(() => env.Map.Find(item.Id)));
        env.Advance(1); // flooritem_lifetime 60000
        Assert.Null(env.Run(() => env.Map.Find(item.Id)));
        Assert.Contains(client.Of<ZcItemDisappear>(), x => x.ItemAid == item.Id);
    }

    [Fact]
    public void PickupGivesTheItemAndShowsTheMotion()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(12, 12, out var client);
        var watcher = env.AddPlayer(14, 14, out var watcherClient);
        var item = Drop(env, 10, 10, first: p.CharId);
        Assert.True(env.Run(() => FloorItems.HandlePickup(p, env.Data, item.Id)));
        Assert.Equal(3, InventoryOps.Count(p, Jellopy));
        var ack = Assert.Single(client.Of<ZcItemPickupAck>());
        Assert.Equal(((byte)0, (uint)Jellopy, (ushort)3), (ack.Result, ack.Nameid, ack.Count));
        Assert.Contains(watcherClient.Of<ZcNotifyAct>(), x => x.SrcId == p.Id && x.TargetId == item.Id && x.Type == (byte)DamageType.PickupItem);
        Assert.Contains(watcherClient.Of<ZcItemDisappear>(), x => x.ItemAid == item.Id);
        Assert.Null(env.Run(() => env.Map.Find(item.Id)));
        Assert.NotNull(watcher);
    }

    [Fact]
    public void PickupFailsWhenTooFar()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(13, 10, out var client);
        var item = Drop(env, 10, 10);
        Assert.False(env.Run(() => FloorItems.HandlePickup(p, env.Data, item.Id))); // 3 cells away, pc_takeitem allows 2
        Assert.Equal(FloorItems.PickupFailGeneric, Assert.Single(client.Of<ZcItemPickupAck>()).Result);
        Assert.NotNull(env.Run(() => env.Map.Find(item.Id)));
        Assert.Equal(0, InventoryOps.Count(p, Jellopy));
    }

    [Fact]
    public void PickupFailsWhenOverweightAndTheItemStays()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(11, 10, out var client);
        p.Status.Weight = p.Status.MaxWeight;
        var item = Drop(env, 10, 10);
        Assert.True(env.Run(() => FloorItems.HandlePickup(p, env.Data, item.Id))); // pc_takeitem returns true after clif_additem(fail)
        Assert.Equal((byte)AddItemResult.Overweight, Assert.Single(client.Of<ZcItemPickupAck>()).Result);
        Assert.NotNull(env.Run(() => env.Map.Find(item.Id)));
    }

    [Fact]
    public void LootPriorityWaitsForTheTopAttackers()
    {
        // item_first_get_time 3000, item_second_get_time 2000, item_third_get_time 2000 (conf/battle/drops.conf)
        var env = new RewardEnv(TestData.Battle);
        var a = env.AddPlayer(11, 10, out _);
        var b = env.AddPlayer(10, 11, out _);
        var c = env.AddPlayer(9, 10, out var cClient);
        var item = Drop(env, 10, 10, first: a.CharId, second: b.CharId);
        Assert.Equal(env.Clock.NowMs + 3000, item.FirstGetTick);
        Assert.Equal(env.Clock.NowMs + 5000, item.SecondGetTick);
        Assert.Equal(env.Clock.NowMs + 7000, item.ThirdGetTick);
        Assert.False(env.Run(() => FloorItems.TakeItem(b, env.Data, item)));
        env.Advance(3000);
        Assert.False(env.Run(() => FloorItems.TakeItem(c, env.Data, item))); // others wait for the third time
        Assert.True(env.Run(() => FloorItems.TakeItem(b, env.Data, item)));  // second attacker after the first time
        Assert.Equal(3, InventoryOps.Count(b, Jellopy));

        var item2 = Drop(env, 10, 10, first: a.CharId);
        env.Advance(6999);
        Assert.False(env.Run(() => FloorItems.HandlePickup(c, env.Data, item2.Id)));
        Assert.Equal(FloorItems.PickupFailGeneric, cClient.Of<ZcItemPickupAck>().Last().Result);
        env.Advance(1);
        Assert.True(env.Run(() => FloorItems.HandlePickup(c, env.Data, item2.Id)));
        Assert.NotNull(a);
    }

    [Fact]
    public void BossDropsAreProtectedLonger()
    {
        var env = new RewardEnv(TestData.Battle);
        var boss = TestData.Mobs.All.First(m => m.IsMvp);
        var item = Drop(env, 10, 10, first: 1, mob: boss);
        Assert.Equal(env.Clock.NowMs + 10000, item.FirstGetTick); // mvp_item_first_get_time
        Assert.Equal(env.Clock.NowMs + 22000, item.ThirdGetTick);  // + 10000 + 2000
    }

    [Fact]
    public void ThrowingAnItemPutsItNextToThePlayer()
    {
        var env = new RewardEnv(TestData.Battle);
        var p = env.AddPlayer(20, 20, out var client);
        env.Run(() => Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, env.Data, new InventoryItem { NameId = Jellopy }, 5)));
        var index = p.Inventory.Single().Index;
        client.Clear();
        Assert.True(env.Run(() => FloorItems.Drop(p, env.Data, index, 2, new ScriptedRandom())));
        Assert.Equal(3, InventoryOps.Count(p, Jellopy));
        var ack = Assert.Single(client.Of<ZcItemThrowAck>());
        Assert.Equal(((ushort)(index + 2), (ushort)2), (ack.Index, ack.Count));
        Assert.Empty(client.Of<ZcDeleteItemFromBody>());
        var item = Assert.Single(env.Run(() => env.Map.Units.OfType<FloorItem>().ToList()));
        Assert.Equal(2, item.Amount);
        Assert.Equal(0, item.FirstGetCharId);
        // mirror +1/+1 and rnd_value(1, 2) = 1 for every try: the first try (-1, -1) is free.
        Assert.Equal((19, 19), (item.X, item.Y));

        Assert.False(env.Run(() => FloorItems.Drop(p, env.Data, index, 10)));
        Assert.Equal((ushort)0, client.Of<ZcItemThrowAck>().Last().Count);
    }
}
