// Part of the ItemUi service of the Game API (ItemUiApiService.cs): the members that were in the GameApiImpl file named
// below (Wave 4 split).
// From GameApiImpl.ItemUi.RandomOption.cs:
// ItemUi random option operations (GameApi/ItemUi.RandomOption.cs). Rules: Items/RandomOptions.cs and
// Data/RandomOptionDb.cs; this file checks the caller and runs on the subject's map queue (P3).
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class ItemUiApiService
{
    private static IReadOnlyList<RandomOptionValue> Values(IEnumerable<ItemOption> slots) =>
        slots.Select(o => new RandomOptionValue(o.Id, o.Value, o.Param)).ToList();

    public ApiResult<IReadOnlyList<RandomOptionValue>> GetEquipOptions(CallContext ctx, int equipSlot)
    {
        if (Denied(ctx, "ItemUi.GetEquipOptions")) return ResultCode.NotPermitted;
        if (equipSlot is < 0 or >= EquipSlots.Max) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<IReadOnlyList<RandomOptionValue>>>(p, () =>
            RandomOptions.Worn(p, equipSlot) is { } it ? ApiResult<IReadOnlyList<RandomOptionValue>>.Success(Values(RandomOptions.Slots(it))) : ResultCode.NotFound);
    }

    public ApiResult SetEquipOption(CallContext ctx, int equipSlot, int index, RandomOptionValue option)
    {
        if (Denied(ctx, "ItemUi.SetEquipOption")) return ResultCode.NotPermitted;
        if (_world.Data.ItemUi.RandomOptions.Option(option.Id) is null) return ResultCode.NotFound; // checked first, as rathena
        if (index is < 0 or >= RandomOptions.MaxOptions) return ResultCode.InvalidArgument;
        if (equipSlot is < 0 or >= EquipSlots.Max) return ResultCode.NotFound; // equip_index_check fails: "No item equipped"
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
            RandomOptions.SetWorn(p, _world.Data, equipSlot, index, option.Id, option.Value, option.Param) ? ApiResult.Success : ResultCode.NotFound);
    }

    public ApiResult<IReadOnlyList<RandomOptionValue>> RollGroup(CallContext ctx, int groupId)
    {
        if (Denied(ctx, "ItemUi.RollGroup")) return ResultCode.NotPermitted;
        if (_world.Data.ItemUi.RandomOptions.Group(groupId) is not { } group) return ResultCode.NotFound;
        lock (_random) return ApiResult<IReadOnlyList<RandomOptionValue>>.Success(Values(RandomOptions.Roll(group, _random)));
    }

    public ApiResult<IReadOnlyList<RandomOptionValue>> ApplyGroup(CallContext ctx, int inventoryIndex, int groupId)
    {
        if (Denied(ctx, "ItemUi.ApplyGroup")) return ResultCode.NotPermitted;
        if (_world.Data.ItemUi.RandomOptions.Group(groupId) is not { } group) return ResultCode.NotFound;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<IReadOnlyList<RandomOptionValue>>>(p, () =>
        {
            if (p.Inventory.FirstOrDefault(i => i.Index == inventoryIndex) is not { } it) return ResultCode.NotFound;
            lock (_random)
                if (!RandomOptions.ApplyGroup(p, _world.Data, it, group, _random)) return ResultCode.NotFound;
            return ApiResult<IReadOnlyList<RandomOptionValue>>.Success(Values(RandomOptions.Slots(it)));
        });
    }
}
