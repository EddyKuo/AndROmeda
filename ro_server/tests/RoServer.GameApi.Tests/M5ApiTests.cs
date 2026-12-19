// A1 contract tests of the M5 groups (GameApi/M5Systems.cs): Achievement, CashShop, Bank, Clan, Family.
using RoServer.Core.Achievements;
using RoServer.Core.Economy;
using RoServer.Core.Items;
using RoServer.GameApi;
using RoServer.Protocol;

namespace RoServer.GameApi.Tests;

public sealed class M5ApiTests : IDisposable
{
    private readonly TestWorld _w = new();
    public void Dispose() => _w.Dispose();

    private static List<T> Sent<T>(RoServer.Core.Units.Player p)
    {
        var c = (FakeClient)p.Client;
        lock (c.Sent) return c.Sent.OfType<T>().ToList();
    }

    [Fact]
    public void AchievementResultCodes()
    {
        var p = _w.AddPlayer("Ach");
        var ctx = TestWorld.Npc(p);
        var api = _w.Api.Achievement;
        Assert.Equal(ResultCode.NotFound, api.Add(ctx, 1).Code);
        Assert.Equal(ResultCode.NoSubject, api.Add(ctx with { Subject = 0 }, 128000).Code);
        Assert.Equal(ResultCode.NotPermitted, api.Add(new CallContext(Caller.McpTool(McpLevel.Observe), p.CharId), 128000).Code);
        Assert.Equal(ResultCode.Ok, api.Add(ctx, 128001).Code);
        Assert.Equal(ResultCode.Unavailable, api.Add(ctx, 128001).Code);
        Assert.False(api.Exists(ctx, 128001).Value);
        Assert.Equal(ResultCode.Ok, api.Update(ctx, 128001, AchieveInfo.Count1, 7).Code);
        Assert.Equal(7, api.Info(ctx, 128001, AchieveInfo.Count1).Value);
        Assert.Equal(ResultCode.InvalidArgument, api.Update(ctx, 128001, 99, 1).Code);
        Assert.Equal(ResultCode.Ok, api.Complete(ctx, 128000).Code);
        Assert.True(api.Exists(ctx, 128000).Value);
        Assert.Equal(1, api.Info(ctx, 128000, AchieveInfo.Complete).Value);
        Assert.Equal(-1, api.Info(ctx, 128002, AchieveInfo.Count1).Value);
        var summary = api.Get(ctx, p.CharId).Value!;
        Assert.Equal(10, summary.TotalScore);
        Assert.Contains(summary.Achievements, a => a.Id == 128000 && a.Completed);
        Assert.Equal(ResultCode.NotFound, api.Get(ctx, 999_999).Code);
        Assert.Equal(ResultCode.Ok, api.Remove(ctx, 128001).Code);
        Assert.Equal(ResultCode.Unavailable, api.Remove(ctx, 128001).Code);
        Assert.NotEmpty(Sent<ZcAchUpdate>(p));
    }

    [Fact]
    public void CashPointsAndPurchase()
    {
        var p = _w.AddPlayer("Cash");
        var ctx = TestWorld.Npc(p);
        var api = _w.Api.Economy;
        Assert.Equal(new CashPoints(0, 0), api.GetPoints(ctx).Value);
        Assert.Equal(ResultCode.InvalidArgument, api.AddPoints(ctx, 0, 0).Code);
        Assert.Equal(new CashPoints(100, 5), api.AddPoints(ctx, 100, 5).Value);
        Assert.Equal(ResultCode.NotEnoughZeny, api.AddPoints(ctx, -200, 0).Code);
        Assert.Equal(new CashPoints(70, 0), api.AddPoints(ctx, -30, -5).Value); // pay 35: 5 Kafra points, 30 cash
        var potion = _w.World.Data.Items.Get("Red_Potion")!.Id;
        _w.World.Data.CashShop.Put(CashShopTab.Consumables, potion, 7);
        Assert.Equal(ResultCode.InvalidArgument, api.Buy(ctx, [], 0).Code);
        var fail = api.Buy(ctx, [new CashShopPurchase(potion, 1, 0)], 0);
        Assert.Equal((ResultCode.Unavailable, CashShopResult.UnknownItem), (fail.Code, fail.Value));
        Assert.Equal(ResultCode.Ok, api.Buy(ctx, [new CashShopPurchase(potion, 10, (int)CashShopTab.Consumables)], 0).Code);
        Assert.Equal(0, api.GetPoints(ctx).Value!.Cash);
        Assert.Equal(10, InventoryOps.Count(p, potion));
        Assert.Equal(ResultCode.NotPermitted, api.Buy(new CallContext(Caller.Gm(p.AccountId, 99), p.CharId), [new CashShopPurchase(potion, 1, 6)], 0).Code);
    }

