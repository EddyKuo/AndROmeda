// Part of the ItemUi service of the Game API (ItemUiApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.ItemUi.Laphine.cs:
// ItemUi.*Laphine* operations (GameApi/ItemUi.Laphine.cs). Rules in Items/Laphine.cs; the script command checks
// of rathena BUILDIN_FUNC(laphine_synthesis) and BUILDIN_FUNC(laphine_upgrade) (src/map/script.cpp:26937-27033,
// commit 1c33058, GPL-3.0) are here so the Scripting adapters only read their arguments.
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService
{
    public ApiResult OpenLaphineSynthesis(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "ItemUi.OpenLaphineSynthesis")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (itemId == 0)
            {
                if (UsedDelayConsume(p) is not { } used) return ResultCode.InvalidArgument;
                itemId = used.ItemId;
            }
            else if (_world.Data.Items.Get(itemId) is null) return ResultCode.NotFound;
            if (ItemUiState.Of(p).LaphineSynthesis != 0) return ResultCode.Unavailable; // window was already open
            if (_world.Data.ItemUi.Laphine.FindSynthesis(itemId) is not { } synthesis) return ResultCode.NotFound;
            Laphine.OpenSynthesis(p, synthesis, fromItem: ItemUse.CurrentItem(p) == itemId);
            return ApiResult.Success;
        });
    }

    public ApiResult CloseLaphineSynthesis(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.CloseLaphineSynthesis")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => { Laphine.CloseSynthesis(p); return ApiResult.Success; });
    }

    public ApiResult LaphineSynthesize(CallContext ctx, int itemId, IReadOnlyList<LaphineMaterial> materials)
    {
        if (Denied(ctx, "ItemUi.LaphineSynthesize")) return ResultCode.NotPermitted;
        if (materials is null) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            var st = ItemUiState.Of(p);
            if (st.LaphineSynthesis == 0 || st.LaphineSynthesis != itemId) return ResultCode.Unavailable;
            var r = Laphine.Synthesis(p, _world.Data, p.Map?.Random ?? _random, _world.Economy, itemId,
                materials.Select(m => (m.Index, m.Count)).ToList());
            return r switch
            {
                LaphineOutcome.Success => ApiResult.Success,
                LaphineOutcome.NotEnough => ResultCode.NotEnoughItems,
                LaphineOutcome.WriteFailed => ResultCode.Unavailable,
                _ => ResultCode.InvalidArgument,
            };
        });
    }

    public ApiResult OpenLaphineUpgrade(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.OpenLaphineUpgrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (UsedDelayConsume(p) is not { } used) return ResultCode.InvalidArgument;
            if (ItemUiState.Of(p).LaphineUpgrade != 0) return ResultCode.Unavailable; // window was already open
            if (_world.Data.ItemUi.Laphine.FindUpgrade(used.ItemId) is not { } upgrade) return ResultCode.NotFound;
            Laphine.OpenUpgrade(p, upgrade, fromItem: true);
            return ApiResult.Success;
        });
    }

    public ApiResult CloseLaphineUpgrade(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.CloseLaphineUpgrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => { Laphine.CloseUpgrade(p); return ApiResult.Success; });
    }

    public ApiResult LaphineUpgrade(CallContext ctx, int itemId, int index)
    {
        if (Denied(ctx, "ItemUi.LaphineUpgrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            var st = ItemUiState.Of(p);
            if (st.LaphineUpgrade == 0 || st.LaphineUpgrade != itemId) return ResultCode.Unavailable;
            var r = Laphine.Upgrade(p, _world.Data, p.Map?.Random ?? _random, _world.Economy, itemId, index);
            return r switch
            {
                LaphineOutcome.Success => ApiResult.Success,
                LaphineOutcome.NotEnough => ResultCode.NotEnoughItems,
                LaphineOutcome.WriteFailed => ResultCode.Unavailable,
                _ => ResultCode.InvalidArgument,
            };
        });
    }
}
