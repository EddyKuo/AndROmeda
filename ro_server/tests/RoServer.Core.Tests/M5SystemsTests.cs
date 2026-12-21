// The smaller M5 systems against the real rAthena tables: achievements (achievement.cpp), cash shop
// (cashshop.cpp), bank (pc_bank_deposit / pc_bank_withdraw), clans (clan.cpp), marriage and adoption (pc.cpp).
using RoServer.Core.Achievements;
using RoServer.Core.Data;
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.Core.Skills;
using RoServer.Core.Social;
using RoServer.Core.Tests.ItemUi;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.Core.Tests;

public static class M5Data
{
    private static readonly Lazy<AchievementDb> _ach = new(() => AchievementDb.Load(TestData.Paths, TestData.Items, TestData.Mobs));
    public static AchievementDb Achievements => _ach.Value;

    public static GameData Data(AchievementDb? ach = null, CashShopDb? cash = null) => new()
    {
        Items = TestData.Items, Maps = new Dictionary<string, MapCells>(), Jobs = TestData.Jobs, Refine = TestData.Refine,
        Battle = TestData.Battle, Status = TestData.Status, AttrFix = TestData.AttrFix, SizeFix = TestData.SizeFix,
        StatPoints = TestData.StatPoints, LevelPenalty = TestData.LevelPenalty, Mobs = TestData.Mobs,
        Achievements = ach ?? Achievements, CashShop = cash ?? new CashShopDb(),
    };

    public static GameWorld World(GameData data, IEconomyStore? store = null) =>
        new(data, new SystemClock()) { RunActors = false, SpawnMobs = false, Economy = store };

    /// <summary>A player whose stores count as loaded (as after PlayerStore.LoadAsync).</summary>
    public static Player Player(out FakeClient client)
    {
        var p = ItemUiData.NewPlayer(out client);
        AchievementLog.Of(p).Loaded = true;
        p.Character.InventorySlots = 100;
        return p;
    }

    public static int Mob(string aegis) => TestData.Mobs.Get(aegis)!.Id;
    public static int Item(string aegis) => TestData.Items.Get(aegis)!.Id;
}

/// <summary>Counts the economy commits; FailingStore (ItemUi) makes them fail.</summary>
public sealed class CountingStore : IEconomyStore
{
    public int Commits;
    public void Commit(IReadOnlyList<Player> players) => Commits++;
}

/// <summary>Conditions answered by a delegate instead of the script layer.</summary>
public sealed class FakeAchievementScripts(Func<Player, string, IReadOnlyList<int>, bool> condition) : IAchievementScripts
{
    public List<string> Rewards { get; } = [];
    public bool Condition(Player p, string script, IReadOnlyList<int> args) => condition(p, script, args);
    public void Reward(Player p, string script) => Rewards.Add(script);
}

public sealed class AchievementTests
{
    [Fact]
    public void LoadsRathenaTables()
    {
        var db = M5Data.Achievements;
        Assert.True(db.Count > 300); // 361 in db/re/achievement_db.yml at 1c33058
        var kimi = db.Get(128000)!;
        Assert.Equal(AchievementGroup.Battle, kimi.Group);
        Assert.Equal(new AchievementTarget(M5Data.Mob("XM_CELINE_KIMI"), 1), kimi.Targets[0]);
        Assert.True(db.MobExists(M5Data.Mob("XM_CELINE_KIMI")));
        var aura = db.Get(200001)!;
        Assert.Equal(AchievementGroup.GoalLevel, aura.Group);
        Assert.Equal("achievement_condition(  BaseLevel >= 150  );", aura.Condition);
        Assert.Equal(new[] { 200000 }, aura.Dependents);
        Assert.Equal(1001, aura.TitleId);
        Assert.Equal(M5Data.Item("Dark_Snake_Lord_Hat"), aura.RewardItem);
        Assert.Equal(18, db.LevelPoints(0)); // Level 1: 18 points
    }

