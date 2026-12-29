// The Inventory service of the Game API (IInventoryApi, IStorageApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.cs:
// Core's implementation of the Game API (PRD §5). Every operation checks the
// caller's permission (P8) and runs on the subject's map queue (P3); values
// handed back are immutable copies (P1).
//
// From GameApiImpl.Quests.cs:
// Game API: the Quest and Storage groups and Admin.Hide (PRD §5.4, §7 M3-3, M3-4, M3-6).
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/script.cpp:21057-21206 setquest, erasequest, completequest, changequest, checkquest,
//    isbegin_quest, showevent (icon and colour checks); 10959-10968 openstorage
//  - src/map/atcommand.cpp:1037-1053 ACMD_FUNC(storage), 1127-1163 ACMD_FUNC(hide); src/map/clif.cpp:4380-4411 clif_changeoption
//
// @hide is Units/GmHide.cs (Admin.Hide in AdminApiService.cs).
//
// From GameApiImpl.Script.cs:
// Game API operations the S3 script commands need (PRD §6.4, M3-7): NPC lookup and view, special effects,
// scripted monster kills and counts, area users, map flags and broadcasts.
// Ported from rathena (commit 1c33058), GPL-3.0:
//  - src/map/npc.cpp:1035-1116 npc_enable_target (MapInstance.Npcs.cs SetNpcView), 1122-1125 npc_name2id
//  - src/map/clif.cpp:9703-9721 clif_specialeffect (ZC_NOTIFY_EFFECT2 0x01f3)
//  - src/map/script.cpp:11446-11519 buildin_killmonster_sub(_strip), 11521-11550 killmonsterall_sub(_strip)
//  - src/map/script.cpp:14353-14400 buildin_mobcount_sub / BUILDIN_FUNC(mobcount)
//  - src/map/script.cpp:12160-12188 BUILDIN_FUNC(getareausers) (map_foreachinallarea, BL_PC)
//  - src/map/clif.cpp:6712-6749 clif_broadcast ("blue"/"ssss" prefixes), 6777-6797 clif_broadcast2
//  - src/map/script.cpp:11957-12062 announce / buildin_announce_sub / mapannounce / areaannounce targets
//
// Left out: the map flags' effects (only the values are kept,
// later systems read them), mapflag-specific setmapflag side effects (pvp, gvg, battleground, noexp...).
using System.Collections.Concurrent;
using RoServer.Core.Battle;
using RoServer.Core.Items;
using RoServer.Core.Primitives;
using RoServer.Core.Quests;
using RoServer.Core.Units;
using RoServer.Core.World;
using RoServer.GameApi;
using RoServer.Protocol;
using static RoServer.Core.Primitives.UnitOption;
using NpcUnit = RoServer.Core.Units.Npc;

namespace RoServer.Core.Api;

internal sealed partial class InventoryApiService : ApiServiceBase, IInventoryApi, IStorageApi
{
    internal InventoryApiService(GameApiFacade api) : base(api) { }

    // ---- Inventory ----

    public ApiResult<int> Count(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Inventory.Count")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        // script_countitem_sub (script.cpp:7147-7155): a rented item (expire_time) does not count
        return ApiResult<int>.Success(OnMap(p, () => p.Inventory.Where(i => i.NameId == itemId && i.ExpireTime is null).Sum(i => i.Amount)).GetAwaiter().GetResult());
    }

    public ApiResult<int> FindItem(CallContext ctx, string idOrName)
    {
        if (Denied(ctx, "Inventory.FindItem")) return ResultCode.NotPermitted;
        var d = int.TryParse(idOrName, out var id) ? _world.Data.Items.Get(id) : _world.Data.Items.SearchName(idOrName); // itemdb_searchname
        return d is null ? ResultCode.NotFound : ApiResult<int>.Success(d.Id);
    }

