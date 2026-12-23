// Code review round 8, R8-1: a storage item is written only when InventoryItem.SameSavedFields says it differs from its
// row, so a field left out of that comparison would never be saved. Every property is changed here in turn.
using RoServer.Core.Items;

namespace RoServer.Core.Tests;

public sealed class SavedFieldsTests
{
    private static InventoryItem Item() => new()
    {
        DbId = 7, Index = 3, NameId = 1201, Amount = 2, Cards = [4001, 0, 0, 0], Options = [new ItemOption { Id = 1, Value = 10, Param = 2 }],
    };

    [Fact]
    public void EveryFieldButTheRowIdAndTheSlotCounts()
    {
        Assert.True(Item().SameSavedFields(Item()));
        foreach (var f in typeof(InventoryItem).GetProperties())
        {
            var other = Item();
            f.SetValue(other, f.GetValue(other) switch
            {
                int[] => new[] { 4001, 0, 0, 4002 },
                ItemOption[] => new ItemOption[] { new() { Id = 1, Value = 10, Param = 2 }, new() },
                bool b => !b,
                byte n => (byte)(n + 1),
                int n => n + 1,
                uint n => n + 1,
                long n => n + 1,
                null when f.PropertyType == typeof(int?) => 5,
                null when f.PropertyType == typeof(DateTime?) => DateTime.UnixEpoch,
                var v => throw new NotSupportedException($"{f.Name}: {v?.GetType()}"), // a new kind of field: say here how to change it
            });
            Assert.Equal(f.Name is nameof(InventoryItem.DbId) or nameof(InventoryItem.Index), Item().SameSavedFields(other));
        }
    }

    [Fact]
    public void EveryPartOfAnOptionCounts()
    {
        foreach (var f in typeof(ItemOption).GetProperties())
        {
            var other = Item();
            f.SetValue(other.Options[0], f.PropertyType == typeof(short) ? (object)(short)99 : (byte)99);
            Assert.False(Item().SameSavedFields(other), f.Name);
        }
    }
}