    [Fact]
    public void KillCountsAndCompletes()
    {
        var world = M5Data.World(M5Data.Data());
        var ach = world.Achievements;
        var p = M5Data.Player(out var client);
        var kimi = M5Data.Mob("XM_CELINE_KIMI");

        ach.UpdateObjective(p, AchievementGroup.Battle, kimi);

        var log = AchievementLog.Of(p);
        var first = log.Find(128000)!;
        Assert.True(first.Completed > 0);                 // count 1: done with one kill
        Assert.Equal(1, log.Find(128001)!.Count[0]);      // count 10: one of ten
        Assert.Equal(0, log.Find(128001)!.Completed);
        Assert.Equal(10, log.TotalScore);
        Assert.Equal(log.Entries.Count - 1, log.IncompleteCount); // completed ones sit after the incomplete ones
        Assert.Equal(128000, log.Entries[^1].Id);
        var update = client.Of<ZcAchUpdate>().Last(u => u.Ach.AchId == 128000);
        Assert.Equal(1, update.Ach.Completed);
        Assert.Equal(10u, update.TotalPoints);
        Assert.True(log.Dirty);
    }

    [Fact]
    public void OtherMonstersDoNotCount()
    {
        var world = M5Data.World(M5Data.Data());
        var p = M5Data.Player(out _);
        world.Achievements.UpdateObjective(p, AchievementGroup.Battle, M5Data.Mob("PORING"));
        Assert.DoesNotContain(AchievementLog.Of(p).Entries, e => e.Id is >= 128000 and <= 128004);
    }

    [Fact]
    public void ConditionGroupNeedsDependentsAndCondition()
    {
        var world = M5Data.World(M5Data.Data());
        var ach = world.Achievements;
        ach.Scripts = new FakeAchievementScripts((p, script, _) => script switch
        {
            "achievement_condition(  BaseLevel >= 99  );" => p.Character.BaseLevel >= 99,
            "achievement_condition(  BaseLevel >= 150  );" => p.Character.BaseLevel >= 150,
            "achievement_condition(  BaseLevel >= 175  );" => p.Character.BaseLevel >= 175,
            _ => false,
        });
        var p = M5Data.Player(out _);
        p.Character.BaseLevel = 150;

        ach.UpdateObjective(p, AchievementGroup.GoalLevel, 150);

        var log = AchievementLog.Of(p);
        Assert.True(log.Find(200000)!.Completed > 0);
        // 200001 depends on 200000: rathena walks the table in id order, so it completes in the same update
        Assert.True(log.Find(200001)!.Completed > 0);
        Assert.Null(log.Find(200002)); // BaseLevel >= 175 fails
        ach.GetTitles(p);
        Assert.Equal(new[] { 1000, 1001 }, log.Titles.Order());
    }

    [Fact]
    public void LevelFollowsScore()
    {
        var db = new AchievementDb();
        db.PutLevel(1, 18);
        db.PutLevel(2, 49);
        var a = new AchievementData { Id = 1, Group = AchievementGroup.Battle, Score = 20 };
        a.Targets[0] = new AchievementTarget(1002, 1);
        db.Put(a);
        var world = M5Data.World(M5Data.Data(db));
        var p = M5Data.Player(out _);
        Assert.Equal((0, 18), world.Achievements.Level(p, false));
        world.Achievements.UpdateObjective(p, AchievementGroup.Battle, 1002);
        Assert.Equal(1, AchievementLog.Of(p).Level);
        Assert.Equal((2, 31), world.Achievements.Level(p, false)); // 20 - 18 of 49 - 18
    }