    public ApiResult<WeightCheck> CheckWeight(CallContext ctx, IReadOnlyList<ItemAmount> items)
    {
        if (Denied(ctx, "Inventory.CheckWeight")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (items.Any(i => i.Amount <= 0)) return ResultCode.InvalidArgument;
        if (items.Any(i => _world.Data.Items.Get(i.ItemId) is null)) return ResultCode.NotFound;
        return ApiResult<WeightCheck>.Success(OnMap(p, () =>
        {
            // Ported from rathena src/map/script.cpp:7497-7553 (buildin_checkweight) (commit 1c33058), GPL-3.0: the total
            // weight, then pc_checkadditem per item (MAX_AMOUNT and the item_db Stack.Inventory limit), then the slots
            // new stacks need
            var free = p.Character.InventorySlots - p.Inventory.Count;
            var blank = ItemViews.InventoryBlank(p); // pc_inventoryblank
            long add = 0;
            var slots = 0;
            var fits = true;
            foreach (var i in items)
            {
                var d = _world.Data.Items.Get(i.ItemId)!;
                add += (long)d.Weight * i.Amount;
                if (p.Status.Weight + add > p.Status.MaxWeight) { fits = false; break; } // too heavy
                var check = ItemViews.CheckAdd(p, d, i.Amount);
                if (check == ItemViews.AddCheck.OverAmount) { fits = false; break; }
                if (check == ItemViews.AddCheck.New)
                {
                    slots += InventoryOps.IsStackable(d) ? 1 : i.Amount;
                    if (blank < slots) { fits = false; break; }
                }
            }
            return new WeightCheck(fits, p.Status.Weight, p.Status.MaxWeight, free);
        }).GetAwaiter().GetResult());
    }

    public ApiResult Give(CallContext ctx, ItemAmount item)
    {
        if (Denied(ctx, "Inventory.Give")) return ResultCode.NotPermitted;
        if (item.Amount <= 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        if (_world.Data.Items.Get(item.ItemId) is not { } d) return ResultCode.NotFound;
        return OnMap(p, () =>
        {
            // buildin_getitem gives non-stackable items one at a time (script.cpp:7721-7744). Review I13: the
            // weight and slot limits are checked first, and no array of item.Amount entries is built (an
            // amount of 2e9 used to allocate ~8 GB on the map actor before any check).
            var stackable = InventoryOps.IsStackable(d);
            if (!stackable && (long)d.Weight * item.Amount + p.Status.Weight > p.Status.MaxWeight) return ResultCode.Overweight;
            if (!stackable && item.Amount > p.Character.InventorySlots - p.Inventory.Count) return ResultCode.InventoryFull;
            var pieces = stackable ? 1 : item.Amount;
            for (var i = 0; i < pieces; i++)
            {
                var n = stackable ? item.Amount : 1;
                var r = InventoryOps.Add(p, _world.Data, new InventoryItem { NameId = item.ItemId, Identify = true }, n);
                if (r != AddItemResult.Success)
                    return r switch { AddItemResult.Overweight => ResultCode.Overweight, AddItemResult.OverItem => ResultCode.InventoryFull, _ => ResultCode.InvalidArgument };
            }
            return ResultCode.Ok;
        }).GetAwaiter().GetResult();
    }

    public ApiResult Take(CallContext ctx, ItemAmount item)
    {
        if (Denied(ctx, "Inventory.Take")) return ResultCode.NotPermitted;
        if (item.Amount <= 0) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMap(p, () =>
        {
            if (InventoryOps.Count(p, item.ItemId) < item.Amount) return ResultCode.NotEnoughItems;
            var left = item.Amount;
            foreach (var it in InventoryOps.TakeOrder(p, _world.Data, item.ItemId))
            {
                var n = Math.Min(left, it.Amount);
                InventoryOps.Delete(p, _world.Data, it.Index, n);
                if ((left -= n) == 0) break;
            }
            return ResultCode.Ok;
        }).GetAwaiter().GetResult();
    }

    // ---- Storage ----

    ApiResult IStorageApi.Open(CallContext ctx, bool atCommand) => WithSubject(ctx, "Storage.Open", p =>
    {
        // ACMD_FUNC(storage) (atcommand.cpp:1041-1042): sd->npc_id || vending || buyingstore || trading || storage_flag
        if (atCommand && (_world.NpcScripts?.IsBusy(p.CharId) == true || Vending.IsBusy(p) || Trade.IsTrading(p) || StorageState.Of(p).Open))
            return ResultCode.Cancelled;
        return Items.Storage.Open(p, _world.Data) == 0 ? ApiResult.Success : ResultCode.Unavailable;
    });

    ApiResult<IReadOnlyList<InventoryEntry>> IStorageApi.Items(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Storage.Items")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMap(p, () => ApiResult<IReadOnlyList<InventoryEntry>>.Success(StorageState.Of(p).Items.OrderBy(i => i.Index)
            .Select(i => new InventoryEntry(i.Index, i.NameId, i.Amount, (int)i.Equip, i.Refine)).ToList())).GetAwaiter().GetResult();
    }

    // ---------------------------------------------------------------- Inventory

    ApiResult<ItemInfo> IInventoryApi.ItemInfo(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Inventory.ItemInfo")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(itemId) is not { } d) return ResultCode.NotFound;
        return ApiResult<ItemInfo>.Success(new ItemInfo(d.Id, d.AegisName, d.Name, (int)d.Type, Items.InventoryOps.IsStackable(d), d.Weight, d.Slots));
    }

    ApiResult<string> IInventoryApi.ItemLink(CallContext ctx, int itemId)
    {
        if (Denied(ctx, "Inventory.ItemLink")) return ResultCode.NotPermitted;
        if (_world.Data.Items.Get(itemId) is not { } d) return ResultCode.NotFound;
        return ApiResult<string>.Success(Items.ItemLink.Create(d, _world.Data.Battle));
    }
}
