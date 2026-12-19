// The Market service of the Game API (IMarketApi), composed by GameApiFacade. Split out of the GameApiImpl
// partial class (Wave 4); the notes below come from the GameApiImpl files the members were in.
// From GameApiImpl.Market.cs:
// Market operations (GameApi/Market.cs): cart, vending, buying stores, mail and refining. Rules: Items/Cart.cs,
// Vending.cs, BuyingStore.cs, Mail.cs, Refine.cs; this file checks the caller and runs on the subject's map queue (P3).
//
// From GameApiImpl.Autotrade.cs:
// @autotrade (GameApi/Market.cs IMarketApi.Autotrade): rules in Items/Autotrade.cs; this file checks the caller and
// runs on the subject's map queue.
using System.Text;
using RoServer.Core.Items;
using RoServer.GameApi;

namespace RoServer.Core.Api;

internal sealed partial class MarketApiService : ApiServiceBase, IMarketApi
{
    internal MarketApiService(GameApiFacade api) : base(api) { }

    private static IReadOnlyList<InventoryEntry> Entries(IEnumerable<InventoryItem> items) =>
        items.OrderBy(i => i.Index).Select(i => new InventoryEntry(i.Index, i.NameId, i.Amount, (int)i.Equip, i.Refine)).ToList();

    private static string Latin1(byte[] b) => Encoding.Latin1.GetString(Mail.CString(b, b.Length));