    [Fact]
    public void RewardMailsTheItemAndGivesTheTitleOnce()
    {
        var world = M5Data.World(M5Data.Data());
        var commits = 0;
        world.Market.BeforeCommit = (_, _) => commits++;
        var ach = world.Achievements;
        var scripts = new FakeAchievementScripts((_, _, _) => true);
        ach.Scripts = scripts;
        var p = M5Data.Player(out var client);
        ach.Add(p, 200000);
        ach.UpdateObjective(p, AchievementGroup.GoalLevel, 99);

        Assert.True(ach.ClaimReward(p, 200000));
        Assert.Equal(1, commits); // "rewarded" and the mail in one write
        Assert.Equal(0, InventoryOps.Count(p, M5Data.Item("White_Slim_Pot_Box2"))); // mailed, not given
        var mail = Assert.Single(world.Market.Inbox(p.CharId));
        Assert.Equal(("GM", p.CharId), (mail.SendName, mail.DestId));
        Assert.Equal("Achievement Reward Mail", System.Text.Encoding.Latin1.GetString(mail.Title));
        Assert.Equal($"[{M5Data.Achievements.Get(200000)!.Name}] Achievement Reward.", System.Text.Encoding.Latin1.GetString(mail.Body));
        Assert.Equal((M5Data.Item("White_Slim_Pot_Box2"), 1), (mail.Items.Single().NameId, mail.Items.Single().Amount));
        Assert.Contains(1000, AchievementLog.Of(p).Titles);
        Assert.Single(scripts.Rewards);
        Assert.True(AchievementLog.Of(p).Find(200000)!.Rewarded > 0);
        Assert.NotEmpty(client.Of<ZcAllAchList>()); // a title reward resends the list

        client.Clear();
        Assert.False(ach.ClaimReward(p, 200000)); // already rewarded
        Assert.Equal(0, client.Of<ZcReqAchRewardAck>().Single().Result);
        Assert.Single(world.Market.Inbox(p.CharId));
    }

    [Fact]
    public void FailedRewardWriteChangesNothing()
    {
        var world = M5Data.World(M5Data.Data());
        world.Market.BeforeCommit = (_, _) => throw new InvalidOperationException("database down");
        var ach = world.Achievements;
        ach.Scripts = new FakeAchievementScripts((_, _, _) => true);
        var p = M5Data.Player(out var client);
        ach.UpdateObjective(p, AchievementGroup.GoalLevel, 99);
        client.Clear();

        Assert.False(ach.ClaimReward(p, 200000));
        Assert.Empty(world.Market.Inbox(p.CharId));
        Assert.Equal(0, AchievementLog.Of(p).Find(200000)!.Rewarded);
        Assert.Equal(0, client.Of<ZcReqAchRewardAck>().Single().Result);
    }

    [Fact]
    public void TitleChangeNeedsOwnedTitle()
    {
        var world = M5Data.World(M5Data.Data());
        var p = M5Data.Player(out var client);
        world.Achievements.ChangeTitle(p, 1000);
        Assert.Equal(1, client.Of<ZcAckChangeTitle>().Single().Result);
        Assert.Equal(0, p.Character.TitleId);
        AchievementLog.Of(p).Titles.Add(1000);
        world.Achievements.ChangeTitle(p, 1000);
        Assert.Equal(1000, p.Character.TitleId);
        Assert.Equal(0, client.Of<ZcAckChangeTitle>().Last().Result);
    }

    [Fact]
    public void ProgressAndRemove()
    {
        var world = M5Data.World(M5Data.Data());
        var ach = world.Achievements;
        var p = M5Data.Player(out _);
        Assert.Equal(-1, ach.CheckProgress(p, 128001, AchieveInfo.Count1));
        ach.UpdateObjective(p, AchievementGroup.Battle, M5Data.Mob("XM_CELINE_KIMI"));
        Assert.Equal(1, ach.CheckProgress(p, 128001, AchieveInfo.Count1));
        Assert.Equal(1, ach.CheckProgress(p, 128000, AchieveInfo.Complete));
        Assert.Equal(-2, ach.CheckProgress(p, 128000, 99));
        Assert.Equal(10, ach.CheckProgress(p, 0, AchieveInfo.Score));
        Assert.True(ach.Remove(p, 128000));
        Assert.False(ach.Remove(p, 128000));
        Assert.Null(AchievementLog.Of(p).Find(128000));
    }
}