    [Fact]
    public void BankResultCodes()
    {
        var p = _w.AddPlayer("Banker");
        p.Character.Zeny = 500;
        var ctx = TestWorld.Npc(p);
        var api = _w.Api.Economy;
        Assert.Equal(0, api.Balance(ctx).Value);
        Assert.Equal(ResultCode.Ok, api.Deposit(ctx, 300).Code);
        var noMoney = api.Deposit(ctx, 300);
        Assert.Equal((ResultCode.Unavailable, (int)BankDepositAck.NoMoney), (noMoney.Code, noMoney.Value));
        Assert.Equal(300, api.Balance(ctx).Value);
        Assert.Equal(ResultCode.Ok, api.Withdraw(ctx, 100).Code);
        Assert.Equal((int)BankWithdrawAck.NoMoney, api.Withdraw(ctx, 1000).Value);
        Assert.Equal((300, 200L), (p.Character.Zeny, api.Balance(ctx).Value));
        Assert.Equal(ResultCode.NoSubject, api.Deposit(ctx with { Subject = 0 }, 1).Code);
        Assert.NotEmpty(Sent<ZcAckBankingDeposit>(p));
    }

    [Fact]
    public void ClanResultCodes()
    {
        _w.World.Clans.Load([new RoServer.Core.Social.Clan { Id = 1, Name = "Swordman Clan", Master = "Raffam Oranpere", Map = "prontera", MaxMember = 500 }]);
        var p = _w.AddPlayer("Clanner");
        var ctx = TestWorld.Npc(p);
        var api = _w.Api.Clan;
        Assert.Equal(ResultCode.NotFound, api.Get(ctx, 9).Code);
        Assert.Equal(ResultCode.NotFound, api.Join(ctx, 9).Code);
        Assert.Equal(ResultCode.Unavailable, api.Leave(ctx).Code);
        Assert.Equal(ResultCode.Ok, api.Join(ctx, 1).Code);
        Assert.Equal(ResultCode.Unavailable, api.Join(ctx, 1).Code);
        Assert.Equal(1, api.Of(ctx).Value);
        Assert.Equal(1, api.Get(ctx, 1).Value!.Online);
        Assert.Equal(ResultCode.Ok, api.Leave(ctx).Code);
        Assert.Equal(0, api.Of(ctx).Value);
    }

    [Fact]
    public async Task FamilyResultCodes()
    {
        var a = _w.AddPlayer("Groom");
        var b = _w.AddPlayer("Bride");
        var ctx = TestWorld.Npc(a);
        var api = _w.Api.Family;
        Assert.Equal(ResultCode.NotFound, api.Marry(ctx, "Nobody").Code);
        Assert.Equal(ResultCode.Unavailable, api.Marry(ctx, "Groom").Code);
        Assert.Equal(ResultCode.Unavailable, (await api.Divorce(ctx)).Code);
        Assert.Equal(ResultCode.Ok, api.Marry(ctx, "Bride").Code);
        Assert.Equal(ResultCode.Unavailable, api.Marry(ctx, "Bride").Code);
        Assert.Equal(new FamilyInfo(b.CharId, 0, 0, 0, true), api.Get(ctx).Value);
        Assert.Equal(a.CharId, api.Get(TestWorld.Npc(b)).Value!.PartnerId);
        Assert.Equal(ResultCode.Ok, api.WeddingEffect(ctx, 0).Code);
        Assert.Equal(ResultCode.NotFound, api.WeddingEffect(ctx, 12345).Code);
        Assert.NotEmpty(Sent<ZcCongratulation>(b)); // b stands next to a
        Assert.Equal(2, api.Adopt(ctx, a.CharId, b.CharId).Value); // ADOPT_MARRIED_AND_PARTY: no party
        Assert.Equal(ResultCode.NotFound, api.Adopt(ctx, a.CharId, 999_999).Code);
        Assert.Equal(ResultCode.Ok, (await api.Divorce(ctx)).Code);
        Assert.Equal(0, api.Get(TestWorld.Npc(b)).Value!.PartnerId);
        Assert.Single(Sent<ZcDivorce>(b));
    }
}
