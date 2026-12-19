// Part of the ItemUi service of the Game API (ItemUiApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.ItemUi.Enchant.cs:
// The enchant and enchant grade operations of the ItemUi group (GameApi/ItemUi.Enchant.cs). The rules are in
// Items/ItemEnchant.cs and Items/EnchantGrade.cs; this file checks the caller, finds the subject and runs the rule
// on its map queue (P3).
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService
{
    private static ResultCode Code(EnchantOutcome o) => o switch
    {
        EnchantOutcome.Success or EnchantOutcome.Failed => ResultCode.Ok,
        EnchantOutcome.UnknownGroup or EnchantOutcome.InvalidItem => ResultCode.NotFound,
        EnchantOutcome.NotEnoughZeny => ResultCode.NotEnoughZeny,
        EnchantOutcome.NotEnoughItems => ResultCode.NotEnoughItems,
        _ => ResultCode.Unavailable, // NotOpen, NotAllowed, GradeNotAllowed, StoreFailed
    };

    private ApiResult<EnchantResult> EnchantOp(CallContext ctx, string op, Func<Units.Player, EnchantAttempt> run)
    {
        if (Denied(ctx, op)) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var a = OnMapSync(p, () => run(p));
        var code = Code(a.Outcome);
        return code == ResultCode.Ok ? ApiResult<EnchantResult>.Success(new EnchantResult(a.Outcome == EnchantOutcome.Success, a.EnchantItemId)) : code;
    }

    public ApiResult OpenEnchant(CallContext ctx, long group)
    {
        if (Denied(ctx, "ItemUi.OpenEnchant")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (!_world.Data.ItemUi.Enchants.Exists(group)) return ResultCode.NotFound; // buildin_item_enchant
        return OnMapSync(p, () => ItemEnchant.Open(p, group)) ? ApiResult.Success : ResultCode.Overweight;
    }

    public ApiResult<long> OpenEnchantGroup(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.OpenEnchantGroup")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return ApiResult<long>.Success(OnMapSync(p, () => ItemUiState.Of(p).ItemEnchantIndex));
    }

    public ApiResult<EnchantResult> Enchant(CallContext ctx, long group, int index) =>
        EnchantOp(ctx, "ItemUi.Enchant", p => ItemEnchant.General(p, _world.Data, _world.Economy, _random, group, index));

    public ApiResult<EnchantResult> PerfectEnchant(CallContext ctx, long group, int index, int enchantItemId) =>
        EnchantOp(ctx, "ItemUi.PerfectEnchant", p => ItemEnchant.Perfect(p, _world.Data, _world.Economy, group, index, enchantItemId));

    public ApiResult<EnchantResult> UpgradeEnchant(CallContext ctx, long group, int index, int slot) =>
        EnchantOp(ctx, "ItemUi.UpgradeEnchant", p => ItemEnchant.Upgrade(p, _world.Data, _world.Economy, group, index, slot));

    public ApiResult<EnchantResult> ResetEnchant(CallContext ctx, long group, int index) =>
        EnchantOp(ctx, "ItemUi.ResetEnchant", p => ItemEnchant.Reset(p, _world.Data, _world.Economy, _random, group, index));

    public ApiResult CloseEnchant(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.CloseEnchant")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        OnMapSync(p, () => { ItemEnchant.Close(p); return 0; });
        return ApiResult.Success;
    }

    public ApiResult OpenEnchantGrade(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.OpenEnchantGrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        OnMapSync(p, () => { EnchantGrade.Open(p); return 0; });
        return ApiResult.Success;
    }

    /// <summary>ZC_GRADE_ENCHANT_BROADCAST_RESULT goes to every client (ALL_CLIENT).</summary>
    private void SendAll(Protocol.IPacket packet)
    {
        foreach (var o in _world.Online) o.Send(packet);
    }

    public ApiResult<GradeEnchantResult> GradeEnchant(CallContext ctx, int index, int option, int blessingSteps)
    {
        if (Denied(ctx, "ItemUi.GradeEnchant")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var a = OnMapSync(p, () => EnchantGrade.Start(p, _world.Data, _world.Economy, _random, index, option, blessingSteps > 0, blessingSteps, SendAll));
        return a.Outcome switch
        {
            EnchantGradeOutcome.Success or EnchantGradeOutcome.Failed or EnchantGradeOutcome.Downgraded or EnchantGradeOutcome.Broken =>
                ApiResult<GradeEnchantResult>.Success(new GradeEnchantResult((GradeEnchantStatus)(int)a.Outcome, a.Grade, a.Refine)),
            EnchantGradeOutcome.InvalidItem => ResultCode.NotFound,
            EnchantGradeOutcome.NotEnoughZeny => ResultCode.NotEnoughZeny,
            EnchantGradeOutcome.NotEnoughItems => ResultCode.NotEnoughItems,
            _ => ResultCode.Unavailable,
        };
    }

    public ApiResult CloseEnchantGrade(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.CloseEnchantGrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        OnMapSync(p, () => { EnchantGrade.Close(p); return 0; });
        return ApiResult.Success;
    }
}