    public ApiResult<CartInfo> GetCart(CallContext ctx)
    {
        if (Denied(ctx, "Market.GetCart")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            var st = CartState.Of(p);
            return ApiResult<CartInfo>.Success(new CartInfo(st.Type, st.Weight, Cart.MaxWeight(p, _world.Data), Entries(st.Items)));
        });
    }

    public ApiResult SetCart(CallContext ctx, int type, bool requireSkill = true)
    {
        if (Denied(ctx, "Market.SetCart")) return ResultCode.NotPermitted;
        if (type is < 0 or > Cart.MaxCarts) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => Cart.Set(_world, p, type, requireSkill) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult PutInCart(CallContext ctx, int inventoryIndex, int amount)
    {
        if (Denied(ctx, "Market.PutInCart")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => Cart.Put(_world, p, inventoryIndex, amount) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult TakeFromCart(CallContext ctx, int cartIndex, int amount)
    {
        if (Denied(ctx, "Market.TakeFromCart")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => Cart.Take(_world, p, cartIndex, amount) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult<int> OpenVending(CallContext ctx, string title, IReadOnlyList<VendSlot> items)
    {
        if (Denied(ctx, "Market.OpenVending")) return ResultCode.NotPermitted;
        if (string.IsNullOrEmpty(title)) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var list = items.Select(i => (i.CartIndex + 2, i.Amount, i.Price)).ToList();
        var code = OnMapSync(p, () => Vending.OpenShop(_world, p, Encoding.Latin1.GetBytes(title), list, requirePrevend: false));
        return code == 0 ? ApiResult<int>.Success(0) : new ApiResult<int>(ResultCode.Unavailable, code);
    }

    public ApiResult CloseVending(CallContext ctx)
    {
        if (Denied(ctx, "Market.CloseVending")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (!Vending.IsOpen(p)) return ResultCode.Unavailable;
            Vending.Close(p);
            return ApiResult.Success;
        });
    }

    public ApiResult<VendingInfo> GetVending(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Market.GetVending")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync<ApiResult<VendingInfo>>(p, () =>
        {
            var st = VendingState.Of(p);
            if (!st.Open) return ResultCode.NotFound;
            return ApiResult<VendingInfo>.Success(new VendingInfo(p.CharId, st.VenderId, Latin1(st.Title),
                st.Entries.Select(e => new VendSlot(e.CartIndex, e.Amount, e.Price)).ToList()));
        });
    }

    public ApiResult<int> OpenBuyingStore(CallContext ctx, string title, int zenyLimit, IReadOnlyList<BuySlot> items)
    {
        if (Denied(ctx, "Market.OpenBuyingStore")) return ResultCode.NotPermitted;
        if (string.IsNullOrEmpty(title)) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var list = items.Select(i => (i.ItemId, i.Amount, i.Price)).ToList();
        var code = OnMapSync(p, () => BuyingStore.Create(_world, p, zenyLimit, true, Encoding.Latin1.GetBytes(title), list, requireSetup: false));
        return code == 0 ? ApiResult<int>.Success(0) : new ApiResult<int>(ResultCode.Unavailable, code);
    }

    public ApiResult CloseBuyingStore(CallContext ctx)
    {
        if (Denied(ctx, "Market.CloseBuyingStore")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            if (!BuyingStoreState.Of(p).Open) return ResultCode.Unavailable;
            BuyingStore.Close(p);
            return ApiResult.Success;
        });
    }

    public ApiResult<BuyingStoreInfo> GetBuyingStore(CallContext ctx, int charId)
    {
        if (Denied(ctx, "Market.GetBuyingStore")) return ResultCode.NotPermitted;
        if (_world.OnlineByChar(charId) is not { } p) return ResultCode.NotFound;
        return OnMapSync<ApiResult<BuyingStoreInfo>>(p, () =>
        {
            var st = BuyingStoreState.Of(p);
            if (!st.Open) return ResultCode.NotFound;
            return ApiResult<BuyingStoreInfo>.Success(new BuyingStoreInfo(p.CharId, st.BuyerId, Latin1(st.Title), st.ZenyLimit,
                st.Items.Select(i => new BuySlot(i.ItemId, i.Amount, i.Price)).ToList()));
        });
    }

    public ApiResult<IReadOnlyList<MailSummary>> Inbox(CallContext ctx)
    {
        if (Denied(ctx, "Market.Inbox")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () =>
        {
            Mail.LoadInbox(_world, p, refresh: false);
            IReadOnlyList<MailSummary> list = MailState.Of(p).Inbox.Select(m => new MailSummary(m.Id, m.SendName, Latin1(m.Title), m.Zeny,
                (int)m.Status, Entries(m.Items))).ToList();
            return ApiResult<IReadOnlyList<MailSummary>>.Success(list);
        });
    }

    public ApiResult<EquipSlotInfo> GetEquip(CallContext ctx, int equipSlot)
    {
        if (Denied(ctx, "Market.GetEquip")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<EquipSlotInfo>>(p, () =>
        {
            if (Refine.Worn(p, equipSlot) is not { } it) return ResultCode.NotFound;
            var d = _world.Data.Items.Get(it.NameId);
            return ApiResult<EquipSlotInfo>.Success(new EquipSlotInfo(it.NameId, d?.Name ?? "", it.Refine,
                Refine.CanRefine(p, _world.Data, equipSlot)));
        });
    }

    public ApiResult<int> RefineChance(CallContext ctx, int equipSlot, bool enriched)
    {
        if (Denied(ctx, "Market.RefineChance")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync(p, () => ApiResult<int>.Success(Refine.Chance(p, _world.Data, equipSlot, enriched)));
    }

    public ApiResult<int> RefineSuccess(CallContext ctx, int equipSlot, int count)
    {
        if (Denied(ctx, "Market.RefineSuccess")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            var r = Refine.Success(p, _world.Data, equipSlot, count);
            return r < 0 ? ResultCode.NotFound : ApiResult<int>.Success(r);
        });
    }

    public ApiResult RefineFail(CallContext ctx, int equipSlot)
    {
        if (Denied(ctx, "Market.RefineFail")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () => Refine.Fail(p, _world.Data, equipSlot) ? ApiResult.Success : ResultCode.NotFound);
    }

    public ApiResult<int> RefineDowngrade(CallContext ctx, int equipSlot, int count)
    {
        if (Denied(ctx, "Market.RefineDowngrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            var r = Refine.Downgrade(p, _world.Data, equipSlot, count);
            return r < 0 ? ResultCode.NotFound : ApiResult<int>.Success(r);
        });
    }

    public ApiResult OpenRefineUi(CallContext ctx)
    {
        if (Denied(ctx, "Market.OpenRefineUi")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
        {
            Refine.OpenUi(p);
            return ApiResult.Success;
        });
    }

    // Ported from rathena src/map/script.cpp BUILDIN_FUNC(buyingstore) (npc_isnear, then buyingstore_setup) (commit 1c33058), GPL-3.0
    public ApiResult<int> SetupBuyingStore(CallContext ctx, int slots)
    {
        if (Denied(ctx, "Market.SetupBuyingStore")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult<int>>(p, () =>
        {
            if (p.Map is { } map && Skills.UnitSkill.NpcIsNear(map, p))
            {
                Cart.Display(p, $"You must be at least {_world.Data.Battle.Get("min_npc_vendchat_distance", 3)} cells away from any NPC."); // msg 662
                return ResultCode.Unavailable;
            }
            return ApiResult<int>.Success(BuyingStore.Setup(_world, p, slots));
        });
    }

    public ApiResult OpenSearchStore(CallContext ctx, int uses, int effect, string? map)
    {
        if (Denied(ctx, "Market.OpenSearchStore")) return ResultCode.NotPermitted;
        if (_world.Data.Battle.Get("feature.search_stores", 1) == 0) return ResultCode.Unavailable;
        if (uses is < 1 or > byte.MaxValue || effect is not (SearchStore.EffectNormal or SearchStore.EffectRemote)) return ResultCode.InvalidArgument;
        if (map is not null && !_world.Data.Maps.ContainsKey(RoServer.Core.World.GameWorld.MapName(map))) return ResultCode.InvalidArgument;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        return OnMapSync<ApiResult>(p, () =>
            SearchStore.Open(_world, p, uses, effect, map is null ? null : RoServer.Core.World.GameWorld.MapName(map)) ? ApiResult.Success : ResultCode.Unavailable);
    }

    public ApiResult<int> Autotrade(CallContext ctx, int timeoutMinutes)
    {
        if (Denied(ctx, "Market.Autotrade")) return ResultCode.NotPermitted;
        if (Subject(ctx) is not { } p) return ResultCode.NoSubject;
        var code = OnMapSync(p, () =>
        {
            if (p.Map is not { } map) return 549;
            var r = Items.Autotrade.Start(map, p, timeoutMinutes);
            // at_logout_event: npc_script_event(sd, NPCE_LOGOUT) (atcommand.cpp:6855-6856)
            if (r == 0 && _world.Data.Battle.Get("at_logout_event", 1) != 0) Bus.Publish(new PlayerLogout(p.CharId, p.AccountId, p.Character.Name));
            return r;
        });
        return code == 0 ? ApiResult<int>.Success(0) : new ApiResult<int>(ResultCode.Unavailable, code);
    }
}
