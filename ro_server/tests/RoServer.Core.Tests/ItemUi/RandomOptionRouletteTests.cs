// Random options (item_randomopt_db.yml, item_randomopt_group.yml, status_calc_pc random option scripts) and the
// roulette (sql-files/roulette_default_data.sql, clif_parse_roulette_*) against the real rAthena files. Expected
// values are worked out from rathena (commit 1c33058) in the comments.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.Core.Status;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests.ItemUi;

/// <summary>Returns queued values (clamped into range); 0 / min when the queue is empty.</summary>
public sealed class QueueRandom(params int[] values) : IRandom
{
    private readonly Queue<int> _q = new(values);
    public int Next(int maxExclusive) => _q.TryDequeue(out var v) ? Math.Clamp(v, 0, maxExclusive - 1) : 0;
    public int Between(int min, int max) => _q.TryDequeue(out var v) ? Math.Clamp(v, min, max) : min;
}

public static class RouletteTestData
{
    private static readonly Lazy<ItemUiDb> _ui = new(() => new ItemUiDb
    {
        RandomOptions = RandomOptionDb.Load(TestData.Paths),
        Roulette = RouletteDb.Load(TestData.Paths, TestData.Items),
    });

    public static ItemUiDb Ui => _ui.Value;

    public static GameData Data(BattleConfig? battle = null) => new()
    {
        Items = TestData.Items, Maps = new Dictionary<string, MapCells>(), Jobs = TestData.Jobs, Refine = TestData.Refine,
        Battle = battle ?? TestData.Battle, Status = TestData.Status, AttrFix = TestData.AttrFix, SizeFix = TestData.SizeFix,
        StatPoints = TestData.StatPoints, LevelPenalty = TestData.LevelPenalty, Mobs = TestData.Mobs, ItemUi = Ui,
    };

    private static int _aid = 2_400_000;

    public static Player NewPlayer(out FakeClient client)
    {
        var aid = Interlocked.Increment(ref _aid);
        client = new FakeClient();
        var p = new Player(client, aid, 0, new CharacterRow { CharId = aid - 2_000_000, AccountId = aid, Name = "R" + aid, LastMap = "test" });
        p.Status.MaxWeight = 1_000_000;
        return p;
    }
}

/// <summary>A character variable store in memory.</summary>
public sealed class MemoryCharVariables : ICharVariables
{
    public Dictionary<(int, string), long> Values { get; } = [];
    public bool IsLoaded(int charId) => true;
    public long GetNum(int charId, string name) => Values.GetValueOrDefault((charId, name));
    public bool SetNum(int charId, string name, long value) { Values[(charId, name)] = value; return true; }
}

public sealed class RandomOptionTests
{
    private static RandomOptionDb Db => RouletteTestData.Ui.RandomOptions;

    [Fact]
    public void OptionsAndGroupsLoadFromRathena()
    {
        Assert.True(Db.Options.Count > 100, $"{Db.Options.Count} options");
        var str = Db.OptionId("VAR_STRAMOUNT")!.Value;
        Assert.Contains("getrandomoptinfo(ROA_VALUE)", Db.Option(str)!.Script);
        Assert.Contains(("RDMOPT_VAR_STRAMOUNT", str), Db.Constants);

        // db/re/item_randomopt_group.yml Id 1 Group_1: one must slot of six stats 1..5 at 50%, MaxRandom 0
        var g = Db.Group(1)!;
        Assert.Equal("Group_1", g.Name);
        Assert.Same(g, Db.Group("Group_1"));
        var slot = Assert.Single(g.Slots);
        Assert.Equal(0, slot.Key);
        Assert.Equal(6, slot.Value.Count);
        Assert.Equal(new RandomOptionGroupEntry(str, 1, 5, 0, 5000), slot.Value[0]);
        Assert.Equal(0, g.MaxRandom);
        Assert.NotEmpty(g.RandomOptions);
    }

