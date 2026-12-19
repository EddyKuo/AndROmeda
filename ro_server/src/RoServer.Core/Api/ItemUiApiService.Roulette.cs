// Part of the ItemUi service of the Game API (ItemUiApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.ItemUi.Roulette.cs:
// ItemUi roulette operations (GameApi/ItemUi.Roulette.cs). Rules: Items/Roulette.cs; this file checks the caller
// and runs on the subject's map queue (P3).
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService
{
    private RouletteOutcome Outcome(Units.Player p, int result)
    {
        var st = Roulette.Points(_world, p);
        var level = _world.Data.ItemUi.Roulette.Level(st.RoulettePrizeStage);
        var cell = st.RoulettePrizeIdx >= 0 && st.RoulettePrizeIdx < level.Count ? level[st.RoulettePrizeIdx] : null;
        return new RouletteOutcome(result, st.RoulettePrizeStage, st.RoulettePrizeIdx, cell?.ItemId ?? 0, cell?.Amount ?? 0,
            st.RouletteBonusItemId, new RoulettePoints(st.RouletteGold, st.RouletteSilver, st.RouletteBronze));
    }

    public ApiResult OpenRoulette(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.OpenRoulette")) return ResultCode.NotPermitted;
        if (!Roulette.Enabled(_world.Data)) return ResultCode.Unavailable;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => { lock (_random) Roulette.Open(_world, p, _random); return ApiResult.Success; });
    }

    public ApiResult<RouletteOutcome> SpinRoulette(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.SpinRoulette")) return ResultCode.NotPermitted;
        if (!Roulette.Enabled(_world.Data)) return ResultCode.Unavailable;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<RouletteOutcome>>(p, () =>
        {
            RouletteGenerate? r;
            lock (_random) r = Roulette.Generate(_world, p, _random);
            return r is { } result ? ApiResult<RouletteOutcome>.Success(Outcome(p, (int)result)) : ResultCode.Unavailable;
        });
    }

    public ApiResult<RouletteOutcome> ClaimRoulette(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.ClaimRoulette")) return ResultCode.NotPermitted;
        if (!Roulette.Enabled(_world.Data)) return ResultCode.Unavailable;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<RouletteOutcome>>(p, () =>
        {
            var st = ItemUiState.Of(p);
            var (stage, idx) = (st.RoulettePrizeStage, st.RoulettePrizeIdx);
            RouletteRecv? r;
            lock (_random) r = Roulette.Claim(_world, p, _random);
            if (r is not { } result) return ResultCode.Unavailable;
            var o = Outcome(p, (int)result);
            // report the cell that was claimed, not the reset state
            var level = _world.Data.ItemUi.Roulette.Level(stage);
            var cell = idx >= 0 && idx < level.Count ? level[idx] : null;
            return ApiResult<RouletteOutcome>.Success(o with { Stage = stage, Index = idx, ItemId = cell?.ItemId ?? 0, Amount = cell?.Amount ?? 0 });
        });
    }

    public ApiResult<RoulettePoints> GetRoulettePoints(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.GetRoulettePoints")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var st = Roulette.Points(_world, p);
            return ApiResult<RoulettePoints>.Success(new RoulettePoints(st.RouletteGold, st.RouletteSilver, st.RouletteBronze));
        });
    }

    public ApiResult<RoulettePoints> AddRoulettePoints(CallContext ctx, int gold, int silver, int bronze)
    {
        if (Denied(ctx, "ItemUi.AddRoulettePoints")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<RoulettePoints>>(p, () =>
        {
            var st = Roulette.Points(_world, p);
            long g = (long)st.RouletteGold + gold, s = (long)st.RouletteSilver + silver, b = (long)st.RouletteBronze + bronze;
            if (g < 0 || s < 0 || b < 0 || g > int.MaxValue || s > int.MaxValue || b > int.MaxValue) return ResultCode.InvalidArgument;
            Roulette.SetPoints(_world, p, gold: (int)g, silver: (int)s, bronze: (int)b);
            return ApiResult<RoulettePoints>.Success(new RoulettePoints((int)g, (int)s, (int)b));
        });
    }
}
