// The Economy service of the Game API (ICashShopApi, IBankApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.M5.cs:
// Game API of the smaller M5 systems (GameApi/M5Systems.cs): achievements, cash points and the cash shop,
// the bank, clans, marriage and adoption. The work is in Core/Achievements, Core/Economy and Core/Social;
// this file checks permissions, finds the players and runs each change on the player's map queue.
using RoServer.Core.Achievements;
using RoServer.Core.Economy;
using RoServer.Core.Social;
using RoServer.Core.Units;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class EconomyApiService : ApiServiceBase, IEconomyApi
{
    internal EconomyApiService(GameApiFacade api) : base(api) { }

    // ---------------------------------------------------------------- Cash shop

    ApiResult<CashPoints> ICashShopApi.GetPoints(CallContext ctx)
    {
        if (Denied(ctx, "CashShop.GetPoints")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => ApiResult<CashPoints>.Success(Points(p)));
    }

    private CashPoints Points(Player p) => new(AccountPoints.Of(_world, p).Cash, AccountPoints.Of(_world, p).Kafra);

    ApiResult<CashPoints> ICashShopApi.AddPoints(CallContext ctx, int cash, int kafra)
    {
        if (Denied(ctx, "CashShop.AddPoints")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (cash == 0 && kafra == 0) return ResultCode.InvalidArgument;
        if ((cash < 0 && kafra > 0) || (cash > 0 && kafra < 0)) return ResultCode.InvalidArgument;
        return OnMapSync(p, () =>
        {
            var failed = false;
            var ok = EconomyWrite.Run(_world, p, () =>
            {
                if (cash < 0 || kafra < 0)
                {
                    // pc_paycash(price = cash + kafra, points = kafra)
                    var price = -(long)cash - kafra;
                    if (price > int.MaxValue || !Economy.CashShop.PayCash(_world, p, (int)price, -kafra)) { failed = true; return false; }
                    return true;
                }
                if (cash > 0) Economy.CashShop.GetCash(_world, p, cash, 0);
                if (kafra > 0) Economy.CashShop.GetCash(_world, p, 0, kafra);
                return true;
            });
            if (failed) return ResultCode.NotEnoughZeny;
            return ok ? ApiResult<CashPoints>.Success(Points(p)) : ResultCode.Unavailable;
        });
    }

    ApiResult<int> ICashShopApi.Buy(CallContext ctx, IReadOnlyList<CashShopPurchase> items, int kafraPoints)
    {
        if (Denied(ctx, "CashShop.Buy")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (items.Count == 0) return ResultCode.InvalidArgument;
        var list = items.Select(i => (i.ItemId, i.Amount, i.Tab)).ToList();
        return OnMapSync(p, () =>
        {
            var r = Economy.CashShop.BuyList(_world, _world.Data.CashShop, p, kafraPoints, list);
            return r == CashShopResult.Success ? ApiResult<int>.Success(r) : new ApiResult<int>(ResultCode.Unavailable, r);
        });
    }

    // ---------------------------------------------------------------- Bank

    ApiResult<long> IBankApi.Balance(CallContext ctx)
    {
        if (Denied(ctx, "Bank.Balance")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => ApiResult<long>.Success(AccountPoints.Of(_world, p).BankVault));
    }

    ApiResult<int> IBankApi.Deposit(CallContext ctx, int zeny)
    {
        if (Denied(ctx, "Bank.Deposit")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var r = Economy.Bank.Deposit(_world, p, Math.Max(0, zeny));
            p.Send(Economy.Bank.DepositAck(_world, p, r));
            return r == BankDepositAck.Success ? ApiResult<int>.Success(0) : new ApiResult<int>(ResultCode.Unavailable, (int)r);
        });
    }

    ApiResult<int> IBankApi.Withdraw(CallContext ctx, int zeny)
    {
        if (Denied(ctx, "Bank.Withdraw")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var r = Economy.Bank.Withdraw(_world, p, Math.Max(0, zeny));
            p.Send(Economy.Bank.WithdrawAck(_world, p, r));
            return r == BankWithdrawAck.Success ? ApiResult<int>.Success(0) : new ApiResult<int>(ResultCode.Unavailable, (int)r);
        });
    }
}