    [Fact]
    public void MustSlotTakesTheFirstPickThatPassesItsChance()
    {
        var g = Db.Group(1)!;
        // vector_random -> entry 1 (AGI), rnd_chance 1..10000 = 6000 > 5000 fails; entry 3 (INT), 4000 passes; value 4
        var it = new InventoryItem();
        g.Apply(it, new QueueRandom(1, 6000, 3, 4000, 4));
        var o = Assert.Single(it.Options);
        Assert.Equal((Db.OptionId("VAR_INTAMOUNT")!.Value, 4, 0), (o.Id, o.Value, (int)o.Param));
    }

    [Fact]
    public void MustSlotWithNoPassingChanceStillGetsAnEntry()
    {
        // 6 entries * 3 tries all fail (HighRandom: 10000 > 5000), then one is taken without the chance: the last, value 5
        var it = new InventoryItem();
        Db.Group(1)!.Apply(it, new HighRandom());
        var o = Assert.Single(it.Options);
        Assert.Equal((Db.OptionId("VAR_LUKAMOUNT")!.Value, 5), (o.Id, o.Value));
    }

    [Fact]
    public void RandomSlotsAndGapsAreFixed()
    {
        var a = new RandomOptionGroupEntry(Db.OptionId("VAR_STRAMOUNT")!.Value, 1, 3, 0, 10000);
        var b = new RandomOptionGroupEntry(Db.OptionId("VAR_AGIAMOUNT")!.Value, 2, 2, 0, 5000);
        var g = new RandomOptionGroup { Id = 900, MaxRandom = 3, RandomOptions = [a, b] };
        g.Slots[2] = [b]; // must option in slot 3
        var it = new InventoryItem { Options = [new ItemOption { Id = 99, Value = 9 }] };
        // must slot 2: pick b (0), chance 1 passes, value 2.
        // random 0: pick b (1), chance 9000 fails -> empty; random 1: pick a (0), chance 1 passes, value 3; random 2: already set.
        g.Apply(it, new QueueRandom(0, 1, 2, 1, 9000, 0, 1, 3));
        // gaps fixed: [empty, a=3, b=2] -> [a=3, b=2]; the old option is gone
        Assert.Equal([(a.Id, 3), (b.Id, 2)], it.Options.Select(o => ((int)o.Id, (int)o.Value)));
    }

    [Fact]
    public void MinGreaterThanMaxIsFixedToMinPlusOne()
    {
        var db = new RandomOptionDb();
        foreach (var n in Yaml("""
            - Id: 1
              Option: VAR_TEST
              Script: |
                bonus bStr,getrandomoptinfo(ROA_VALUE);
            """)) db.AddOption(n);
        foreach (var n in Yaml("""
            - Id: 5
              Group: G
              Slots:
                - Slot: 1
                  Options:
                    - Option: VAR_TEST
                      MinValue: 7
                      MaxValue: 3
            - Id: 6
              Group: Broken
              Slots:
                - Slot: 1
                  Options:
                    - Option: VAR_UNKNOWN
            """)) db.AddGroup(n);
        Assert.Equal(new RandomOptionGroupEntry(1, 7, 8, 0, 0), db.Group(5)!.Slots[0].Single());
        Assert.Null(db.Group(6)); // an unknown option drops the new group (parseBodyNode returns 0 before put)
    }

    private static IEnumerable<YamlDotNet.RepresentationModel.YamlMappingNode> Yaml(string body)
    {
        var y = new YamlDotNet.RepresentationModel.YamlStream();
        y.Load(new StringReader(body));
        return ((YamlDotNet.RepresentationModel.YamlSequenceNode)y.Documents[0].RootNode).Children.OfType<YamlDotNet.RepresentationModel.YamlMappingNode>();
    }

    /// <summary>Runs the random option scripts as "bonus bStr,&lt;value&gt;" (Core cannot run real scripts).</summary>
    private sealed class OptionRunner(int strOption) : IItemScriptRunner
    {
        public List<(int ItemId, int OptionIndex, int OptionId)> Calls { get; } = [];
        public void Run(ItemScriptCall call)
        {
            if (call.OptionIndex < 0) return;
            Calls.Add((call.Item.Id, call.OptionIndex, call.Option!.Id));
            Assert.Contains("getrandomoptinfo", call.Script);
            if (call.Option.Id == strOption) Assert.True(StatusCalcPort.ApplyModifier(call.Player, SpType.SP_STR, [call.Option.Value], null));
        }
    }

