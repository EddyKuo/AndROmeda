// Item reform and Laphine synthesis / upgrade against the real rAthena tables (db/re/item_reform.yml,
// laphine_synthesis.yml, laphine_upgrade.yml, item_group_db.yml, item_randomopt_group.yml).
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.ItemUi;

/// <summary>rnd_value always picks the low end: chances pass, the first entry is picked, values are minimal.</summary>
public sealed class LowRandom : IRandom
{
    public int Next(int maxExclusive) => 0;
    public int Between(int min, int max) => min;
}

/// <summary>rnd_value always picks the high end: every chance roll fails (1..10000 &gt; chance).</summary>
public sealed class HighRandom : IRandom
{
    public int Next(int maxExclusive) => maxExclusive - 1;
    public int Between(int min, int max) => max;
}

public sealed class FailingStore : IEconomyStore
{
    public void Commit(IReadOnlyList<Player> players) => throw new InvalidOperationException("db down");
}

public static class ItemUiData
{
    private static readonly Lazy<ItemUiDb> _ui = new(() =>
    {
        var options = RandomOptionDb.Load(TestData.Paths);
        return new ItemUiDb
        {
            RandomOptions = options,
            Reforms = ItemReformDb.Load(TestData.Paths, TestData.Items, options),
            Laphine = LaphineDb.Load(TestData.Paths, TestData.Items, options),
        };
    });

    public static ItemUiDb Ui => _ui.Value;

    public static GameData Data { get; } = new()
    {
        Items = TestData.Items, Maps = new Dictionary<string, MapCells>(), Jobs = TestData.Jobs, Refine = TestData.Refine,
        Battle = TestData.Battle, Status = TestData.Status, AttrFix = TestData.AttrFix, SizeFix = TestData.SizeFix,
        StatPoints = TestData.StatPoints, LevelPenalty = TestData.LevelPenalty, Mobs = TestData.Mobs, ItemUi = Ui, ItemGroups = Ui.Laphine.Groups,
    };

    public static int Id(string aegis) => TestData.Items.Get(aegis)!.Id;

    private static int _aid = 2_300_000;

    public static Player NewPlayer(out FakeClient client)
    {
        var aid = Interlocked.Increment(ref _aid);
        client = new FakeClient();
        var p = new Player(client, aid, 0, new CharacterRow { CharId = aid - 2_000_000, AccountId = aid, Name = "U" + aid, LastMap = "test" });
        p.Status.MaxWeight = 1_000_000;
        return p;
    }

    /// <summary>Adds a stack and returns its server index.</summary>
    public static int Give(Player p, string aegis, int amount = 1, byte refine = 0)
    {
        Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, Data, new InventoryItem { NameId = Id(aegis), Refine = refine }, amount));
        return p.Inventory.Last(i => i.NameId == Id(aegis)).Index;
    }
}

public sealed class ReformLaphineTests
{
    private static GameData Data => ItemUiData.Data;
    private static int Id(string a) => ItemUiData.Id(a);

    [Fact]
    public void TablesLoadFromRathena()
    {
        var ui = ItemUiData.Ui;
        var reform = ui.Reforms.Find(Id("IDTest_Special"))!;
        var knife = reform.BaseItems[Id("Avd_Knife")];
        Assert.Equal((1, 5, Id("Tsurugi_"), 3), (knife.MinimumRefine, knife.MaximumRefine, knife.ResultItemId, knife.RefineChange));
        Assert.Equal(10, knife.Materials[Id("Jellopy")]);
        var circlet = reform.BaseItems[Id("C_Valkyrie_Circlet")];
        Assert.False(circlet.CardsAllowed);
        Assert.True(circlet.ClearSlots && circlet.RemoveEnchantgrade);
        Assert.Equal("Group_0", circlet.RandomOptionGroup!.Name);

        var synth = ui.Laphine.FindSynthesis(Id("Shadow_Mix_Recipe"))!;
        Assert.Equal(3, synth.RequiredRequirements);
        Assert.Equal(1, synth.Requirements[Id("S_Physical_Earring")]);
        Assert.Equal(ui.Laphine.Groups.Id("SHADOW_EXCHANGE_BOX"), synth.RewardGroupId);
        Assert.NotNull(ui.Laphine.Groups.Get(synth.RewardGroupId));

        var up = ui.Laphine.FindUpgrade(Id("Ein_Ddbox"))!;
        Assert.Contains(Id("Ein_BHSWORD"), up.TargetItemIds);
        Assert.Equal("EIN_DDBOX", up.RandomOptionGroup!.Name);
        Assert.Equal(7, ui.Laphine.FindUpgrade(Id("Metal_Rifine_Ticket"))!.ResultRefine);
    }

