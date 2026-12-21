// Items/EconomyCommit.cs: a change that reports a failure (false) leaves nothing behind, with or without a store.
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class EconomyCommitTests
{
    public static TheoryData<bool> Stores => new() { true, false };

    /// <summary>
    /// "false = nothing changed" is the contract, but a change that failed half-way (an add after a pay) used to keep its
    /// half and send its packets. Now false is treated like a failed write: memory back, held packets dropped.
    /// </summary>
    [Theory]
    [MemberData(nameof(Stores))]
    public void AFailedChangeIsRolledBack(bool withStore)
    {
        var data = M5Data.Data();
        var p = M5Data.Player(out var client);
        p.Status.MaxWeight = int.MaxValue;
        p.Character.Zeny = 1000;
        var store = withStore ? new CountingStore() : null;
        var potion = M5Data.Item("Red_Potion");
        var knife = new InventoryItem { Index = 0, NameId = M5Data.Item("Knife"), Amount = 1, Identify = true };
        p.Inventory.Add(knife);

        var ok = EconomyCommit.Run(store, [p], () =>
        {
            Status.Experience.PayZeny(p, 100);
            knife.Refine = 5;
            InventoryOps.Add(p, data, new InventoryItem { NameId = potion, Identify = true }, 5);
            return false;
        });

        Assert.False(ok);
        Assert.Equal(1000, p.Character.Zeny);
        Assert.Same(knife, Assert.Single(p.Inventory)); // the same object: a caller holding it sees the old state
        Assert.Equal(0, knife.Refine);
        Assert.Equal(0, p.Status.Weight);
        Assert.Empty(client.Of<ZcItemPickupAck>());
        Assert.Equal(0, store?.Commits ?? 0);
    }
}