    [Fact]
    public void StatusCalcRunsTheOptionScriptsOfWornItems()
    {
        var str = Db.OptionId("VAR_STRAMOUNT")!.Value;
        var agi = Db.OptionId("VAR_AGIAMOUNT")!.Value;
        var runner = new OptionRunner(str);
        var port = TestData.Status;
        port.Scripts = runner;
        port.RandomOptions = Db;
        var p = RouletteTestData.NewPlayer(out _);
        p.Character.Str = 10;
        p.Character.BaseLevel = 1;
        p.Character.JobLevel = 1;
        var cap = TestData.Items.Get("Cap")!.Id;          // Upper headgear
        var shirt = TestData.Items.Get("Cotton_Shirt")!.Id;
        var arrow = TestData.Items.Get("Arrow")!.Id;
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = cap, Amount = 1, Equip = (uint)EquipPos.HeadTop,
            Options = [new ItemOption { Id = (short)str, Value = 3 }, new ItemOption { Id = (short)agi, Value = 2 }] });
        p.Inventory.Add(new InventoryItem { Index = 1, NameId = shirt, Amount = 1, Equip = (uint)EquipPos.Armor,
            Options = [new ItemOption(), new ItemOption { Id = (short)str, Value = 4 }] }); // an empty slot is skipped
        p.Inventory.Add(new InventoryItem { Index = 2, NameId = arrow, Amount = 10, Equip = (uint)EquipPos.Ammo,
            Options = [new ItemOption { Id = (short)str, Value = 50 }] }); // ammo options never run
        var s = port.Calc(p);
        Assert.Equal(10 + 3 + 4, s.Str);
        Assert.Equal([(shirt, 1, str), (cap, 0, str), (cap, 1, agi)], runner.Calls.OrderBy(c => c.ItemId == cap).ThenBy(c => c.OptionIndex));
    }

    [Fact]
    public void ItemWornInTwoSlotsRunsItsOptionsOnce()
    {
        var str = Db.OptionId("VAR_STRAMOUNT")!.Value;
        var runner = new OptionRunner(str);
        var port = TestData.Status;
        port.Scripts = runner;
        port.RandomOptions = Db;
        var p = RouletteTestData.NewPlayer(out _);
        p.Character.Str = 10;
        var helm = TestData.Items.Get("Cap")!.Id;
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = helm, Amount = 1, Equip = (uint)(EquipPos.HeadTop | EquipPos.HeadMid),
            Options = [new ItemOption { Id = (short)str, Value = 2 }] });
        Assert.Equal(12, port.Calc(p).Str); // pc_is_same_equip_index
        Assert.Single(runner.Calls);
    }

    [Fact]
    public void SetWornResendsAndRecalculates()
    {
        var data = RouletteTestData.Data();
        var str = Db.OptionId("VAR_STRAMOUNT")!.Value;
        var p = RouletteTestData.NewPlayer(out var client);
        var shirt = TestData.Items.Get("Cotton_Shirt")!.Id;
        Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, data, new InventoryItem { NameId = shirt, Identify = true }, 1));
        var it = p.Inventory.Single();
        Assert.True(InventoryOps.Equip(p, data, it.Index, (uint)EquipPos.Armor));
        client.Sent.Clear();
        Assert.False(RandomOptions.SetWorn(p, data, EquipSlots.HeadTop, 0, str, 1, 0)); // nothing worn there
        Assert.True(RandomOptions.SetWorn(p, data, EquipSlots.Armor, 2, str, 5, 0));
        Assert.Equal([(0, 0), (0, 0), (str, 5)], it.Options.Select(o => ((int)o.Id, (int)o.Value)));
        Assert.Equal((uint)EquipPos.Armor, it.Equip);
        // pc_unequipitem, clif_delitem(type 3), clif_additem with the option, pc_equipitem
        var kinds = client.Sent.Select(x => x.GetType().Name).ToList();
        int off = kinds.IndexOf(nameof(ZcReqTakeoffEquipAck)), del = kinds.IndexOf(nameof(ZcDeleteItemFromBody)), add = kinds.IndexOf(nameof(ZcItemPickupAck)),
            on = kinds.IndexOf(nameof(ZcReqWearEquipAck));
        Assert.True(off >= 0 && off < del && del < add && add < on, string.Join(",", kinds));
        Assert.Equal(3, ((ZcDeleteItemFromBody)client.Sent[del]).DeleteType);
        Assert.Equal(5, RandomOptions.Slots(it).Length);
    }

    [Fact]
    public void ApplyGroupOnAWornItemKeepsItWorn()
    {
        var data = RouletteTestData.Data();
        var p = RouletteTestData.NewPlayer(out _);
        var shirt = TestData.Items.Get("Cotton_Shirt")!.Id;
        Assert.Equal(AddItemResult.Success, InventoryOps.Add(p, data, new InventoryItem { NameId = shirt, Identify = true }, 1));
        var it = p.Inventory.Single();
        Assert.True(InventoryOps.Equip(p, data, it.Index, (uint)EquipPos.Armor));
        Assert.True(RandomOptions.ApplyGroup(p, data, it, Db.Group(1)!, new LowRandom()));
        Assert.Equal((Db.OptionId("VAR_STRAMOUNT")!.Value, 1), ((int)it.Options.Single().Id, (int)it.Options.Single().Value));
        Assert.Equal((uint)EquipPos.Armor, it.Equip);
    }
}