public sealed class BankTests
{
    [Fact]
    public void DepositAndWithdraw()
    {
        var store = new CountingStore();
        var world = M5Data.World(M5Data.Data(), store);
        var p = M5Data.Player(out var client);
        p.Character.Zeny = 1000;

        Assert.Equal(BankDepositAck.Success, Bank.Deposit(world, p, 600));
        Assert.Equal((400, 600), (p.Character.Zeny, AccountPoints.Of(world, p).BankVault));
        Assert.Equal(BankDepositAck.NoMoney, Bank.Deposit(world, p, 401));
        Assert.Equal(BankDepositAck.Overflow, Bank.Deposit(world, p, 0));
        Assert.Equal(BankWithdrawAck.NoMoney, Bank.Withdraw(world, p, 601));
        Assert.Equal(BankWithdrawAck.Success, Bank.Withdraw(world, p, 100));
        Assert.Equal((500, 500), (p.Character.Zeny, AccountPoints.Of(world, p).BankVault));
        Assert.Equal(2, store.Commits);
        Assert.Equal(500, client.Of<ZcLongparChange>().Last().Amount);
        var ack = Bank.DepositAck(world, p, BankDepositAck.Success);
        Assert.Equal((500L, 500), (ack.Money, ack.Zeny));
    }

    [Fact]
    public void VaultLimitAndZenyLimit()
    {
        var world = M5Data.World(M5Data.Data());
        var p = M5Data.Player(out _);
        p.Character.Zeny = 10;
        AccountPoints.Of(world, p).BankVault = int.MaxValue - 5;
        Assert.Equal(BankDepositAck.Overflow, Bank.Deposit(world, p, 10));
        p.Character.Zeny = int.MaxValue - 1;
        Assert.Equal(BankWithdrawAck.UnknownError, Bank.Withdraw(world, p, 10));
    }

    [Fact]
    public void FailedWriteKeepsZenyAndVault()
    {
        var world = M5Data.World(M5Data.Data(), new FailingStore());
        var p = M5Data.Player(out var client);
        p.Character.Zeny = 1000;
        Assert.Equal(BankDepositAck.Error, Bank.Deposit(world, p, 600));
        Assert.Equal((1000, 0), (p.Character.Zeny, AccountPoints.Of(world, p).BankVault));
        Assert.Equal(1000, client.Of<ZcLongparChange>().Last().Amount); // the client is told the old zeny again
    }
}

public sealed class CashShopTests
{
    private static (GameWorld World, CashShopDb Db) Setup(IEconomyStore? store = null)
    {
        var db = new CashShopDb();
        db.Put(CashShopTab.New, M5Data.Item("Red_Potion"), 10);
        db.Put(CashShopTab.Hot, M5Data.Item("Knife"), 100);
        return (M5Data.World(M5Data.Data(cash: db), store), db);
    }

    [Fact]
    public void BuysAndTakesPoints()
    {
        var (world, db) = Setup(new CountingStore());
        var p = M5Data.Player(out var client);
        AccountPoints.Of(world, p).Cash = 500;
        AccountPoints.Of(world, p).Kafra = 20;

        var r = CashShop.BuyList(world, db, p, 20, [(M5Data.Item("Red_Potion"), 5, 0), (M5Data.Item("Knife"), 2, 1)]);

        Assert.Equal(CashShopResult.Success, r);
        Assert.Equal((500 - (50 + 200 - 20), 0), (AccountPoints.Of(world, p).Cash, AccountPoints.Of(world, p).Kafra));
        Assert.Equal(5, InventoryOps.Count(p, M5Data.Item("Red_Potion")));
        Assert.Equal(2, p.Inventory.Count(i => i.NameId == M5Data.Item("Knife"))); // not stackable: one at a time
        var results = client.Of<ZcSePcBuyCashitemResult>().ToList();
        Assert.Equal(3, results.Count); // one per add
        Assert.All(results, x => Assert.Equal(0, x.Result));
        Assert.Equal(270u, results[^1].CashPoints);
    }

