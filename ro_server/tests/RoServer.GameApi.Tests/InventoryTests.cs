// A1 for the Inventory group, and A2: a failed Give or Take changes nothing.
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.GameApi.Tests;

public sealed class InventoryTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int RedPotion = 501, Knife = 1201, Jellopy = 909, Emperium = 714;

    private static string State(Core.Units.Player p) =>
        string.Join(",", p.Inventory.OrderBy(i => i.Index).Select(i => $"{i.Index}:{i.NameId}x{i.Amount}")) + $" w{p.Status.Weight}";

    [Fact]
    public void GiveCountTakeAndFindItem()
    {
        var p = _w.AddPlayer("Inv1");
        var ctx = TestWorld.Npc(p);
        var inv = _w.Api.Inventory;
        Assert.Equal(ResultCode.Ok, inv.Give(ctx, new ItemAmount(RedPotion, 3)).Code);
        Assert.Equal(ResultCode.Ok, inv.Give(ctx, new ItemAmount(RedPotion, 2)).Code);
        Assert.Equal(5, inv.Count(ctx, RedPotion).Value);
        Assert.Single(p.Inventory); // stacked
        Assert.Equal(ResultCode.Ok, inv.Give(ctx, new ItemAmount(Knife, 2)).Code);
        Assert.Equal(3, p.Inventory.Count); // equipment does not stack
        Assert.Equal(ResultCode.Ok, inv.Take(ctx, new ItemAmount(RedPotion, 4)).Code);
        Assert.Equal(1, inv.Count(ctx, RedPotion).Value);
        Assert.Equal(RedPotion, inv.FindItem(ctx, "Red_Potion").Value);
        Assert.Equal(Knife, inv.FindItem(ctx, "1201").Value);
        Assert.Equal(ResultCode.NotFound, inv.FindItem(ctx, "No_Such_Item").Code);
    }

    /// <summary>buildin_delitem_search: a quest that takes a Knife leaves the one in the hand and the carded one.</summary>
    [Fact]
    public void AScriptTakesThePlainItemFirst()
    {
        var p = _w.AddPlayer("Inv3");
        var ctx = TestWorld.Npc(p);
        var inv = _w.Api.Inventory;
        Assert.True(inv.Give(ctx, new ItemAmount(Knife, 4)).Ok);
        var knives = p.Inventory.OrderBy(i => i.Index).ToList();
        knives[0].Equip = 2;
        knives[1].Refine = 7;
        knives[2].Cards[0] = 4001;
        Assert.True(inv.Take(ctx, new ItemAmount(Knife, 1)).Ok);
        Assert.Equal(knives.Take(3).Select(i => i.Index), p.Inventory.Select(i => i.Index).Order());
        Assert.True(inv.Take(ctx, new ItemAmount(Knife, 1)).Ok); // only better ones left: by their slot
        Assert.Equal(knives.Skip(1).Take(2).Select(i => i.Index), p.Inventory.Select(i => i.Index).Order());
    }

    [Fact]
    public void ARentedItemDoesNotCount()
    {
        var p = _w.AddPlayer("Inv4"); // script_countitem_sub (script.cpp:7147-7155)
        var ctx = TestWorld.Npc(p);
        Assert.True(_w.Api.Inventory.Give(ctx, new ItemAmount(Knife, 2)).Ok);
        p.Inventory[0].ExpireTime = DateTime.UtcNow.AddHours(1);
        Assert.Equal(1, _w.Api.Inventory.Count(ctx, Knife).Value);
    }

    [Fact]
    public void FailuresLeaveTheInventoryUnchanged()
    {
        var p = _w.AddPlayer("Inv2");
        var ctx = TestWorld.Npc(p);
        var inv = _w.Api.Inventory;
        Assert.True(inv.Give(ctx, new ItemAmount(Jellopy, 10)).Ok);
        var before = State(p);
        Assert.Equal(ResultCode.NotEnoughItems, inv.Take(ctx, new ItemAmount(Jellopy, 11)).Code);
        Assert.Equal(ResultCode.NotFound, inv.Give(ctx, new ItemAmount(999_999, 1)).Code);
        Assert.Equal(ResultCode.InvalidArgument, inv.Give(ctx, new ItemAmount(Jellopy, 0)).Code);
        Assert.Equal(ResultCode.InvalidArgument, inv.Take(ctx, new ItemAmount(Jellopy, -1)).Code);
        // Emperium weighs 100 (10.0); max weight here is 20000 + 1 * 300
        Assert.Equal(ResultCode.Overweight, inv.Give(ctx, new ItemAmount(Emperium, 1000)).Code);
        Assert.Equal(ResultCode.Overweight, inv.Give(ctx, new ItemAmount(Knife, 500)).Code);
        Assert.Equal(before, State(p));
        Assert.Equal(ResultCode.NoSubject, inv.Count(ctx with { Subject = 0 }, Jellopy).Code);
    }

    // Review I13: a huge amount of a non-stackable item is refused by the limit checks before anything is
    // allocated (it used to build an int[amount] first: ~8 GB and OutOfMemoryException on the map actor).
    [Fact]
    public void HugeNonStackableGiveIsRefusedBeforeAllocating()
    {
        var p = _w.AddPlayer("Inv5");
        var ctx = TestWorld.Npc(p);
        var before = State(p);
        var allocated = GC.GetTotalAllocatedBytes();
        Assert.Equal(ResultCode.Overweight, _w.Api.Inventory.Give(ctx, new ItemAmount(Knife, 2_000_000_000)).Code);
        Assert.Equal(ResultCode.Overweight, _w.Api.Inventory.Give(ctx, new ItemAmount(Knife, int.MaxValue)).Code);
        Assert.True(GC.GetTotalAllocatedBytes() - allocated < 512L * 1024 * 1024);
        Assert.Equal(before, State(p));
        // within the weight limit but over the free slots
        var free = p.Character.InventorySlots - p.Inventory.Count;
        p.Status.MaxWeight = int.MaxValue;
        Assert.Equal(ResultCode.InventoryFull, _w.Api.Inventory.Give(ctx, new ItemAmount(Knife, free + 1)).Code);
        Assert.Equal(before, State(p));
    }

    [Fact]
    public void CheckWeightCountsWeightAndSlots()
    {
        var p = _w.AddPlayer("Inv3");
        var ctx = TestWorld.Npc(p);
        var ok = _w.Api.Inventory.CheckWeight(ctx, [new ItemAmount(Jellopy, 10)]).Value!;
        Assert.True(ok.Fits);
        Assert.Equal(20300, ok.MaxWeight);
        Assert.False(_w.Api.Inventory.CheckWeight(ctx, [new ItemAmount(Emperium, 500)]).Value!.Fits);
        Assert.Equal(ResultCode.NotFound, _w.Api.Inventory.CheckWeight(ctx, [new ItemAmount(1, 1)]).Code);
    }

    [Fact]
    public void ScriptsCannotGiveWithoutPermissionAndObserversCannotGive()
    {
        var p = _w.AddPlayer("Inv4");
        var observer = new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId);
        Assert.Equal(ResultCode.NotPermitted, _w.Api.Inventory.Give(observer, new ItemAmount(Jellopy, 1)).Code);
        Assert.Equal(ResultCode.Ok, _w.Api.Inventory.Count(observer, Jellopy).Code);
    }
}