public sealed class RouletteTests
{
    private static int Id(string aegis) => TestData.Items.Get(aegis)!.Id;

    [Fact]
    public void TableLoadsFromTheSqlFile()
    {
        var db = RouletteTestData.Ui.Roulette;
        for (var i = 0; i < RouletteDb.MaxLevel; i++) Assert.Equal(RouletteDb.MaxColumns - i, db.Level(i).Count);
        // index 0: level 1, Silver_Coin (675) x1, flag 1; index 9 is the first row of level 2
        Assert.Equal(new RouletteEntry(675, 1, 1), db.Level(0)[0]);
        Assert.Equal(new RouletteEntry(671, 1, 0), db.Level(0)[1]);
        Assert.Equal(new RouletteEntry(6233, 1, 0), db.Level(6)[2]); // index 41 (kRO lists it twice)
        Assert.Empty(db.Warnings);
    }

    [Fact]
    public void RowsAreTakenInOrderAndBadRowsStillUseACell()
    {
        var sql = """
            INSERT INTO `db_roulette`(`index`, `level`, `item_id`, `amount`, `flag` ) VALUES ( 1, 5, 501, 2, 0 ); -- level column ignored
            INSERT INTO `db_roulette`(`index`, `level`, `item_id`, `amount`, `flag` ) VALUES ( 0, 1, 502, 1, 1 );
            """;
        var rows = RouletteDb.ParseSql(sql).OrderBy(r => r.Index).Select(r => (r.Level, r.ItemId, r.Amount, r.Flag)).ToList();
        Assert.Equal([(1, 502, 1, 1), (5, 501, 2, 0)], rows);
        // level 1 = 9 rows: unknown item, bad amount, bad flag each consume one, then Apples fill the gap
        var input = new List<(int, int, int, int)> { (1, 999999, 1, 0), (1, 501, 0, 0), (1, 501, 1, 2), (1, 501, 30000, 1) };
        input.AddRange(Enumerable.Repeat((1, 502, 1, 0), 5));
        input.Add((1, 503, 1, 0)); // the 10th row goes to level 2
        var db = RouletteDb.FromRows(input, id => id < 900000);
        Assert.Equal(9, db.Level(0).Count);
        Assert.Equal(new RouletteEntry(501, 30000, 1), db.Level(0)[0]);
        Assert.Equal(new RouletteEntry(502, 1, 0), db.Level(0)[1]);
        Assert.Equal(new RouletteEntry(RouletteDb.ItemIdApple, 1, 0), db.Level(0)[8]);
        Assert.Equal(new RouletteEntry(503, 1, 0), db.Level(1)[0]);
        Assert.Equal(RouletteDb.ItemIdApple, db.Level(1)[1].ItemId);
        Assert.Equal(3, db.Warnings.Count(w => w.StartsWith("Unknown") || w.StartsWith("Unsupported")));
    }