    [Fact]
    public void Refusals()
    {
        var (world, db) = Setup();
        var p = M5Data.Player(out var client);
        AccountPoints.Of(world, p).Cash = 30;
        var potion = M5Data.Item("Red_Potion");
        Assert.Equal(CashShopResult.ShortageCash, CashShop.BuyList(world, db, p, 0, [(potion, 5, 0)]));
        Assert.Equal(CashShopResult.UnknownItem, CashShop.BuyList(world, db, p, 0, [(potion, 1, 1)])); // not in that tab
        Assert.Equal(CashShopResult.Unknown, CashShop.BuyList(world, db, p, 0, [(potion, 100, 0)])); // over 99
        Assert.Equal(CashShopResult.Unknown, CashShop.BuyList(world, db, p, 0, [(potion, 1, 9)])); // tab out of range
        p.Status.MaxWeight = 1;
        Assert.Equal(CashShopResult.InventoryWeight, CashShop.BuyList(world, db, p, 0, [(potion, 1, 0)]));
        Assert.Equal(30, AccountPoints.Of(world, p).Cash);
        Assert.Equal(0, InventoryOps.Count(p, potion));
        Assert.Equal(5, client.Of<ZcSePcBuyCashitemResult>().Count());
    }

    /// <summary>
    /// Two lines of one stackable item that fit one by one but not together (MAX_AMOUNT 30000): refused before anything
    /// is paid. The add of the second line used to fail after the first line's items were given and announced, and only
    /// the points came back (free items).
    /// </summary>
    [Fact]
    public void LinesOfOneItemOverTheStackChangeNothing()
    {
        var (world, db) = Setup(new CountingStore());
        var p = M5Data.Player(out var client);
        p.Status.MaxWeight = int.MaxValue;
        AccountPoints.Of(world, p).Cash = 500;
        var potion = M5Data.Item("Red_Potion");
        p.Inventory.Add(new InventoryItem { Index = 0, NameId = potion, Amount = InventoryOps.MaxAmount - 50, Identify = true });

        Assert.Equal(CashShopResult.OverProductTotalCount, CashShop.BuyList(world, db, p, 0, [(potion, 30, 0), (potion, 30, 0)]));
        Assert.Equal(500, AccountPoints.Of(world, p).Cash);
        Assert.Equal(InventoryOps.MaxAmount - 50, InventoryOps.Count(p, potion));
        Assert.Equal(CashShopResult.OverProductTotalCount, client.Of<ZcSePcBuyCashitemResult>().Single().Result);
        Assert.Empty(client.Of<ZcItemPickupAck>());
    }

    [Fact]
    public void FailedWriteGivesBackPoints()
    {
        var (world, db) = Setup(new FailingStore());
        var p = M5Data.Player(out var client);
        AccountPoints.Of(world, p).Cash = 500;
        Assert.Equal(CashShopResult.ErrorSystem, CashShop.BuyList(world, db, p, 0, [(M5Data.Item("Red_Potion"), 5, 0)]));
        Assert.Equal(500, AccountPoints.Of(world, p).Cash);
        Assert.Equal(0, InventoryOps.Count(p, M5Data.Item("Red_Potion")));
        Assert.Equal(CashShopResult.ErrorSystem, client.Of<ZcSePcBuyCashitemResult>().Single().Result);
    }

    [Fact]
    public void ListSendsFilledTabs()
    {
        var (_, db) = Setup();
        var packets = CashShop.List(db).ToList();
        Assert.Equal(2, packets.Count);
        Assert.Equal((short)CashShopTab.New, packets[0].TabNum);
        Assert.Equal(10u, packets[0].Items.Single().Price);
        Assert.Equal(1, packets[1].Count);
    }

