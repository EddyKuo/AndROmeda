// Items/InsertCard.cs against clif_use_card and pc_insert_card, with the real item_db.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class InsertCardTests
{
    private const int Clip = 2607, CreamyCard = 4040, PoringCard = 4001;

    private static (SkillEnv Env, Player Player, FakeClient Client) Setup(params InventoryItem[] bag)
    {
        var env = new SkillEnv();
        var p = env.AddPlayer(10, 10, out var client);
        foreach (var it in bag) p.Inventory.Add(it);
        return (env, p, client);
    }

    private static InventoryItem Item(int index, int nameId, int amount = 1) =>
        new() { Index = index, NameId = nameId, Amount = amount, Identify = true };

    /// <summary>The first item of the db that matches (0 = none).</summary>
    private static int FirstOf(GameData data, Func<ItemData, bool> match) =>
        Enumerable.Range(501, 30_000).FirstOrDefault(id => data.Items.Get(id) is { } d && match(d));

    [Fact]
    public void ACardGoesIntoTheClipAndLeavesTheBag()
    {
        var (env, p, client) = Setup(Item(0, Clip), Item(1, CreamyCard, 2));
        env.Run(() => InsertCard.List(p, env.Data, 3));
        Assert.Equal([2], client.Of<ZcItemcompositionList>().Single().Items.Select(i => (int)i.Index));

        Assert.True(env.Run(() => InsertCard.Insert(p, env.Data, 3, 2)));
        Assert.Equal(CreamyCard, p.Inventory.Single(i => i.NameId == Clip).Cards[0]);
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == CreamyCard).Amount);
        Assert.Equal((2, 3, 0), client.Of<ZcAckItemcomposition>().Select(a => ((int)a.EquipIndex, (int)a.CardIndex, (int)a.Result)).Single());
        Assert.Empty(client.Of<ZcDeleteItemFromBody>()); // the client takes the card out itself

        // the only slot is used: neither offered nor accepted, and the second card stays
        env.Run(() => InsertCard.List(p, env.Data, 3));
        Assert.Single(client.Of<ZcItemcompositionList>());
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, 2)));
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == CreamyCard).Amount);
    }

    [Fact]
    public void TheLastCardIsGoneAfterwards()
    {
        var (env, p, _) = Setup(Item(0, Clip), Item(1, CreamyCard));
        Assert.True(env.Run(() => InsertCard.Insert(p, env.Data, 3, 2)));
        Assert.DoesNotContain(p.Inventory, i => i.NameId == CreamyCard);
    }

    [Fact]
    public void WornUnidentifiedAndCraftedItemsTakeNoCard()
    {
        var worn = Item(0, Clip); worn.Equip = (uint)EquipPos.AccR;
        var unknown = Item(2, Clip); unknown.Identify = false;
        var crafted = Item(3, Clip); crafted.Cards[0] = 0x00FE;
        Refused(worn, unknown, crafted);
    }

    [Fact]
    public void ACardOnlyGoesWhereItBelongs()
    {
        var data = new SkillEnv().Data;
        var weapon = FirstOf(data, d => d.Type == ItemType.Weapon && d.Slots > 0);
        var noSlot = FirstOf(data, d => d.Type == ItemType.Armor && d.Slots == 0 && d.Locations == EquipPos.AccRL);
        Assert.True(weapon > 0 && noSlot > 0);
        Refused(Item(0, weapon), Item(2, noSlot), Item(3, PoringCard));
    }

    /// <summary>The Creamy Card in slot 1 fits none of the items: no list, no insertion, nothing lost.</summary>
    private static void Refused(params InventoryItem[] items)
    {
        var (env, p, client) = Setup([.. items, Item(1, CreamyCard)]);
        env.Run(() => InsertCard.List(p, env.Data, 3));
        foreach (var it in items) Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, it.Index + 2)));
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, 3)));  // into itself
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, 99))); // no such item
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 0, 2)));  // index 0 is below the first client index
        Assert.Empty(client.Of<ZcItemcompositionList>());
        Assert.Empty(client.Of<ZcAckItemcomposition>());
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == CreamyCard).Amount);
        Assert.All(items, it => Assert.DoesNotContain(CreamyCard, it.Cards));
    }

    [Fact]
    public void AShieldCardStaysOutOfWeaponsAndAOneSidedCardOutOfTwoSidedAccessories()
    {
        var data = new SkillEnv().Data;
        var shieldCard = FirstOf(data, d => d.Type == ItemType.Card && d.Locations == EquipPos.HandL);
        var twoHanded = FirstOf(data, d => d.Type == ItemType.Weapon && d.Slots > 0 && d.Locations == EquipPos.Arms);
        Assert.True(shieldCard > 0 && twoHanded > 0);
        var (env, p, _) = Setup(Item(0, twoHanded), Item(1, shieldCard));
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, 2)));

        var oneSided = FirstOf(data, d => d.Type == ItemType.Card && d.Locations is EquipPos.AccR or EquipPos.AccL);
        Assert.NotEqual(0, oneSided);
        (env, p, _) = Setup(Item(0, Clip), Item(1, oneSided));
        Assert.False(env.Run(() => InsertCard.Insert(p, env.Data, 3, 2)));
    }
}