    private static (GameWorld World, Player P, FakeClient Client, ManualClock Clock, MemoryCharVariables Vars) New(BattleConfig? battle = null)
    {
        var clock = new ManualClock(10_000);
        var world = new GameWorld(RouletteTestData.Data(battle), clock) { RunActors = false, SpawnMobs = false };
        var vars = new MemoryCharVariables();
        world.CharVariables = vars;
        var p = RouletteTestData.NewPlayer(out var client);
        return (world, p, client, clock, vars);
    }

    [Fact]
    public void OpenReadsThePointsAndPicksABonus()
    {
        var (w, p, client, _, vars) = New();
        vars.Values[(p.CharId, Roulette.GoldVar)] = 3;
        vars.Values[(p.CharId, Roulette.SilverVar)] = 12;
        vars.Values[(p.CharId, Roulette.BronzeVar)] = 0;
        // no bronze, silver > 9: bonus stage rnd_value(2, 6) -> 4, item index 1
        Roulette.Open(w, p, new QueueRandom(4, 1));
        var ack = client.Sent.OfType<ZcAckOpenRoulette>().Single();
        Assert.Equal((3, 12, 0), (ack.GoldPoint, ack.SilverPoint, ack.BronzePoint));
        Assert.Equal((0, -1), ((int)ack.Step, (int)ack.Idx));
        Assert.Equal((uint)w.Data.ItemUi.Roulette.Level(4)[1].ItemId, ack.AdditionItemId);
        Assert.True(ItemUiState.Of(p).RouletteOpen);
        Roulette.ParseClose(w.Data, p);
        Assert.False(ItemUiState.Of(p).RouletteOpen);
    }

    [Fact]
    public void InfoListsAll42Cells()
    {
        var info = Roulette.Info(RouletteTestData.Data());
        Assert.Equal(42, info.ItemInfo.Count);
        Assert.Equal(1u, info.RouletteSerial);
        var last = info.ItemInfo[^1];
        Assert.Equal((6, 2), ((int)last.Row, (int)last.Position));
    }

    [Fact]
    public void SpinWithoutPointsIsRefused()
    {
        var (w, p, client, _, _) = New();
        Assert.Equal(RouletteGenerate.NoEnoughPoint, Roulette.Generate(w, p, new LowRandom()));
        Assert.Equal((byte)RouletteGenerate.NoEnoughPoint, client.Sent.OfType<ZcAckGenerateRoulette>().Single().Result);
    }

    [Fact]
    public void SpinPaysAWinThenClaimGivesTheItem()
    {
        var (w, p, client, clock, vars) = New();
        Roulette.SetPoints(w, p, bronze: 2);
        var db = w.Data.ItemUi.Roulette;
        ItemUiState.Of(p).RouletteBonusItemId = 0;
        // level 1 cell 1 is Gold_Coin x1, flag 0 (a win); the bonus is not changed by the spin
        Assert.Equal(RouletteGenerate.Success, Roulette.Generate(w, p, new QueueRandom(1)));
        var st = ItemUiState.Of(p);
        Assert.Equal((1, 1, 0, 1), (st.RouletteBronze, st.RouletteStage, st.RoulettePrizeStage, st.RoulettePrizeIdx));
        Assert.Equal(1, vars.Values[(p.CharId, Roulette.BronzeVar)]);
        var gen = client.Sent.OfType<ZcAckGenerateRoulette>().Single();
        Assert.Equal((0, 0, 1, 1), ((int)gen.Result, (int)gen.Step, (int)gen.Idx, gen.RemainBronze));
        Assert.Equal(clock.NowMs + 6000, st.RouletteTick); // max(1, 9 - 0 - 3) seconds

        Assert.Null(Roulette.Claim(w, p, new LowRandom())); // still turning
        clock.Advance(6000);
        Assert.Equal(RouletteRecv.Success, Roulette.Claim(w, p, new LowRandom()));
        Assert.Equal(1, p.Inventory.Single(i => i.NameId == db.Level(0)[1].ItemId).Amount);
        Assert.Equal((false, -1, 0), (st.RouletteClaimPrize, st.RoulettePrizeIdx, st.RouletteStage));
        Assert.Equal((byte)RouletteRecv.Success, client.Sent.OfType<ZcRecvRouletteItem>().Single().Result);
        Assert.Equal(RouletteRecv.Failed, Roulette.Claim(w, p, new LowRandom())); // nothing left to claim
    }