    [Fact]
    public void PointsAddAndPay()
    {
        var world = M5Data.World(M5Data.Data());
        var p = M5Data.Player(out _);
        Assert.Equal(100, CashShop.GetCash(world, p, 100, 0));
        Assert.Equal(7, CashShop.GetCash(world, p, 0, 7));
        Assert.False(CashShop.PayCash(world, p, 200, 0));
        Assert.True(CashShop.PayCash(world, p, 50, 7));
        Assert.Equal((57, 0), (AccountPoints.Of(world, p).Cash, AccountPoints.Of(world, p).Kafra));
        // pc_paycash: Kafra points above the price make the cash part negative, so the difference goes to the cash points
        AccountPoints.Of(world, p).Kafra = 100;
        Assert.True(CashShop.PayCash(world, p, 10, 100));
        Assert.Equal((57 + 90, 0), (AccountPoints.Of(world, p).Cash, AccountPoints.Of(world, p).Kafra));
    }

    private sealed class FakeVars : ICharVariables
    {
        public readonly Dictionary<(int, string), long> Values = [];
        public bool Loaded = true;
        public bool IsLoaded(int charId) => Loaded;
        public long GetNum(int charId, string name) => Values.GetValueOrDefault((charId, name));
        public bool SetNum(int charId, string name, long value) { Values[(charId, name)] = value; return true; }
    }

    [Fact]
    public void PointsAreTheSharedAccountVariables()
    {
        // #CASHPOINTS written by a script is what the cash shop sees, and a purchase is what the script reads next
        var vars = new FakeVars();
        var (world, db) = Setup();
        world.CharVariables = vars;
        var p = M5Data.Player(out _);
        vars.SetNum(p.CharId, AccountPoints.CashVar, 300);
        Assert.Equal(300, AccountPoints.Of(world, p).Cash);
        var potion = M5Data.Item("Red_Potion");
        Assert.Equal(CashShopResult.Success, CashShop.BuyList(world, db, p, 0, [(potion, 2, 0)]));
        Assert.Equal(300 - 2 * 10, vars.GetNum(p.CharId, AccountPoints.CashVar));
        Assert.Equal(CashShopResult.Success, CashShop.BuyList(world, db, p, 0, [(potion, 1, 0)]));
        Assert.Equal(270, vars.GetNum(p.CharId, AccountPoints.CashVar));
        // a failed write puts the variable back
        var failing = M5Data.World(world.Data, new FailingStore());
        failing.CharVariables = vars;
        Assert.Equal(CashShopResult.ErrorSystem, CashShop.BuyList(failing, db, p, 0, [(potion, 1, 0)]));
        Assert.Equal(270, vars.GetNum(p.CharId, AccountPoints.CashVar));
        // not loaded (logged out): the local value, which keeps the last value written
        vars.Loaded = false;
        vars.SetNum(p.CharId, AccountPoints.CashVar, 999);
        Assert.Equal(270, AccountPoints.Of(world, p).Cash);
    }

    [Fact]
    public void LoadsEmptyRathenaTable()
    {
        // rathena's db/item_cash.yml only imports db/import/item_cash.yml
        var db = CashShopDb.Load(TestData.Paths, TestData.Items);
        Assert.NotNull(db);
    }
}

public sealed class ClanTests
{
    private static ClanService Clans()
    {
        var s = new ClanService();
        s.Load([
            new Social.Clan { Id = 1, Name = "Swordman Clan", Master = "Raffam Oranpere", Map = "prontera", MaxMember = 500,
                Alliances = [new ClanAlliance(3, 0, "Golden Mace Clan")] },
            new Social.Clan { Id = 2, Name = "Arcwand Clan", Master = "Devon Aire", Map = "geffen", MaxMember = 500,
                Alliances = [new ClanAlliance(3, 0, "Golden Mace Clan"), new ClanAlliance(4, 1, "Crossbow Clan")] },
        ]);
        return s;
    }