    // ---- reform ----

    [Fact]
    public void ReformTurnsTheBaseItemIntoTheResultAndTakesMaterialsAndTheReformItem()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var knife = ItemUiData.Give(p, "Avd_Knife", refine: 3);
        ItemUiData.Give(p, "Jellopy", 15);
        var ticket = ItemUiData.Give(p, "IDTest_Special");
        ItemReformPort.Open(p, Id("IDTest_Special"), ticket);
        Assert.Equal(Id("IDTest_Special"), Assert.Single(client.Of<ZcOpenReformUi>()).Itid);
        client.Clear();

        var r = ItemReformPort.Start(p, Data, new LowRandom(), null, Id("IDTest_Special"), knife);

        Assert.Equal(ReformOutcome.Success, r);
        var it = p.Inventory.Single(i => i.Index == knife);
        Assert.Equal((Id("Tsurugi_"), (byte)6), (it.NameId, it.Refine));
        Assert.Equal(5, InventoryOps.Count(p, Id("Jellopy")));
        Assert.Equal(0, InventoryOps.Count(p, Id("IDTest_Special")));
        Assert.Equal((short)(knife + 2), Assert.Single(client.Of<ZcItemReformAck>()).Index);
        Assert.Contains(client.Of<ZcItemPickupAck>(), a => a.Nameid == (uint)Id("Tsurugi_"));
        Assert.Equal(0, ItemUiState.Of(p).ItemReform); // the client closes the window on success
        Assert.Equal(InventoryOps.Weight(p, TestData.Items), p.Status.Weight);
    }

    [Fact]
    public void ReformWithoutMaterialsOrOutOfRangeChangesNothing()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var knife = ItemUiData.Give(p, "Avd_Knife", refine: 3);
        ItemUiData.Give(p, "Jellopy", 9);
        Assert.Equal(ReformOutcome.Ignored, ItemReformPort.Start(p, Data, new LowRandom(), null, Id("IDTest_Special"), knife)); // not open
        ItemReformPort.Open(p, Id("IDTest_Special"), -1);
        Assert.Equal(ReformOutcome.NotEnoughMaterials, ItemReformPort.Start(p, Data, new LowRandom(), null, Id("IDTest_Special"), knife));
        var high = ItemUiData.Give(p, "Avd_Knife", refine: 6);
        ItemUiData.Give(p, "Jellopy", 1);
        Assert.Equal(ReformOutcome.Ignored, ItemReformPort.Start(p, Data, new LowRandom(), null, Id("IDTest_Special"), high, out var why));
        Assert.Equal(ItemReformPort.Check.BadBase, why);
        Assert.Equal(ReformOutcome.Ignored, ItemReformPort.Start(p, Data, new LowRandom(), null, Id("Ein_Ddbox"), knife)); // item mismatch
        Assert.All(p.Inventory.Where(i => i.NameId == Id("Avd_Knife")), i => Assert.NotEqual(0, i.Refine));
        Assert.Empty(client.Of<ZcItemReformAck>());
    }

    [Fact]
    public void ReformAppliesTheGroupClearsCardsAndGrade()
    {
        var p = ItemUiData.NewPlayer(out _);
        var idx = ItemUiData.Give(p, "C_Valkyrie_Circlet");
        var it = p.Inventory.Single(i => i.Index == idx);
        it.EnchantGrade = 2;
        it.Options = [new ItemOption { Id = 1, Value = 100 }];
        ItemReformPort.Open(p, Id("IDTest_Special"), -1);
        Assert.Equal(ReformOutcome.Success, ItemReformPort.Start(p, Data, new LowRandom(), null, Id("IDTest_Special"), idx));
        Assert.Equal(Id("Club_"), it.NameId);
        Assert.Equal(2, it.Refine);         // ChangeRefine 2
        Assert.Equal(0, it.EnchantGrade);   // RemoveEnchantgrade
        Assert.Empty(it.Options);           // Group_0 is empty: removes the options
    }

    [Fact]
    public void ReformRollsBackWhenTheWriteFails()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var knife = ItemUiData.Give(p, "Avd_Knife", refine: 3);
        ItemUiData.Give(p, "Jellopy", 10);
        ItemReformPort.Open(p, Id("IDTest_Special"), -1);
        client.Clear();
        Assert.Equal(ReformOutcome.WriteFailed, ItemReformPort.Start(p, Data, new LowRandom(), new FailingStore(), Id("IDTest_Special"), knife));
        Assert.Equal(Id("Avd_Knife"), p.Inventory.Single(i => i.Index == knife).NameId);
        Assert.Equal(10, InventoryOps.Count(p, Id("Jellopy")));
        Assert.Empty(client.Sent);
        Assert.Equal(Id("IDTest_Special"), ItemUiState.Of(p).ItemReform);
    }

    // ---- synthesis ----

    private static (Player P, FakeClient C, List<(int, int)> Items, int Recipe) Synthesis()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var items = new List<(int, int)>
        {
            (ItemUiData.Give(p, "S_Physical_Earring"), 1), (ItemUiData.Give(p, "S_Physical_Weapon"), 1), (ItemUiData.Give(p, "S_Physical_Pendant"), 1),
        };
        var recipe = ItemUiData.Give(p, "Shadow_Mix_Recipe");
        Laphine.OpenSynthesis(p, ItemUiData.Ui.Laphine.FindSynthesis(Id("Shadow_Mix_Recipe"))!, fromItem: true);
        Assert.Equal((uint)Id("Shadow_Mix_Recipe"), Assert.Single(client.Of<ZcRandomCombineItemUiOpen>()).ItemId);
        client.Clear();
        return (p, client, items, recipe);
    }

    [Fact]
    public void SynthesisTakesTheMaterialsAndTheRecipeAndGivesAnItemOfTheGroup()
    {
        var (p, client, items, _) = Synthesis();
        var r = Laphine.Synthesis(p, Data, new SeededRandom(7), null, Id("Shadow_Mix_Recipe"), items);
        Assert.Equal(LaphineOutcome.Success, r);
        Assert.Equal(0, InventoryOps.Count(p, Id("Shadow_Mix_Recipe")));
        var group = ItemUiData.Ui.Laphine.Groups.Get(ItemUiData.Ui.Laphine.FindSynthesis(Id("Shadow_Mix_Recipe"))!.RewardGroupId)!;
        var rewardIds = group.SubGroups.Values.SelectMany(s => s.Data.Values).Select(e => e.NameId).ToHashSet();
        Assert.NotEmpty(p.Inventory);                                    // the materials and the recipe are gone,
        Assert.All(p.Inventory, i => Assert.Contains(i.NameId, rewardIds)); // only the reward is left
        Assert.Equal((short)LaphineSynthesisResult.Success, Assert.Single(client.Of<ZcAckRandomCombineItem>()).Result);
    }

    [Fact]
    public void SynthesisRejectsWrongCountsItemsAndAmounts()
    {
        var (p, client, items, recipe) = Synthesis();
        Assert.Equal(LaphineOutcome.Ignored, Laphine.Synthesis(p, Data, new LowRandom(), null, Id("Shadow_Mix_Recipe"), items.Take(2).ToList()));
        Assert.Equal(LaphineOutcome.Ignored, Laphine.Synthesis(p, Data, new LowRandom(), null, Id("Shadow_Mix_Recipe"), [items[0], items[0], items[1]]));
        Assert.Equal(LaphineOutcome.ItemRejected, Laphine.Synthesis(p, Data, new LowRandom(), null, Id("Shadow_Mix_Recipe"), [items[0], items[1], (recipe, 1)]));
        Assert.Equal(LaphineOutcome.NotEnough, Laphine.Synthesis(p, Data, new LowRandom(), null, Id("Shadow_Mix_Recipe"), [items[0], items[1], (items[2].Item1, 2)]));
        Assert.Equal([(short)7, (short)5], client.Of<ZcAckRandomCombineItem>().Select(a => a.Result));
        Assert.Equal(4, p.Inventory.Count); // nothing taken
        Laphine.CloseSynthesis(p);
        Assert.Equal(LaphineOutcome.Ignored, Laphine.Synthesis(p, Data, new LowRandom(), null, Id("Shadow_Mix_Recipe"), items));
    }

    // ---- upgrade ----

    [Fact]
    public void UpgradeAppliesTheRandomOptionGroupAndConsumesTheTicket()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var sword = ItemUiData.Give(p, "Ein_BHSWORD");
        ItemUiData.Give(p, "Ein_Ddbox");
        Laphine.OpenUpgrade(p, ItemUiData.Ui.Laphine.FindUpgrade(Id("Ein_Ddbox"))!, fromItem: true);
        client.Clear();

        Assert.Equal(LaphineOutcome.Success, Laphine.Upgrade(p, Data, new LowRandom(), null, Id("Ein_Ddbox"), sword));

        var it = p.Inventory.Single(i => i.Index == sword);
        var group = ItemUiData.Ui.RandomOptions.Group("EIN_DDBOX")!;
        var first = group.Slots[0][0];
        Assert.Equal(((short)first.Id, (short)first.MinValue), (it.Options[0].Id, it.Options[0].Value)); // VAR_ATTPOWER 5
        Assert.True(it.Options.Length >= group.Slots.Count);
        Assert.Equal(0, InventoryOps.Count(p, Id("Ein_Ddbox")));
        var preview = Assert.Single(client.Of<ZcChangeItemOption>());
        Assert.Equal(it.Options[0].Value, preview.OptionData[0].Value);
        Assert.Equal((ushort)0, Assert.Single(client.Of<ZcAckRandomUpgradeItem>()).Result);
        Assert.Contains(client.Of<ZcDeleteItemFromBody>(), d => d.Index == sword + 2);
    }

    [Fact]
    public void UpgradeWithResultRefineAndRejections()
    {
        var p = ItemUiData.NewPlayer(out var client);
        var katar = ItemUiData.Give(p, "Metal_Katar", refine: 2);
        ItemUiData.Give(p, "Metal_Rifine_Ticket", 2);
        var upgrade = ItemUiData.Ui.Laphine.FindUpgrade(Id("Metal_Rifine_Ticket"))!;
        Assert.Equal(LaphineOutcome.Ignored, Laphine.Upgrade(p, Data, new LowRandom(), null, upgrade.ItemId, katar)); // not open
        Laphine.OpenUpgrade(p, upgrade, fromItem: true);
        var wrong = ItemUiData.Give(p, "Ein_BHSWORD");
        Assert.Equal(LaphineOutcome.ItemRejected, Laphine.Upgrade(p, Data, new LowRandom(), null, upgrade.ItemId, wrong));
        Assert.Equal((ushort)1, Assert.Single(client.Of<ZcAckRandomUpgradeItem>()).Result);
        Assert.Equal(LaphineOutcome.Success, Laphine.Upgrade(p, Data, new HighRandom(), null, upgrade.ItemId, katar));
        Assert.Equal(7, p.Inventory.Single(i => i.Index == katar).Refine);
        Assert.Equal(1, InventoryOps.Count(p, upgrade.ItemId));
    }

    [Fact]
    public void ItemGroupSharedPoolGivesEveryEntryOncePerRound()
    {
        var groups = ItemUiData.Ui.Laphine.Groups;
        var sub = new ItemSubGroup { Algorithm = GroupAlgorithm.SharedPool };
        sub.Data[0] = new ItemGroupEntry { NameId = 1, Rate = 2 };
        sub.Data[1] = new ItemGroupEntry { NameId = 2, Rate = 1 };
        sub.TotalRate = 3;
        var rnd = new SeededRandom(3);
        var got = Enumerable.Range(0, 3).Select(_ => ItemGroupDb.RandomEntry(sub, rnd)!.NameId).Order().ToList();
        Assert.Equal([1, 1, 2], got);
        Assert.Equal(0, sub.TotalGiven); // reset after the pool ran out
        Assert.True(groups.Count > 100);
    }
}