    [Fact]
    public void LosingCellGoesBackToTheFirstLevel()
    {
        var (w, p, _, clock, _) = New();
        Roulette.SetPoints(w, p, silver: 10);
        // silver pays 10 and starts at level 3 (stage 2); cell 0 of level 3
        var cell = w.Data.ItemUi.Roulette.Level(2)[0];
        var r = Roulette.Generate(w, p, new QueueRandom(0));
        Assert.Equal(cell.Flag == 1 ? RouletteGenerate.Losing : RouletteGenerate.Success, r);
        var st = ItemUiState.Of(p);
        Assert.Equal(0, st.RouletteSilver);
        Assert.Equal(cell.Flag == 1 ? 0 : 3, st.RouletteStage);
        Assert.Equal(clock.NowMs + 4000, st.RouletteTick); // max(1, 9 - 2 - 3)
    }

    [Fact]
    public void BonusItemDoublesThePrize()
    {
        var (w, p, _, clock, _) = New();
        Roulette.SetPoints(w, p, bronze: 1);
        var win = w.Data.ItemUi.Roulette.Level(0)[1]; // Gold_Coin, flag 0
        ItemUiState.Of(p).RouletteBonusItemId = win.ItemId;
        Assert.Equal(RouletteGenerate.Success, Roulette.Generate(w, p, new QueueRandom(1)));
        clock.Advance(10_000);
        Assert.Equal(RouletteRecv.Success, Roulette.Claim(w, p, new LowRandom()));
        Assert.Equal(2 * win.Amount, p.Inventory.Single(i => i.NameId == win.ItemId).Amount);
        Assert.NotEqual(0, ItemUiState.Of(p).RouletteBonusItemId); // a new bonus was drawn
    }

    [Fact]
    public void DisabledFeatureAnswersWithTheMessage()
    {
        var battle = BattleConfig.FromValues(new Dictionary<string, int> { ["feature.roulette"] = 0 });
        var (w, p, client, _, _) = New(battle);
        Roulette.ParseOpen(w, p, new LowRandom());
        Assert.Null(Roulette.Generate(w, p, new LowRandom()));
        Assert.Empty(client.Sent.OfType<ZcAckOpenRoulette>());
        Assert.Equal(2, client.Sent.OfType<ZcNpcChat>().Count());
    }

    [Fact]
    public void FailedWriteKeepsThePrize()
    {
        var (w, p, _, clock, _) = New();
        w.Economy = new FailingStore();
        Roulette.SetPoints(w, p, bronze: 1);
        Assert.Equal(RouletteGenerate.Success, Roulette.Generate(w, p, new QueueRandom(1)));
        clock.Advance(10_000);
        Assert.Equal(RouletteRecv.OverCount, Roulette.Claim(w, p, new LowRandom()));
        Assert.Empty(p.Inventory);
        Assert.True(ItemUiState.Of(p).RouletteClaimPrize);
    }
    /// <summary>
    /// R7-1: the bonus item doubles the prize, but the first write fails. The bonus used to be spent before the write,
    /// so the retry gave the single amount; now the prize and the bonus both wait for the retry.
    /// </summary>
    [Fact]
    public void FailedWriteKeepsTheBonusToo()
    {
        var (w, p, _, clock, _) = New();
        Roulette.SetPoints(w, p, bronze: 1);
        var win = w.Data.ItemUi.Roulette.Level(0)[1]; // Gold_Coin, flag 0
        ItemUiState.Of(p).RouletteBonusItemId = win.ItemId;
        Assert.Equal(RouletteGenerate.Success, Roulette.Generate(w, p, new QueueRandom(1)));
        clock.Advance(10_000);

        w.Economy = new FailingStore();
        Assert.Equal(RouletteRecv.OverCount, Roulette.Claim(w, p, new LowRandom()));
        Assert.Empty(p.Inventory);
        Assert.True(ItemUiState.Of(p).RouletteClaimPrize);
        Assert.Equal(win.ItemId, ItemUiState.Of(p).RouletteBonusItemId);

        w.Economy = null;
        Assert.Equal(RouletteRecv.Success, Roulette.Claim(w, p, new LowRandom()));
        Assert.Equal(2 * win.Amount, p.Inventory.Single(i => i.NameId == win.ItemId).Amount);
        Assert.False(ItemUiState.Of(p).RouletteClaimPrize);
    }