    [Fact]
    public void JoinSendsInfoAndCount()
    {
        var clans = Clans();
        var p = M5Data.Player(out var client);
        Assert.False(clans.Join(p, 9));
        Assert.True(clans.Join(p, 2));
        Assert.False(clans.Join(p, 1)); // already in one
        Assert.Equal(2, p.Character.ClanId);
        var info = client.Of<ZcClaninfo>().Single();
        Assert.Equal("geffen.gat", System.Text.Encoding.Latin1.GetString(info.Map));
        Assert.Equal((1, 1), ((int)info.AllyCount, (int)info.AntagonistCount));
        Assert.Equal(["Golden Mace Clan", "Crossbow Clan"], info.Names.Select(n => System.Text.Encoding.Latin1.GetString(n.Name)));
        Assert.Equal((short)1, client.Of<ZcNotifyClanConnectinfo>().Single().NumConnect);
        Assert.Equal((short)500, client.Of<ZcNotifyClanConnectinfo>().Single().NumTotal);
    }

    [Fact]
    public void ChatGoesToOnlineMembers()
    {
        var clans = Clans();
        var a = M5Data.Player(out var ca);
        var b = M5Data.Player(out var cb);
        var other = M5Data.Player(out var co);
        clans.Join(a, 1);
        clans.Join(b, 1);
        clans.Join(other, 2);
        var text = System.Text.Encoding.Latin1.GetBytes(a.Character.Name + " : hello\0");
        Assert.True(clans.Message(a, text));
        Assert.False(clans.Message(a, System.Text.Encoding.Latin1.GetBytes("someone else : hi"))); // not the sender's name
        var got = cb.Of<ZcNotifyClanChat>().Single();
        Assert.Equal(a.Character.Name + " : hello\0", System.Text.Encoding.Latin1.GetString(got.Message));
        Assert.Single(ca.Of<ZcNotifyClanChat>());
        Assert.Empty(co.Of<ZcNotifyClanChat>());
    }

    [Fact]
    public void LeaveAndLogout()
    {
        var clans = Clans();
        var a = M5Data.Player(out var ca);
        var b = M5Data.Player(out var cb);
        clans.Join(a, 1);
        clans.Join(b, 1);
        Assert.Equal(2, clans.OnlineCount(1));
        clans.MemberLeft(b); // logout keeps the clan id
        Assert.Equal(1, b.Character.ClanId);
        Assert.Equal(1, clans.OnlineCount(1));
        Assert.Equal((short)1, ca.Of<ZcNotifyClanConnectinfo>().Last().NumConnect);
        Assert.True(clans.Leave(a));
        Assert.Equal(0, a.Character.ClanId);
        Assert.Single(ca.Of<ZcAckClanLeave>());
        Assert.False(clans.Leave(a));
        clans.MemberJoined(b); // login again
        Assert.Equal(1, clans.OnlineCount(1));
    }
}

public sealed class FamilyTests
{
    [Fact]
    public void WeddingSkillsSurviveTreeRecalculationAndReset()
    {
        // pc_calc_skilltree keeps a wedding skill that has a level (IsWedding only blocks learning it, pc.cpp:2733-2738;
        // WE_CALLBABY is in every job's tree, skill_tree.yml) and pc_resetskill skips wedding skills.
        var data = SkillData_.Data();
        var p = M5Data.Player(out _);
        p.Character.Class = 1; // Swordman
        p.Character.JobLevel = 10;
        SkillTree.Calc(p, data);
        Assert.DoesNotContain(Family.WeCallBaby, p.SkillState.Tree); // not learnable without the adoption
        Family.BecomeParent(p, data, 12345, null);
        Assert.Equal(1, p.Skills[Family.WeCallBaby]);
        SkillTree.Calc(p, data);
        Assert.Contains(Family.WeCallBaby, p.SkillState.Tree);
        SkillTree.ResetSkill(null, p, data);
        SkillTree.Calc(p, data);
        Assert.Equal(1, p.Skills.GetValueOrDefault(Family.WeCallBaby));
        Assert.Contains(Family.WeCallBaby, p.SkillState.Tree);
        Assert.True(SkillTree.JobChange(null, p, data, 2, 0)); // Mage: still there
        Assert.Contains(Family.WeCallBaby, p.SkillState.Tree);
    }

