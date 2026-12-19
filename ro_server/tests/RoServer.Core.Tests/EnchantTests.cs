// item_enchant.yml / enchantgrade.yml loading (real rAthena files), the enchant window and enchant grade rules with a
// scripted random (Items/ItemEnchant.cs, Items/EnchantGrade.cs), and the grade's refine bonus in status_calc_pc.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Units;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public sealed class EnchantTests
{
    private sealed class Client : IClient
    {
        public List<IPacket> Sent { get; } = [];
        public void Send(IPacket p) => Sent.Add(p);
        public void Disconnect() { }
    }

    /// <summary>Hands out the queued values in order (Next and Between alike); 0 / min when empty.</summary>
    private sealed class Script(params int[] values) : IRandom
    {
        private readonly Queue<int> _q = new(values);
        public int Calls { get; private set; }
        public int Next(int maxExclusive) { Calls++; return _q.Count > 0 ? _q.Dequeue() : 0; }
        public int Between(int min, int max) { Calls++; return _q.Count > 0 ? _q.Dequeue() : min; }
    }

    private sealed class FailingStore : IEconomyStore
    {
        public void Commit(IReadOnlyList<Player> players) => throw new InvalidOperationException("db down");
    }

    private static readonly Lazy<ItemEnchantDb> _enchants = new(() => ItemEnchantDb.Load(TestData.Paths, TestData.Items));
    private static readonly Lazy<EnchantGradeDb> _grades = new(() => EnchantGradeDb.Load(TestData.Paths, TestData.Items));

    private static World.GameData Data()
    {
        var status = TestData.Status;
        status.EnchantGrades = _grades.Value;
        return new()
        {
            Items = TestData.Items, Maps = new Dictionary<string, MapCells>(), Jobs = TestData.Jobs, Refine = TestData.Refine, Battle = TestData.Battle,
            Status = status, AttrFix = TestData.AttrFix, SizeFix = TestData.SizeFix, StatPoints = TestData.StatPoints, LevelPenalty = TestData.LevelPenalty,
            ItemUi = new ItemUiDb { Enchants = _enchants.Value, EnchantGrades = _grades.Value },
        };
    }

    private const int GrayWSuits = 450177, Amethyst = 1000405, EtelSkyblue = 1000325, BlessedEtelDust = 1000337;
    private const int WitchsWhiteShirt = 15282, DestructionAxe = 1341;

    private static (Player P, Client C) Player(int zeny, params InventoryItem[] items)
    {
        var c = new Client();
        var row = new CharacterRow { Class = 0, BaseLevel = 99, JobLevel = 1, Str = 90, Agi = 1, Vit = 1, Int = 1, Dex = 1, Luk = 1, Zeny = zeny, Name = "Enc" };
        var p = new Player(c, 1, 0, row);
        var i = 0;
        foreach (var it in items) { it.Index = i++; p.Inventory.Add(it); }
        p.Status = TestData.Status.Calc(p);
        p.Status.Weight = InventoryOps.Weight(p, TestData.Items);
        return (p, c);
    }

    private static InventoryItem Item(int id, int amount = 1, int refine = 0, int grade = 0) =>
        new() { NameId = id, Amount = amount, Refine = (byte)refine, EnchantGrade = (byte)grade };

    private static string State(Player p) => $"z{p.Character.Zeny} " + string.Join(",", p.Inventory.OrderBy(i => i.Index)
        .Select(i => $"{i.Index}:{i.NameId}x{i.Amount}r{i.Refine}g{i.EnchantGrade}[{string.Join("/", i.Cards)}]"));

    // ---- data ----

    [Fact]
    public void ItemEnchantDbLoadsTheRenewalEntries()
    {
        var db = _enchants.Value;
        Assert.True(db.Count > 100, $"{db.Count} entries");
        var e = db.Find(1)!;
        Assert.Equal([GrayWSuits, 450178], e.TargetItemIds);
        Assert.Equal(7, e.MinimumRefine);
        Assert.Equal([3, 2, 1], e.Order);
        Assert.Equal(100000, e.ResetChance);
        Assert.Equal(100000, e.ResetZeny);
        Assert.Equal(25, e.ResetMaterials[Amethyst]);
        var slot3 = e.Slots[3];
        Assert.Equal(100000, slot3.NormalZeny);
        Assert.Equal(15, slot3.NormalMaterials[Amethyst]);
        Assert.Equal(100000, slot3.NormalChance); // default
        Assert.Equal(TestData.Items.Get("Wolf_Orb_Str_1")!.Id, slot3.Normal[0].Enchants[0].ItemId);
        Assert.Equal(9900, slot3.Normal[0].Enchants[0].Chance);
        Assert.Null(db.Find(999_999));
    }

    [Fact]
    public void EnchantGradeDbLoadsChancesOptionsAndCatalyst()
    {
        var db = _grades.Value;
        var shirt = TestData.Items.Get(WitchsWhiteShirt)!;
        Assert.True(shirt.Gradable);
        Assert.Equal(2, shirt.ArmorLevel);
        var none = db.Next(shirt, 0)!;
        Assert.Equal(7000, none.Chances[11]);
        Assert.Equal(0, none.Chances[8]);
        Assert.Equal(10, none.Bonus);
        Assert.Equal(BlessedEtelDust, none.CatalystItem);
        Assert.Equal(1, none.CatalystAmountPerStep);
        Assert.Equal(10, none.CatalystMaximumSteps);
        Assert.Equal(100, none.CatalystChanceIncrease);
        Assert.Equal(EtelSkyblue, none.Options[0].Item);
        Assert.Equal(175000, none.Options[0].Zeny);
        Assert.Equal(10000, none.Options[0].BreakingRate);
        Assert.Equal(5, none.Options[1].Amount);
        Assert.True(none.AnnounceSuccess);
        Assert.False(none.AnnounceFail);
        Assert.Same(none, db.Current(shirt, 1));
        Assert.Null(db.Current(shirt, 0));
        Assert.Null(db.Next(shirt, 4)); // A is the last grade
        Assert.Null(db.Levels(TestData.Items.Get(501)!)); // a potion
    }

    // ---- enchant window ----

    [Fact]
    public void OpenNeedsLessThanSeventyPercentWeight()
    {
        var (p, c) = Player(0);
        Assert.True(ItemEnchant.Open(p, 1));
        Assert.Equal(1, ItemUiState.Of(p).ItemEnchantIndex);
        Assert.Equal(ItemEnchant.OutUiEnchant, ((ZcUiOpenV3)c.Sent[^1]).UiType);
        Assert.Equal(1UL, ((ZcUiOpenV3)c.Sent[^1]).Data);
        p.Status.Weight = p.Status.MaxWeight * 7 / 10;
        Assert.False(ItemEnchant.Open(p, 1));
        Assert.Equal(ItemEnchant.MsiEnchantFailedOverWeight, ((ZcMsgColor)c.Sent[^1]).MsgId);
        Assert.Equal(0, ItemUiState.Of(p).ItemEnchantIndex);
        // pc_getpercentweight (clif.cpp:24501): max(max_weight, 1), and the uint32 of a weight below 0
        p.Status.Weight = 1;
        p.Status.MaxWeight = 0;
        Assert.False(ItemEnchant.Open(p, 1));
        p.Status.MaxWeight = 30000;
        p.Status.Weight = -140;
        Assert.False(ItemEnchant.Open(p, 1));
    }

    [Fact]
    public void RandomEnchantPaysAndFillsTheFirstFreeSlotOfTheOrder()
    {
        var data = Data();
        var (p, c) = Player(1_000_000, Item(GrayWSuits, refine: 7), Item(Amethyst, 40));
        ItemEnchant.Open(p, 1);
        // chance 100000: no roll; pick index 0 (Wolf_Orb_Str_1, 9900) and pass its roll with 0
        var a = ItemEnchant.General(p, data, null, new Script(0, 0), 1, 0);
        var str1 = TestData.Items.Get("Wolf_Orb_Str_1")!.Id;
        Assert.Equal(new EnchantAttempt(EnchantOutcome.Success, str1), a);
        Assert.Equal(str1, p.Inventory[0].Cards[3]);
        Assert.Equal(900_000, p.Character.Zeny);
        Assert.Equal(25, p.Inventory[1].Amount);
        var r = c.Sent.OfType<ZcResponseEnchant>().Single();
        Assert.Equal(ItemEnchant.MsiEnchantSuccess, r.MsgId);
        Assert.Equal((uint)str1, r.Itid);
        Assert.Equal(0, ItemUiState.Of(p).ItemEnchantIndex); // the result closes the window state
    }

    [Fact]
    public void RandomEnchantFallsBackToAnUncheckedPick()
    {
        var data = Data();
        var (p, _) = Player(1_000_000, Item(GrayWSuits, refine: 7), Item(Amethyst, 40));
        ItemEnchant.Open(p, 1);
        // one grade -> 3 tries, every roll 10000 fails; then the last pick (index 2) is used
        var a = ItemEnchant.General(p, data, null, new Script(0, 10000, 0, 10000, 0, 10000, 2), 1, 0);
        Assert.Equal(_enchants.Value.Find(1)!.Slots[3].Normal[0].Enchants[2].ItemId, a.EnchantItemId);
    }

    [Fact]
    public void RejectedEnchantsChangeNothing()
    {
        var data = Data();
        var (p, c) = Player(1_000_000, Item(GrayWSuits, refine: 6), Item(Amethyst, 40), Item(GrayWSuits, refine: 7));
        var before = State(p);
        Assert.Equal(EnchantOutcome.NotOpen, ItemEnchant.General(p, data, null, new Script(), 1, 0).Outcome);
        ItemEnchant.Open(p, 1);
        Assert.Equal(EnchantOutcome.NotAllowed, ItemEnchant.General(p, data, null, new Script(), 1, 0).Outcome); // refine 6 < 7
        Assert.Equal(EnchantOutcome.InvalidItem, ItemEnchant.General(p, data, null, new Script(), 1, 50).Outcome);
        p.Inventory[2].Equip = (uint)EquipPos.Armor;
        Assert.Equal(EnchantOutcome.NotAllowed, ItemEnchant.General(p, data, null, new Script(), 1, 2).Outcome); // worn
        p.Inventory[2].Equip = 0;
        p.Character.Zeny = 99_999;
        Assert.Equal(EnchantOutcome.NotEnoughZeny, ItemEnchant.General(p, data, null, new Script(), 1, 2).Outcome);
        p.Character.Zeny = 1_000_000;
        p.Inventory[1].Amount = 14;
        before = State(p);
        Assert.Equal(EnchantOutcome.NotEnoughItems, ItemEnchant.General(p, data, null, new Script(), 1, 2).Outcome);
        Assert.Equal(before, State(p));
        Assert.Empty(c.Sent.OfType<ZcResponseEnchant>());
        ItemEnchant.Open(p, 999_999);
        Assert.Equal(EnchantOutcome.UnknownGroup, ItemEnchant.General(p, data, null, new Script(), 999_999, 2).Outcome);
    }

    [Fact]
    public void ADatabaseFailureRollsTheEnchantBack()
    {
        var data = Data();
        var (p, c) = Player(1_000_000, Item(GrayWSuits, refine: 7), Item(Amethyst, 40));
        var before = State(p);
        ItemEnchant.Open(p, 1);
        Assert.Equal(EnchantOutcome.StoreFailed, ItemEnchant.General(p, data, new FailingStore(), new Script(0, 0), 1, 0).Outcome);
        Assert.Equal(before, State(p));
        Assert.Equal(ItemEnchant.MsiEnchantFailed, c.Sent.OfType<ZcResponseEnchant>().Single().MsgId);
        Assert.Empty(c.Sent.OfType<ZcDeleteItemFromBody>());
    }

    [Fact]
    public void UpgradeAndResetEnchants()
    {
        var data = Data();
        // an entry with upgrades: find one in the real data
        var (group, entry) = Enumerable.Range(1, 400).Select(i => ((long)i, _enchants.Value.Find(i)))
            .First(e => e.Item2 is { } x && x.Slots.Values.Any(s => s.Upgrades.Count > 0) && x.ResetChance > 0);
        var slot = entry!.Slots.Values.First(s => s.Upgrades.Count > 0);
        var up = slot.Upgrades.Values.First();
        var target = TestData.Items.Get(entry.TargetItemIds[0])!;
        var it = Item(target.Id, refine: entry.MinimumRefine, grade: entry.MinimumEnchantgrade);
        it.Cards[slot.Slot] = up.EnchantItemId;
        var mats = up.Materials.Concat(entry.ResetMaterials).GroupBy(m => m.Key).Select(g => Item(g.Key, g.Sum(m => m.Value))).ToArray();
        var (p, c) = Player(int.MaxValue, [it, .. mats]);
        ItemEnchant.Open(p, group);
        Assert.Equal(new EnchantAttempt(EnchantOutcome.Success, up.UpgradeItemId), ItemEnchant.Upgrade(p, data, null, group, 0, slot.Slot));
        Assert.Equal(up.UpgradeItemId, it.Cards[slot.Slot]);
        Assert.Equal(EnchantOutcome.NotOpen, ItemEnchant.Reset(p, data, null, new Script(), group, 0).Outcome);
        ItemEnchant.Open(p, group);
        Assert.Equal(EnchantOutcome.Success, ItemEnchant.Reset(p, data, null, new Script(), group, 0).Outcome);
        Assert.All(Enumerable.Range(Math.Max(0, target.Slots), 4 - Math.Max(0, target.Slots)), i => Assert.Equal(0, it.Cards[i]));
        ItemEnchant.Open(p, group);
        Assert.Equal(EnchantOutcome.NotAllowed, ItemEnchant.Reset(p, data, null, new Script(), group, 0).Outcome); // nothing to reset
        Assert.Equal(2, c.Sent.OfType<ZcResponseEnchant>().Count(r => r.MsgId == ItemEnchant.MsiEnchantSuccess));
    }

    [Fact]
    public void PerfectEnchantPutsTheChosenItem()
    {
        var data = Data();
        var (group, entry) = Enumerable.Range(1, 400).Select(i => ((long)i, _enchants.Value.Find(i)))
            .First(e => e.Item2 is { } x && x.Order.Count > 0 && x.Slots.GetValueOrDefault(x.Order[0])?.Perfect.Count > 0);
        var slot = entry!.Slots[entry.Order[0]];
        var perfect = slot.Perfect.Values.First();
        var it = Item(entry.TargetItemIds[0], refine: entry.MinimumRefine, grade: entry.MinimumEnchantgrade);
        var (p, _) = Player(int.MaxValue, [it, .. perfect.Materials.Select(m => Item(m.Key, m.Value))]);
        ItemEnchant.Open(p, group);
        Assert.Equal(EnchantOutcome.NotAllowed, ItemEnchant.Perfect(p, data, null, group, 0, 501).Outcome); // not on the list
        Assert.Equal(new EnchantAttempt(EnchantOutcome.Success, perfect.ItemId), ItemEnchant.Perfect(p, data, null, group, 0, perfect.ItemId));
        Assert.Equal(perfect.ItemId, it.Cards[slot.Slot]);
        Assert.Equal(int.MaxValue - perfect.Zeny, p.Character.Zeny);
    }

    // ---- enchant grade ----

    [Fact]
    public void GradeWindowListsMaterialsForTheNextGrade()
    {
        var data = Data();
        var (p, c) = Player(0, Item(WitchsWhiteShirt, refine: 11), Item(501));
        Assert.Null(EnchantGrade.Select(p, data, 0)); // not open
        EnchantGrade.Open(p);
        Assert.Equal(EnchantGrade.OutUiEnchantGrade, c.Sent.OfType<ZcUiOpen>().Single().UiType);
        var info = EnchantGrade.Select(p, data, 0)!;
        Assert.Equal(7000, info.SuccessChance);
        var list = c.Sent.OfType<ZcGradeEnchantMaterialList>().Single();
        Assert.Equal(2, list.Index);
        Assert.Equal(70, list.SuccessChance);
        Assert.Equal(BlessedEtelDust, list.BlessingInfo.Id);
        Assert.Equal(1, list.BlessingInfo.Bonus);
        Assert.Equal(2, list.MaterialInfo.Count);
        Assert.Equal(1, list.MaterialInfo[0].Breakable);
        Assert.Null(EnchantGrade.Select(p, data, 1)); // a potion: no answer
    }

    [Fact]
    public void GradeSuccessRaisesTheGradeAndResetsTheRefine()
    {
        var data = Data();
        var (p, c) = Player(1_000_000, Item(WitchsWhiteShirt, refine: 11), Item(EtelSkyblue, 3), Item(BlessedEtelDust, 10));
        var all = new List<IPacket>();
        EnchantGrade.Open(p);
        // 7000 + 3 steps * 100: a roll of 7299 passes
        var a = EnchantGrade.Start(p, data, null, new Script(7299), 0, 0, true, 3, all.Add);
        Assert.Equal(new EnchantGradeAttempt(EnchantGradeOutcome.Success, 1, 0), a);
        Assert.Equal("z825000 0:15282x1r0g1[0/0/0/0],1:1000325x2r0g0[0/0/0/0],2:1000337x7r0g0[0/0/0/0]", State(p));
        var ack = c.Sent.OfType<ZcGradeEnchantAck>().Single();
        Assert.Equal((2, 1, 0), (ack.Index, ack.Grade, ack.Result));
        var b = (ZcGradeEnchantBroadcastResult)all.Single(); // AnnounceSuccess defaults to true
        Assert.Equal((uint)WitchsWhiteShirt, b.ItemId);
        Assert.Equal(1, b.Grade);
        Assert.Equal(1, b.Status);
    }

    [Fact]
    public void GradeFailureBreaksOrFails()
    {
        var data = Data();
        var (p, c) = Player(10_000_000, Item(WitchsWhiteShirt, refine: 11), Item(EtelSkyblue, 10));
        EnchantGrade.Open(p);
        // option 1 (5 jewels): no break, no downgrade
        Assert.Equal(EnchantGradeOutcome.Failed, EnchantGrade.Start(p, data, null, new Script(7000), 0, 1, false, 0, null).Outcome);
        Assert.Equal(11, p.Inventory[0].Refine);
        // option 0: breaking rate 10000 breaks it
        var a = EnchantGrade.Start(p, data, null, new Script(9999, 9999), 0, 0, false, 0, null);
        Assert.Equal(EnchantGradeOutcome.Broken, a.Outcome);
        Assert.DoesNotContain(p.Inventory, i => i.NameId == WitchsWhiteShirt);
        Assert.Equal(10_000_000 - 875_000 - 175_000, p.Character.Zeny);
        var acks = c.Sent.OfType<ZcGradeEnchantAck>().ToList();
        Assert.Equal([1, 3], acks.Select(x => x.Result));
        Assert.Equal(0, acks[1].Grade);
    }

    [Fact]
    public void GradeRejectionsChangeNothing()
    {
        var data = Data();
        var (p, _) = Player(100, Item(WitchsWhiteShirt, refine: 5), Item(EtelSkyblue, 10), Item(WitchsWhiteShirt, refine: 11));
        var before = State(p);
        Assert.Equal(EnchantGradeOutcome.NotOpen, EnchantGrade.Start(p, data, null, new Script(), 0, 0, false, 0, null).Outcome);
        EnchantGrade.Open(p);
        Assert.Equal(EnchantGradeOutcome.NotAllowed, EnchantGrade.Start(p, data, null, new Script(), 0, 0, false, 0, null).Outcome); // refine 5: chance 0
        Assert.Equal(EnchantGradeOutcome.NotAllowed, EnchantGrade.Start(p, data, null, new Script(), 2, 7, false, 0, null).Outcome); // no option 7
        Assert.Equal(EnchantGradeOutcome.InvalidItem, EnchantGrade.Start(p, data, null, new Script(), 9, 0, false, 0, null).Outcome);
        Assert.Equal(EnchantGradeOutcome.NotEnoughZeny, EnchantGrade.Start(p, data, null, new Script(), 2, 0, false, 0, null).Outcome);
        p.Character.Zeny = 1_000_000;
        Assert.Equal(EnchantGradeOutcome.NotEnoughItems, EnchantGrade.Start(p, data, null, new Script(), 2, 0, true, 1, null).Outcome); // no dust
        p.Character.Zeny = 100;
        Assert.Equal(before, State(p));
    }

    [Fact]
    public void GradeAddsTheRefineBonusOfWeapons()
    {
        var data = Data();
        var axe = TestData.Items.Get(DestructionAxe)!;
        var info = TestData.Refine.Current(axe, 10)!;
        var bonus = _grades.Value.Current(axe, 1)!.Bonus;
        Assert.Equal(10, bonus);
        int Atk2(int grade)
        {
            var it = Item(DestructionAxe, refine: 10, grade: grade);
            it.Equip = (uint)axe.Locations;
            var (p, _) = Player(0, it);
            return data.Status.Calc(p).Rhw.Atk2;
        }
        Assert.Equal(info.Bonus / 100 * bonus / 100, Atk2(1) - Atk2(0));
    }
}
