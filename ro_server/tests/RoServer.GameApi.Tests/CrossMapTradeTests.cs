// trade50: trading between players on two maps (05-rathena-diff §7.3 -> §7.4). rAthena drops the distance and the
// same-map checks for a group with @trade (trade.cpp:79-84, 142-149) and map_id2sd finds the partner on any map.
// ro_server runs each side on its own map actor (Core/Items/Trade.Remote.cs); these tests drive the two actors
// (prontera, izlude) and hold one of them where a race needs it. A same-map trade with the same deal is the contract
// for the packets each client gets.
using RoServer.Core.Items;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class CrossMapTradeTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();
    private const int RedPotion = 501, Knife = 1201, Admin = 99;

    private MapInstance Prontera => _w.World.Map("prontera")!;
    private MapInstance Izlude => _w.World.Map("izlude")!;

    private static List<IPacket> Sent(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) return c.Sent.ToList(); }
    private static void Clear(Player p) { var c = (FakeClient)p.Client; lock (c.Sent) c.Sent.Clear(); }
    private static string Inv(Player p) => string.Join(",", p.Inventory.OrderBy(i => i.NameId).Select(i => $"{i.NameId}x{i.Amount}"));
    private static void Do(MapInstance map, Action job) => OnMap.Run(map, () => { job(); return 0; });

    /// <summary>Lets the messages between the two actors run out (each answer is one more post).</summary>
    private void Settle()
    {
        for (var k = 0; k < 12; k++)
        {
            Do(Prontera, () => { });
            Do(Izlude, () => { });
        }
    }

    private static void WaitFor(Func<bool> condition)
    {
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < until, "timed out");
            Thread.Sleep(5);
        }
    }

    /// <summary>Holds the map's actor until the returned gate is set.</summary>
    private static ManualResetEventSlim Hold(MapInstance map)
    {
        var gate = new ManualResetEventSlim();
        map.Actor.Post(() => gate.Wait(TimeSpan.FromSeconds(20)));
        return gate;
    }

    private (Player A, Player B) Pair(string mapB, int groupA = Admin, int groupB = Admin)
    {
        var a = _w.AddPlayer("XA" + Guid.NewGuid().ToString("N")[..6], "prontera", 156, 191, groupA);
        var b = mapB == "prontera"
            ? _w.AddPlayer("XB" + Guid.NewGuid().ToString("N")[..6], "prontera", 157, 191, groupB)
            : _w.AddPlayer("XB" + Guid.NewGuid().ToString("N")[..6], "izlude", 128, 114, groupB);
        a.Skills[1] = 1; // NV_BASIC: basic_skill_check of clif_parse_TradeRequest (clif.cpp:12516-12519)
        b.Skills[1] = 1;
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(a), new ItemAmount(RedPotion, 10)).Ok);
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(b), new ItemAmount(Knife, 1)).Ok);
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(b), new ItemAmount(RedPotion, 3)).Ok);
        a.Character.Zeny = 1000;
        b.Character.Zeny = 50;
        Settle();
        Clear(a);
        Clear(b);
        return (a, b);
    }

    private static MapInstance At(Player p) => (p.Map ?? p.PendingMap)!;

    /// <summary>Fills the player's inventory until one more Red Potion fits but two do not (status recalcs reset MaxWeight).</summary>
    private void Fill(Player p)
    {
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(6598, 1)).Ok); // weight 10000
        var room = p.Status.MaxWeight - p.Status.Weight;
        var potions = (room - 139 + 69) / 70; // a Red Potion weighs 70
        Assert.True(_w.Api.Inventory.Give(TestWorld.Npc(p), new ItemAmount(RedPotion, potions)).Ok);
        Assert.InRange(p.Status.MaxWeight - p.Status.Weight, 70, 139);
    }

    /// <summary>Request, accept, both deals, OK on both sides; the commit presses are left to the test.</summary>
    private void Open(Player a, Player b, bool knife = true)
    {
        Do(At(a), () => Trade.Request(At(a), a, b.AccountId));
        Settle();
        Do(At(b), () => Trade.Ack(At(b), b, 3));
        Settle();
        Do(At(a), () => Trade.AddItemPacket(At(a), a, a.Inventory.Single(i => i.NameId == RedPotion).Index + 2, 4));
        Do(At(a), () => Trade.AddItemPacket(At(a), a, 0, 300)); // zeny
        if (knife) Do(At(b), () => Trade.AddItemPacket(At(b), b, b.Inventory.Single(i => i.NameId == Knife).Index + 2, 1));
        Do(At(b), () => Trade.AddItemPacket(At(b), b, 0, 20));
        Settle();
        Do(At(a), () => Trade.Ok(At(a), a));
        Settle();
        Do(At(b), () => Trade.Ok(At(b), b));
        Settle();
    }

    private void Deal(Player a, Player b)
    {
        Open(a, b);
        Do(At(a), () => Trade.Commit(At(a), a));
        Settle();
        Do(At(b), () => Trade.Commit(At(b), b));
        Settle();
    }

    /// <summary>What a client got, as type names with the fields that do not depend on ids (contract with a same-map trade).</summary>
    private static List<string> Trace(Player p) => Sent(p).Select(x => x switch
    {
        ZcAckExchangeItem2 r => $"ack {r.Result}",
        ZcAckAddExchangeItem r => $"addack {r.Index} {r.Result}",
        ZcAddExchangeItem3 r => $"add {r.ItemId} {r.Amount}",
        ZcConcludeExchangeItem r => $"lock {r.Who}",
        ZcItemPickupAck r => $"pickup {r.Nameid} {r.Count} {r.Result}",
        ZcLongparChange r => $"long {r.VarId} {r.Amount}",
        ZcParChange r => $"par {r.VarId} {r.Count}",
        _ => x.GetType().Name,
    }).ToList();

    [Fact]
    public void APlayerWithoutTheTradeCommandIsTooFarFromAnotherMap()
    {
        // trade.cpp:79-84: sd->m != target_sd->m -> TRADE_ACK_TOOFAR, after the target's checks. ro_server answered
        // TRADE_ACK_CHARNOTEXIST because it only looked on the requester's map.
        var (a, b) = Pair("izlude", groupA: 0, groupB: 0);
        Do(Prontera, () => Trade.Request(Prontera, a, b.AccountId));
        Settle();
        Assert.Equal(["ack 0"], Trace(a));
        Assert.Empty(Sent(b));
        Assert.Equal(0, TradeState.Of(a).PartnerId);
        Assert.Equal(0, TradeState.Of(b).PartnerId);
    }

    [Fact]
    public void AnAdminTradesWithAnAdminOnAnotherMapLikeOnOneMap()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (sa, sb) = Pair("prontera");
        Deal(sa, sb);
        Assert.False(Trade.IsTrading(sa) || Trade.IsTrading(sb));
        var (traceA, traceB) = (Trace(sa), Trace(sb)); // before the next pair appears next to them
        var (a, b) = Pair("izlude");
        Deal(a, b);

        Assert.Equal("501x6,1201x1", Inv(a));
        Assert.Equal("501x7", Inv(b));
        Assert.Equal((720, 330), (a.Character.Zeny, b.Character.Zeny));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Equal((0, 0), (TradeState.Of(a).PartnerId, TradeState.Of(b).PartnerId));
        Assert.Equal(2, economy.Commits.Count); // one write per trade, both players in it
        Assert.Equal(new[] { a.CharId, b.CharId }.Order(), economy.Commits[1].Order());
        // every client gets what the same trade on one map sends it, in the same order
        Assert.Equal(traceA, Trace(a));
        Assert.Equal(traceB, Trace(b));
        Assert.Contains("ZcExecExchangeItem", Trace(a));
        Assert.Equal((uint)a.AccountId, Sent(b).OfType<ZcReqExchangeItem2>().Single().TargetId);
    }

    [Fact]
    public void ThePlayerWhoPressesTradeFirstMayBeEitherSide()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        Settle();
        Assert.Empty(economy.Commits); // Not yet time for trading.
        Do(Prontera, () => Trade.Commit(Prontera, a));
        Settle();
        Assert.Equal("501x6,1201x1", Inv(a));
        Assert.Equal("501x7", Inv(b));
        Assert.Single(economy.Commits);
    }

    [Fact]
    public void BothPressingTradeAtOnceCommitsOnce()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        for (var round = 0; round < 20; round++)
        {
            var (a, b) = Pair("izlude");
            Open(a, b);
            using var start = new ManualResetEventSlim();
            Prontera.Actor.Post(() => { start.Wait(); Trade.Commit(Prontera, a); });
            Izlude.Actor.Post(() => { start.Wait(); Trade.Commit(Izlude, b); });
            start.Set();
            Settle();
            Assert.Equal("501x6,1201x1", Inv(a));
            Assert.Equal("501x7", Inv(b));
            Assert.Single(Sent(a).OfType<ZcExecExchangeItem>());
            Assert.Single(Sent(b).OfType<ZcExecExchangeItem>());
            Assert.Equal(round + 1, economy.Commits.Count);
        }
    }

    [Fact]
    public void APlayerWithoutTheCommandCannotAcceptFromAnotherMap()
    {
        // trade.cpp:141-149: the answering player needs the command too ("the original character could had warped")
        var (a, b) = Pair("izlude", groupB: 0);
        Do(Prontera, () => Trade.Request(Prontera, a, b.AccountId));
        Settle();
        Assert.Single(Sent(b).OfType<ZcReqExchangeItem2>());
        Do(Izlude, () => Trade.Ack(Izlude, b, 3));
        Settle();
        Assert.Contains(Sent(b), x => x is ZcAckExchangeItem2 { Result: 0 }); // TRADE_ACK_TOOFAR to the one who answered
        Assert.DoesNotContain(Sent(a), x => x is ZcAckExchangeItem2);
        Assert.Equal((0, 0), (TradeState.Of(a).PartnerId, TradeState.Of(b).PartnerId));
    }

    [Fact]
    public void RejectingAndCancellingCloseBothWindows()
    {
        var (a, b) = Pair("izlude");
        Do(Prontera, () => Trade.Request(Prontera, a, b.AccountId));
        Settle();
        Do(Izlude, () => Trade.Ack(Izlude, b, 4)); // reject
        Settle();
        Assert.Contains(Sent(a), x => x is ZcAckExchangeItem2 { Result: 4 });
        Assert.Contains(Sent(b), x => x is ZcAckExchangeItem2 { Result: 4 });
        Assert.Equal((0, 0), (TradeState.Of(a).PartnerId, TradeState.Of(b).PartnerId));

        Open(a, b);
        Clear(a);
        Clear(b);
        Do(Izlude, () => Trade.Cancel(Izlude, b));
        Settle();
        // trade_tradecancel: each side sees its own deal given back, then ZC_CANCEL_EXCHANGE_ITEM
        Assert.Equal(["pickup 501 4 0", "long 20 1000", "ZcCancelExchangeItem"], Trace(a));
        Assert.Equal(["pickup 1201 1 0", "long 20 50", "ZcCancelExchangeItem"], Trace(b));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Equal("501x10", Inv(a));
    }

    [Fact]
    public void ThePartnersWeightIsCheckedOnItsMap()
    {
        var (a, b) = Pair("izlude");
        Do(Prontera, () => Trade.Request(Prontera, a, b.AccountId));
        Settle();
        Do(Izlude, () => Trade.Ack(Izlude, b, 3));
        Settle();
        Fill(b);
        Clear(a);
        Do(Prontera, () => Trade.AddItemPacket(Prontera, a, a.Inventory.Single(i => i.NameId == RedPotion).Index + 2, 2));
        Settle();
        Assert.Contains(Sent(a), x => x is ZcAckAddExchangeItem { Result: (byte)ExItemAdd.FailedOverweight });
        Assert.DoesNotContain(Sent(b), x => x is ZcAddExchangeItem3);
        Do(Prontera, () => Trade.AddItemPacket(Prontera, a, a.Inventory.Single(i => i.NameId == RedPotion).Index + 2, 1));
        Settle();
        Assert.Contains(Sent(a), x => x is ZcAckAddExchangeItem { Result: 0 });
        Assert.Contains(Sent(b), x => x is ZcAddExchangeItem3 { ItemId: RedPotion, Amount: 1 });
        Assert.Equal((a.Inventory.Single(i => i.NameId == RedPotion).Index, 1), TradeState.Of(a).Items[0]);
    }

    [Fact]
    public void AReceiverThatNoLongerTakesAnItemLeavesItWithTheGiverAsOnOneMap()
    {
        // trade.cpp:640-645: pc_additem fails (overweight now) -> clif_additem to the giver, the trade still completes
        void Squeeze(Player b) => Fill(b);
        var (sa, sb) = Pair("prontera");
        Open(sa, sb, knife: false); // the knife would make room first (sd's item i goes before tsd's, trade.cpp:633-665)
        Squeeze(sb);
        Do(Prontera, () => Trade.Commit(Prontera, sa));
        Do(Prontera, () => Trade.Commit(Prontera, sb));
        var (traceA, traceB) = (Trace(sa), Trace(sb));
        var (a, b) = Pair("izlude");
        Open(a, b, knife: false);
        Squeeze(b);
        Do(Prontera, () => Trade.Commit(Prontera, a));
        Settle();
        Do(Izlude, () => Trade.Commit(Izlude, b));
        Settle();
        Assert.Equal(Inv(sa), Inv(a));
        Assert.Equal(Inv(sb), Inv(b));
        Assert.Equal("501x10", Inv(a)); // the potions stayed
        Assert.Contains(Sent(a), x => x is ZcItemPickupAck { Nameid: RedPotion, Count: 4 });
        Assert.Equal(traceA, Trace(a));
        Assert.Equal(traceB, Trace(b));
    }

    [Fact]
    public void AFailedWriteCancelsForBothAndChangesNothing()
    {
        _w.World.Economy = new HookedEconomy { Fail = true };
        var (a, b) = Pair("izlude");
        var before = (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny, a.Status.Weight, b.Status.Weight);
        Deal(a, b);
        Assert.Equal(before, (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny, a.Status.Weight, b.Status.Weight));
        Assert.Contains(Sent(a), x => x is ZcCancelExchangeItem);
        Assert.Contains(Sent(b), x => x is ZcCancelExchangeItem);
        Assert.DoesNotContain(Sent(a), x => x is ZcExecExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcExecExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcItemPickupAck { Nameid: RedPotion, Count: 4 }); // the parked packets never went out
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Null(Trade.Unsettled(b));
    }

    [Fact]
    public void ThePartnerLeavingBeforeItsStepCancelsBoth()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        var gate = Hold(Izlude);
        Izlude.Actor.Post(() => Izlude.Remove(b, VanishType.Retired)); // a logout queued before the commit's step 2
        Do(Prontera, () => Trade.Commit(Prontera, a));
        gate.Set();
        Settle();
        Assert.Empty(economy.Commits);
        Assert.Equal(("501x10", "501x3,1201x1", 1000, 50), (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny));
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Contains(Sent(a), x => x is ZcCancelExchangeItem);
        Assert.Null(Trade.Unsettled(b));
    }

    [Fact]
    public void ThePartnerLeavingAfterItsChangeTakesItBack()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        // step 1 runs, then the hold behind it keeps step 3 (posted by step 2) waiting
        var gate2 = new ManualResetEventSlim();
        Prontera.Actor.Post(() => { Trade.Commit(Prontera, a); });
        Prontera.Actor.Post(() => gate2.Wait(TimeSpan.FromSeconds(20)));
        WaitFor(() => Trade.Unsettled(b) is not null); // step 2 changed the partner
        Assert.Equal("501x7", Inv(b));
        Do(Izlude, () => Izlude.Remove(b, VanishType.Retired)); // logout or warp before step 3
        Assert.Null(Trade.Unsettled(b));
        Assert.Equal("501x3,1201x1", Inv(b)); // taken back on its own actor at once
        Assert.Equal(50, b.Character.Zeny);
        gate2.Set();
        Settle();
        Assert.Empty(economy.Commits);
        Assert.Equal(("501x10", 1000), (Inv(a), a.Character.Zeny));
        Assert.False(Trade.IsTrading(a));
        Assert.Contains(Sent(a), x => x is ZcCancelExchangeItem);
        Assert.DoesNotContain(Sent(a), x => x is ZcExecExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcExecExchangeItem);
    }

    /// <summary>
    /// A roulette claim while the player's cross-map trade is not settled: EconomyCommit refuses without running the add.
    /// The prize waits for the next claim (as after a failed write); it used to be reset, the item lost.
    /// </summary>
    [Fact]
    public void ARouletteClaimDuringAnUnsettledTradeKeepsThePrize()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        var ui = ItemUiState.Of(b);
        var cell = _w.World.Data.ItemUi.Roulette.Level(0)[1];
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        var gate2 = new ManualResetEventSlim();
        Prontera.Actor.Post(() => { Trade.Commit(Prontera, a); });
        Prontera.Actor.Post(() => gate2.Wait(TimeSpan.FromSeconds(20)));
        WaitFor(() => Trade.Unsettled(b) is not null); // step 2 changed the partner, step 3 waits
        var before = Inv(b);
        var recv = OnMap.Run(Izlude, () =>
        {
            ui.RouletteBonusItemId = 0;
            ui.RoulettePrizeStage = 0;
            ui.RoulettePrizeIdx = 1;
            ui.RouletteClaimPrize = true;
            ui.RouletteTick = 0;
            return Roulette.Claim(_w.World, b, new FixedRandom());
        });
        Assert.Equal(RouletteRecv.OverCount, recv);
        Assert.Equal((true, 0, 1), (ui.RouletteClaimPrize, ui.RoulettePrizeStage, ui.RoulettePrizeIdx));
        Assert.Equal(before, Inv(b));

        gate2.Set();
        Settle();
        Assert.Null(Trade.Unsettled(b));
        var count = b.Inventory.Where(i => i.NameId == cell.ItemId).Sum(i => i.Amount);
        Assert.Equal(RouletteRecv.Success, OnMap.Run(Izlude, () => Roulette.Claim(_w.World, b, new FixedRandom())));
        Assert.Equal(count + cell.Amount, b.Inventory.Where(i => i.NameId == cell.ItemId).Sum(i => i.Amount));
        Assert.False(ui.RouletteClaimPrize);
    }

    /// <summary>A guild with the storage skill, p its master and member (if any) in it; 5 Jellopy are stored at index 0.</summary>
    private int GuildWithStorage(Player p, Player? member = null)
    {
        Player[] all = member is null ? [p] : [p, member];
        var store = new MemoryGuildStore
        {
            CharLookup = cid => all.FirstOrDefault(x => x.CharId == cid) is { } c ? new GuildLoad.MemberChar(cid, c.Character.Name, 0, 0, 0, 0, 1, 0) : null,
        };
        _w.World.Guilds.Store = store;
        var g = new Guild { Name = "Trade Guild", Master = p.Character.Name };
        for (var k = 0; k < all.Length; k++)
            (g.Members[k].AccountId, g.Members[k].CharId, g.Members[k].Position) = (all[k].AccountId, all[k].CharId, (short)k);
        g.Positions[0].Mode = (int)GuildPermission.All;
        g.SkillLv[GuildStorage.GdGuildStorage - Core.Data.GuildDb.SkillBase] = 1;
        var id = store.CreateAsync(GuildSnapshot.Of(g)).GetAwaiter().GetResult();
        var storage = new MemoryGuildStorageStore();
        var box = new GuildStorageBox { GuildId = id };
        box.Items.Add(new InventoryItem { NameId = Jellopy, Amount = 5, Identify = true });
        storage.Commit(p, box, []);
        _w.World.Guilds.StorageStore = storage;
        foreach (var x in all) x.Character.GuildId = id; // before the load: guild_sd_check drops members of another guild
        foreach (var x in all) _w.World.Guilds.MemberJoinedAsync(x).GetAwaiter().GetResult();
        return id;
    }

    /// <summary>storage_guild_storageopen; the first one reads the storage and opens it when it arrived.</summary>
    private void OpenGuildStorage(Player p)
    {
        Do(At(p), () => Assert.Equal(GuildStorageOpen.Open, GuildStorage.Open(p, _w.World)));
        WaitFor(() => GuildStorage.IsOpen(p));
    }

    private int GuildLogRows(int id) => _w.World.Guilds.StorageStore.ReadLogAsync(id, 10).GetAwaiter().GetResult().Count;

    private const int Jellopy = 909;

    /// <summary>The deal of Open, committed until b's side is changed and waits for the outcome; the gate lets step 3 run.</summary>
    private ManualResetEventSlim UntilUnsettled(Player a, Player b)
    {
        Do(Izlude, () => Trade.Commit(Izlude, b));
        var gate = new ManualResetEventSlim();
        Prontera.Actor.Post(() => { Trade.Commit(Prontera, a); });
        Prontera.Actor.Post(() => gate.Wait(TimeSpan.FromSeconds(20)));
        WaitFor(() => Trade.Unsettled(b) is not null);
        return gate;
    }

    [Theory] // trade.cpp:152-162: storage_flag is 2 while the guild storage is open. Code review R8-3
    [InlineData("prontera", true)]
    [InlineData("prontera", false)]
    [InlineData("izlude", true)]
    [InlineData("izlude", false)]
    public void AnOpenGuildStorageKeepsATradeFromStarting(string mapB, bool asker)
    {
        var (a, b) = Pair(mapB);
        var busy = asker ? a : b;
        GuildWithStorage(busy);
        OpenGuildStorage(busy);
        Do(At(a), () => Trade.Request(At(a), a, b.AccountId));
        Settle();
        Do(At(b), () => Trade.Ack(At(b), b, 3));
        Settle();
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Equal((0, 0), (TradeState.Of(a).PartnerId, TradeState.Of(b).PartnerId));
        Assert.Equal((byte)TradeAck.Failed, Sent(a).OfType<ZcAckExchangeItem2>().Last().Result);
        Assert.Equal((byte)TradeAck.Failed, Sent(b).OfType<ZcAckExchangeItem2>().Last().Result);
    }

    [Fact] // the write would store b's half of a trade that may still be taken back. Code review R8-3
    public void AGuildStorageMoveDuringAnUnsettledTradeIsRefused()
    {
        _w.World.Economy = new HookedEconomy();
        var (a, b) = Pair("izlude");
        var id = GuildWithStorage(b);
        Open(a, b);
        OpenGuildStorage(b); // a load that arrived late opens it now
        var gate = UntilUnsettled(a, b);
        var before = Inv(b);
        Do(Izlude, () => GuildStorage.Get(Izlude, b, 1, 2));
        Assert.Equal(before, Inv(b));
        Assert.Equal(5, _w.World.Guilds.FindStorage(id)!.Items.Single().Amount);
        Assert.Equal(0, GuildLogRows(id));
        Assert.Equal((byte)AddItemResult.Invalid, Sent(b).OfType<ZcItemPickupAck>().Last().Result);
        gate.Set();
        Settle();
        Do(Izlude, () => GuildStorage.Get(Izlude, b, 1, 2));
        Assert.Equal(2, b.Inventory.Single(i => i.NameId == Jellopy).Amount);
        Assert.Equal(3, _w.World.Guilds.FindStorage(id)!.Items.Single().Amount);
    }

    [Theory] // the guild-bound items are not lost to the refusal: the withdrawal waits for the outcome
    [InlineData(true)]
    [InlineData(false)]
    public void LeavingTheGuildDuringAnUnsettledTradeStillReturnsTheBoundItems(bool writeWorks)
    {
        _w.World.Economy = new HookedEconomy { Fail = !writeWorks };
        var (a, b) = Pair("izlude");
        var id = GuildWithStorage(a, b);
        Do(Izlude, () => b.Inventory.Add(new InventoryItem { Index = 40, NameId = Jellopy, Amount = 2, Bound = 2, Identify = true }));
        Open(a, b);
        var gate = UntilUnsettled(a, b);
        Assert.True(_w.World.Guilds.Leave(b, id, b.AccountId, b.CharId, "bye"));
        Do(Izlude, () => { });
        Assert.Contains(b.Inventory, i => i.Bound == 2);
        Assert.Equal(id, b.Character.GuildId);
        gate.Set();
        WaitFor(() => b.Character.GuildId is null);
        Settle();
        Assert.Null(Trade.Unsettled(b));
        Assert.Equal(writeWorks ? "501x7" : "501x3,1201x1", Inv(b));
        Assert.Contains(_w.World.Guilds.FindStorage(id)!.Items, i => i is { NameId: Jellopy, Amount: 2, Bound: 2 });
    }

    private sealed class FixedRandom : RoServer.Core.IRandom
    {
        public int Next(int maxExclusive) => 0;
        public int Between(int min, int max) => min;
    }

    [Fact]
    public void TheInitiatorLeavingAfterThePartnersChangeTakesItBack()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        var holdPartner = Hold(Izlude); // step 2 waits
        Do(Prontera, () => Trade.Commit(Prontera, a)); // step 1
        var holdInitiator = Hold(Prontera);
        Prontera.Actor.Post(() => Prontera.Remove(a, VanishType.Retired)); // queued before step 3
        holdPartner.Set();
        WaitFor(() => Trade.Unsettled(b) is not null); // step 2 done, step 3 queued behind the removal
        holdInitiator.Set();
        Settle();
        Assert.Empty(economy.Commits);
        Assert.Equal(("501x10", "501x3,1201x1", 1000, 50), (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny));
        Assert.Equal(b.Inventory.Sum(i => (_w.World.Data.Items.Get(i.NameId)?.Weight ?? 0) * i.Amount), b.Status.Weight);
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
        Assert.Null(Trade.Unsettled(b));
        Assert.Contains(Sent(b), x => x is ZcCancelExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcExecExchangeItem);
        Assert.DoesNotContain(Sent(b), x => x is ZcItemPickupAck { Nameid: RedPotion, Count: 4 });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePartnerLoggingOutWhileTheWriteRunsFollowsTheOutcome(bool writeWorks)
    {
        // the decision (step 3) runs on the initiator's actor; the partner leaves on its own actor meanwhile. Its logout
        // save waits for the outcome (MapServer.LeaveAsync: Unsettled, SettleAway): no duplicate, no loss either way
        var economy = new HookedEconomy { Fail = !writeWorks };
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        using var inWrite = new ManualResetEventSlim();
        using var leave = new ManualResetEventSlim();
        economy.During = () =>
        {
            inWrite.Set();
            Assert.True(leave.Wait(TimeSpan.FromSeconds(20)));
        };
        Prontera.Actor.Post(() => Trade.Commit(Prontera, a));
        Assert.True(inWrite.Wait(TimeSpan.FromSeconds(20)));
        Do(Izlude, () => Izlude.Remove(b, VanishType.Retired)); // LeaveAsync's job: off the map, the save snapshot taken
        var outcome = Trade.Unsettled(b);
        Assert.NotNull(outcome);
        Assert.Equal("501x7", Inv(b)); // still changed: the outcome is not known yet
        leave.Set();
        var committed = await outcome!;
        Assert.Equal(writeWorks, committed);
        var retake = Trade.SettleAway(b, _w.World.Data, committed);
        Assert.True(retake); // the logout save snapshot is taken again either way
        Assert.False(Trade.SettleAway(b, _w.World.Data, committed)); // once
        Assert.Null(Trade.Unsettled(b));
        Settle();
        if (writeWorks)
        {
            Assert.Equal(("501x6,1201x1", "501x7", 720, 330), (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny));
            Assert.Contains(Sent(a), x => x is ZcExecExchangeItem);
        }
        else
        {
            Assert.Equal(("501x10", "501x3,1201x1", 1000, 50), (Inv(a), Inv(b), a.Character.Zeny, b.Character.Zeny));
            Assert.Contains(Sent(a), x => x is ZcCancelExchangeItem);
        }
        Assert.False(Trade.IsTrading(a) || Trade.IsTrading(b));
    }

    [Fact]
    public void ThePartnerWarpingWhileTheWriteRunsGetsTheResultOnItsNewMap()
    {
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        using var inWrite = new ManualResetEventSlim();
        using var warped = new ManualResetEventSlim();
        economy.During = () =>
        {
            inWrite.Set();
            Assert.True(warped.Wait(TimeSpan.FromSeconds(20)));
        };
        Prontera.Actor.Post(() => Trade.Commit(Prontera, a));
        Assert.True(inWrite.Wait(TimeSpan.FromSeconds(20)));
        Assert.True(OnMap.Run(Izlude, () => _w.World.WarpNow(b, "geffen", 119, 59).Result)); // pc_setpos: off izlude, loading geffen
        Assert.Equal("geffen", b.PendingMap?.Name);
        Assert.NotNull(Trade.Unsettled(b)); // its map change save waits (MapServer.SaveInBackground)
        Clear(b);
        warped.Set();
        WaitFor(() => Trade.Unsettled(b) is null);
        Assert.Equal(("501x6,1201x1", "501x7"), (Inv(a), Inv(b)));
        Assert.Contains(Sent(b), x => x is ZcItemPickupAck { Nameid: RedPotion, Count: 4 }); // the parked packets, on geffen's actor
        Assert.Equal("ZcExecExchangeItem", Sent(b)[^1].GetType().Name);
        Assert.Single(economy.Commits);
        Assert.False(Trade.IsTrading(b));
    }

    [Fact]
    public void AnEconomyChangeOfAPartnerNotSettledYetIsRefused()
    {
        var (a, b) = Pair("izlude");
        Open(a, b);
        Do(Izlude, () => Trade.Commit(Izlude, b));
        var hold3 = new ManualResetEventSlim();
        Prontera.Actor.Post(() => Trade.Commit(Prontera, a));
        Prontera.Actor.Post(() => hold3.Wait(TimeSpan.FromSeconds(20))); // step 3 waits behind this
        WaitFor(() => Trade.Unsettled(b) is not null);
        var ran = OnMap.Run(Izlude, () => EconomyCommit.Run(null, [b], () => true));
        Assert.False(ran);
        hold3.Set();
        Settle();
        Assert.Null(Trade.Unsettled(b));
        Assert.True(OnMap.Run(Izlude, () => EconomyCommit.Run(null, [b], () => true)));
    }

    [Fact]
    public void TheRequesterLeavingBeforeTheAnswerClosesTheTargetsWindow()
    {
        var (a, b) = Pair("izlude");
        var hold2 = new ManualResetEventSlim();
        Prontera.Actor.Post(() => Trade.Request(Prontera, a, b.AccountId));
        Prontera.Actor.Post(() => hold2.Wait(TimeSpan.FromSeconds(20))); // the answer waits behind this
        WaitFor(() => Sent(b).OfType<ZcReqExchangeItem2>().Any()); // the target got the request
        Prontera.Actor.Post(() => Prontera.Remove(a, VanishType.Retired)); // before the answer
        hold2.Set();
        Settle();
        Assert.Contains(Sent(b), x => x is ZcCancelExchangeItem);
        Assert.Equal(0, TradeState.Of(b).PartnerId);
        Assert.Equal(0, TradeState.Of(a).PartnerId);
    }

    [Fact]
    public void APlayerUnderAMacroCheckMayStillTrade()
    {
        // pc_macro_reporter_process sets PCBLOCK_ALL | PCBLOCK_IMMUNE (pc.cpp:15966); e_pcblock_action_flag has no trade bit
        // and the trade handlers only check pc_cant_act (clif.cpp:12498-12499, pc.hpp:1156-1168), which does not read
        // block_action. So rathena lets the player trade, on one map or across maps, and so does ro_server.
        var economy = new HookedEconomy();
        _w.World.Economy = economy;
        var (a, b) = Pair("izlude");
        ScriptUnits.SetBlock(a, ScriptUnits.PcBlockAll | ScriptUnits.PcBlockImmune, true);
        ScriptUnits.SetBlock(b, ScriptUnits.PcBlockAll | ScriptUnits.PcBlockImmune, true);
        Deal(a, b);
        Assert.Equal(("501x6,1201x1", "501x7"), (Inv(a), Inv(b)));
        Assert.Single(economy.Commits);
    }

    [Fact]
    public void PacketsSentWhileAnAnswerIsOutWaitTheirTurn()
    {
        // two adds in a row: the second one runs after the first one's answer, as rathena runs them one after the other
        var (a, b) = Pair("izlude");
        Do(Prontera, () => Trade.Request(Prontera, a, b.AccountId));
        Settle();
        Do(Izlude, () => Trade.Ack(Izlude, b, 3));
        Settle();
        Clear(a);
        Clear(b);
        var index = a.Inventory.Single(i => i.NameId == RedPotion).Index + 2;
        Do(Prontera, () =>
        {
            Trade.AddItemPacket(Prontera, a, index, 3);
            Trade.AddItemPacket(Prontera, a, index, 9); // more than left: the exploit check cuts it to 7
            Trade.Cancel(Prontera, a);
        });
        Settle();
        Assert.Equal(["addack " + index + " 0", "addack " + index + " 0", "pickup 501 10 0", "ZcCancelExchangeItem"], Trace(a));
        Assert.Equal(["add 501 3", "add 501 7", "ZcCancelExchangeItem"], Trace(b));
    }
}

/// <summary>An economy store that records the players of each write, runs a hook inside it and can fail.</summary>
public sealed class HookedEconomy : IEconomyStore
{
    public bool Fail { get; set; }
    public Action? During { get; set; }
    public List<int[]> Commits { get; } = [];

    public void Commit(IReadOnlyList<Player> players)
    {
        During?.Invoke();
        if (Fail) throw new InvalidOperationException("injected database failure");
        lock (Commits) Commits.Add(players.Select(p => p.CharId).ToArray());
    }
}