    [Fact]
    public void MarryAndDivorce()
    {
        var data = M5Data.Data();
        var world = M5Data.World(data);
        var a = M5Data.Player(out var ca);
        var b = M5Data.Player(out var cb);
        Assert.True(Family.CanMarry(a, data) && Family.CanMarry(b, data));
        Family.Marry(a, b.CharId, world.Achievements);
        Family.Marry(b, a.CharId, world.Achievements);
        Assert.False(Family.CanMarry(a, data));
        Assert.Equal(b.CharId, a.Character.PartnerId);

        InventoryOps.Add(a, data, new InventoryItem { NameId = Family.WeddingRingM, Identify = true }, 1);
        Family.Divorce(a, data, b.Character.Name);
        Assert.Equal(0, a.Character.PartnerId);
        Assert.Equal(0, InventoryOps.Count(a, Family.WeddingRingM));
        Assert.Equal(b.Character.Name, System.Text.Encoding.Latin1.GetString(ca.Of<ZcDivorce>().Single().Name));
    }

    [Fact]
    public void BabiesCannotMarry()
    {
        var data = M5Data.Data();
        var p = M5Data.Player(out _);
        p.Character.Class = 4023; // JOB_BABY
        Assert.False(Family.CanMarry(p, data));
    }

    [Fact]
    public void AdoptChecks()
    {
        var data = M5Data.Data();
        var father = M5Data.Player(out var cf);
        var mother = M5Data.Player(out _);
        var baby = M5Data.Player(out var cb);
        Assert.Equal(AdoptResponse.CharacterNotFound, Family.TryAdopt(father, null, baby));
        Assert.Equal(AdoptResponse.MarriedAndParty, Family.TryAdopt(father, mother, baby));
        father.Character.PartnerId = mother.CharId;
        mother.Character.PartnerId = father.CharId;
        father.Character.PartyId = mother.Character.PartyId = baby.Character.PartyId = 7;
        Assert.Equal(AdoptResponse.EquipRings, Family.TryAdopt(father, mother, baby));
        foreach (var (who, ring) in new[] { (father, Family.WeddingRingM), (mother, Family.WeddingRingF) })
        {
            InventoryOps.Add(who, data, new InventoryItem { NameId = ring, Identify = true }, 1);
            who.Inventory.Last().Equip = 0x88; // EQP_ACC
        }
        Assert.Equal(AdoptResponse.Level70, Family.TryAdopt(father, mother, baby));
        Assert.Equal((uint)AdoptReply.Level70, cf.Of<ZcBabymsg>().Single().Msg);
        father.Character.BaseLevel = mother.Character.BaseLevel = 99;
        baby.Character.Class = 7; // JOB_KNIGHT
        Assert.Equal(AdoptResponse.NotNovice, Family.TryAdopt(father, mother, baby));
        baby.Character.Class = 0;
        Assert.Equal(AdoptResponse.Allowed, Family.TryAdopt(father, mother, baby));
        Family.Request(baby, father, mother.AccountId);
        var req = cb.Of<ZcReqBaby>().Single();
        Assert.Equal(((uint)father.AccountId, (uint)mother.AccountId), (req.Aid, req.PartnerAid));
        Assert.Equal(AdoptResponse.AlreadyAdopted, Family.TryAdopt(father, mother, baby)); // invite pending
    }

    [Fact]
    public void WeddingEffectGoesToTheArea()
    {
        var map = new MapInstance(TestData.Grid("....", "...."), new SystemClock()) { Data = M5Data.Data() };
        var p = M5Data.Player(out var client);
        map.Actor.Post(() =>
        {
            map.Add(p);
            Family.WeddingEffect(map, p);
        });
        map.Actor.Pump();
        Assert.Equal(p.Id, client.Of<ZcCongratulation>().Single().Gid);
    }
}