public sealed class EquipTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    [Fact]
    public async Task EquipAndUnequipChangeStatusAndLook()
    {
        var p = _w.AddPlayer("Eq1");
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(1201, 1)).Ok); // Knife: ATK 17
        var map = _w.World.Map("prontera")!;
        var knife = p.Inventory.Single(i => i.NameId == 1201);
        var before = p.Status.RightAtk;
        await map.Actor.Ask(() => InventoryOps.Equip(p, _w.World.Data, knife.Index, 2));
        Assert.Equal(2u, knife.Equip);
        Assert.Equal(before + 17, p.Status.RightAtk);
        // the look is the item id, the char row keeps the weapon type (pc_calcweapontype, pc.cpp:1513-1560; look59)
        Assert.Equal((1201, 1), (p.WeaponLook, p.Character.Weapon)); // W_DAGGER
        var sent = ((FakeClient)p.Client).Sent;
        lock (sent) Assert.Contains(sent, x => x is RoServer.Protocol.ZcReqWearEquipAck { Result: 0, WearLocation: 2 });
        lock (sent) Assert.Contains(sent, x => x is RoServer.Protocol.ZcParChange { VarId: 42 }); // SP_ATK2
        await map.Actor.Ask(() => InventoryOps.Unequip(p, _w.World.Data, knife));
        Assert.Equal(0u, knife.Equip);
        Assert.Equal(before, p.Status.RightAtk);
        Assert.Equal((0, 0), (p.WeaponLook, p.Character.Weapon));
        // wrong slot: a knife cannot go on the head
        await map.Actor.Ask(() => InventoryOps.Equip(p, _w.World.Data, knife.Index, 256));
        Assert.Equal(0u, knife.Equip);
        lock (sent) Assert.Contains(sent, x => x is RoServer.Protocol.ZcReqWearEquipAck { Result: 2 });
    }
}
