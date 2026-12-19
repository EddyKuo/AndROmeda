// Part of the ItemUi service of the Game API (ItemUiApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.ItemUi.Reform.cs:
// ItemUi.*Reform operations (GameApi/ItemUi.Reform.cs). Rules in Items/ItemReform.cs; the script command checks
// of rathena BUILDIN_FUNC(item_reform) (src/map/script.cpp:27334-27389, commit 1c33058, GPL-3.0) are here so
// the Scripting adapter only reads its arguments.
using RoServer.Core.Data;
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService
{
    /// <summary>The item the subject is using (sd->itemid) when it is a DelayConsume item, else null.</summary>
    private (int ItemId, int Index)? UsedDelayConsume(Units.Player p)
    {
        var id = ItemUse.CurrentItem(p);
        if (id == 0) return null; // Called outside of an item script without item id
        var index = ItemUse.CurrentItemIndex(p);
        var it = p.Inventory.FirstOrDefault(i => i.Index == index);
        if (it is null || _world.Data.Items.Get(it.NameId) is not { Type: ItemType.DelayConsume }) return null;
        return (id, index);
    }

    public ApiResult OpenReform(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "ItemUi.OpenReform")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            var fromIndex = -1;
            if (itemId == 0)
            {
                if (UsedDelayConsume(p) is not { } used) return ResultCode.InvalidArgument;
                itemId = used.ItemId;
            }
            else if (_world.Data.Items.Get(itemId) is null) return ResultCode.NotFound;
            if (_world.Data.ItemUi.Reforms.Find(itemId) is null) return ResultCode.NotFound;
            // clif_parse_item_reform_start: sd->itemid == state.item_reform deletes from sd->itemindex
            if (ItemUse.CurrentItem(p) == itemId) fromIndex = ItemUse.CurrentItemIndex(p);
            ItemReformPort.Open(p, itemId, fromIndex);
            return ApiResult.Success;
        });
    }

    public ApiResult CloseReform(CallContext ctx)
    {
        if (Denied(ctx, "ItemUi.CloseReform")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => { ItemReformPort.Close(p); return ApiResult.Success; });
    }

    public ApiResult Reform(CallContext ctx, int itemId, int index)
    {
        if (Denied(ctx, "ItemUi.Reform")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            var map = p.Map;
            var r = ItemReformPort.Start(p, _world.Data, map?.Random ?? _random, _world.Economy, itemId, index, out var why);
            return r switch
            {
                ReformOutcome.Success => ApiResult.Success,
                ReformOutcome.NotEnoughMaterials => ResultCode.NotEnoughItems,
                ReformOutcome.WriteFailed => ResultCode.Unavailable,
                _ => why == ItemReformPort.Check.NotOpen ? ResultCode.Unavailable : ResultCode.InvalidArgument,
            };
        });
    }
}