    /// <summary>
    /// R7-2: a spin claims the waiting prize first (clif.cpp:21050-21052). When that write fails the spin stops with
    /// GENERATE_ROULETTE_FAILED: no point is taken and the prize stays. It used to go on, so the next prize overwrote it
    /// (a lost prize and a free spin).
    /// </summary>
    [Fact]
    public void FailedAutoClaimStopsTheSpin()
    {
        var (w, p, client, clock, _) = New();
        Roulette.SetPoints(w, p, bronze: 2);
        Assert.Equal(RouletteGenerate.Success, Roulette.Generate(w, p, new QueueRandom(1)));
        clock.Advance(10_000);
        var st = ItemUiState.Of(p);
        var before = (st.RouletteStage, st.RoulettePrizeStage, st.RoulettePrizeIdx, st.RouletteBronze, st.RouletteBonusItemId);

        w.Economy = new FailingStore();
        Assert.Equal(RouletteGenerate.Failed, Roulette.Generate(w, p, new QueueRandom(2)));
        Assert.True(st.RouletteClaimPrize);
        Assert.Equal(before, (st.RouletteStage, st.RoulettePrizeStage, st.RoulettePrizeIdx, st.RouletteBronze, st.RouletteBonusItemId));
        Assert.Empty(p.Inventory);
        Assert.Equal((byte)RouletteGenerate.Failed, client.Sent.OfType<ZcAckGenerateRoulette>().Last().Result);

        w.Economy = null;
        Assert.Equal(RouletteRecv.Success, Roulette.Claim(w, p, new LowRandom()));
        var win = w.Data.ItemUi.Roulette.Level(0)[1];
        Assert.Equal(win.Amount, p.Inventory.Single(i => i.NameId == win.ItemId).Amount);
    }

    /// <summary>R7-2 at the last level: the waiting prize used to be cleared after the failed claim (the item lost).</summary>
    [Fact]
    public void FailedAutoClaimAtTheLastLevelKeepsThePrize()
    {
        var (w, p, _, _, _) = New();
        Roulette.SetPoints(w, p, bronze: 1);
        var st = ItemUiState.Of(p);
        var last = RouletteDb.MaxLevel - 1;
        var cells = w.Data.ItemUi.Roulette.Level(last);
        var idx = Enumerable.Range(0, cells.Count).First(i => (cells[i].Flag & 1) == 0);
        var cell = cells[idx];
        st.RouletteStage = RouletteDb.MaxLevel;
        st.RoulettePrizeStage = last;
        st.RoulettePrizeIdx = idx;
        st.RouletteClaimPrize = true;

        w.Economy = new FailingStore();
        Assert.Equal(RouletteGenerate.Failed, Roulette.Generate(w, p, new QueueRandom(0)));
        Assert.Equal((RouletteDb.MaxLevel, last, idx, true, 1), (st.RouletteStage, st.RoulettePrizeStage, st.RoulettePrizeIdx, st.RouletteClaimPrize, st.RouletteBronze));
        Assert.Empty(p.Inventory);

        w.Economy = null;
        Assert.Equal(RouletteRecv.Success, Roulette.Claim(w, p, new LowRandom()));
        Assert.Equal(cell.Amount, p.Inventory.Where(i => i.NameId == cell.ItemId).Sum(i => i.Amount));
    }
}
