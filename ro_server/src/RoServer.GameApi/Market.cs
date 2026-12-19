// Market group (§5.4 Market, M4): the merchant cart, player shops (vending), buying stores, RODEX mail and
// refining, as rathena's pc.cpp (cart), vending.cpp, buyingstore.cpp, mail.cpp and the refine buildins run them.
// Values and the interface only; RoServer.Core implements them (Core/Items/Cart.cs, Vending.cs, BuyingStore.cs,
// Mail.cs, Refine.cs; Core/Api/MarketApiService.cs). Every change that moves items or zeny is written in one
// transaction with the players it touches (PRD §3.2 #8).
namespace RoServer.GameApi;

/// <summary>The cart a player pushes: Type 0 when none; Items by cart index; weights in item_db units.</summary>
public sealed record CartInfo(int Type, int Weight, int MaxWeight, IReadOnlyList<InventoryEntry> Items);

/// <summary>One shop entry: the cart index, how many are left and the price each.</summary>
public sealed record VendSlot(int CartIndex, int Amount, int Price);

/// <summary>An open player shop (vending).</summary>
public sealed record VendingInfo(int CharId, int VenderId, string Title, IReadOnlyList<VendSlot> Items);

/// <summary>One wanted item of a buying store.</summary>
public sealed record BuySlot(int ItemId, int Amount, int Price);

/// <summary>An open buying store.</summary>
public sealed record BuyingStoreInfo(int CharId, int BuyerId, string Title, int ZenyLimit, IReadOnlyList<BuySlot> Items);

/// <summary>A mail in an inbox (rathena mail_message): Status 0 new, 1 unread, 2 read.</summary>
public sealed record MailSummary(long Id, string Sender, string Title, int Zeny, int Status, IReadOnlyList<InventoryEntry> Items);

/// <summary>The item worn at an equipment slot (EQI_*), as getequipname, getequiprefinerycnt and getequipisenableref read it.</summary>
public sealed record EquipSlotInfo(int ItemId, string Name, int Refine, bool Refineable);

/// <summary>Cart, vending, buying store, mail and refine operations.</summary>
public interface IMarketApi
{
    /// <summary>The subject's cart. NoSubject when the subject is offline.</summary>
    ApiResult<CartInfo> GetCart(CallContext ctx);
    /// <summary>
    /// setcart / @cart (pc_setcart): type 0 removes the cart, 1..13 picks its look. requireSkill false is @cart, which
    /// lends MC_PUSHCART for the call. InvalidArgument for a type outside 0..13, Unavailable when the skill is missing or
    /// there is no cart to remove.
    /// </summary>
    ApiResult SetCart(CallContext ctx, int type, bool requireSkill = true);
    /// <summary>pc_putitemtocart: moves amount of the inventory item at server index to the cart. Unavailable when it cannot go.</summary>
    ApiResult PutInCart(CallContext ctx, int inventoryIndex, int amount);
    /// <summary>pc_getitemfromcart: moves amount of the cart item at cart index to the inventory. Unavailable when it cannot go.</summary>
    ApiResult TakeFromCart(CallContext ctx, int cartIndex, int amount);

    /// <summary>
    /// vending_openvending without the MC_VENDING window (GM and test path): opens the subject's shop. Unavailable when it
    /// does not open, with Value = vending_openvending's code (1 cannot open, 2 no cart, 3 item count, 5 an item cannot be sold).
    /// </summary>
    ApiResult<int> OpenVending(CallContext ctx, string title, IReadOnlyList<VendSlot> items);
    /// <summary>vending_closevending.</summary>
    ApiResult CloseVending(CallContext ctx);
    /// <summary>The shop of character charId. NotFound when that character has no open shop.</summary>
    ApiResult<VendingInfo> GetVending(CallContext ctx, int charId);

    /// <summary>
    /// buyingstore_create without the skill window (GM and test path). Unavailable when it does not open, with Value =
    /// buyingstore_create's code (1 cannot open, 5 invalid list, 7 overweight).
    /// </summary>
    ApiResult<int> OpenBuyingStore(CallContext ctx, string title, int zenyLimit, IReadOnlyList<BuySlot> items);
    /// <summary>
    /// buyingstore: opens the client's buying store setup window with up to slots entries (the Bulk Buyer Shop License
    /// item scripts). Value is buyingstore_setup's code (0 opened, 1 cannot open now, 3 not on this map); Unavailable
    /// with no window when an NPC is within min_npc_vendchat_distance cells.
    /// </summary>
    ApiResult<int> SetupBuyingStore(CallContext ctx, int slots);
    /// <summary>buyingstore_close.</summary>
    ApiResult CloseBuyingStore(CallContext ctx);
    /// <summary>The buying store of character charId. NotFound when that character has none open.</summary>
    ApiResult<BuyingStoreInfo> GetBuyingStore(CallContext ctx, int charId);
    /// <summary>
    /// @autotrade (ACMD_FUNC(autotrade)): the subject's open shop or buying store stays when its connection closes, which
    /// this does (authfail 15); with at_timeout the autotrade ends after timeoutMinutes (0 or less: at_timeout). Unavailable
    /// with Value = the map_msg id of the refusal (1179 not on this map, 1180 dead, 549 no shop open).
    /// </summary>
    ApiResult<int> Autotrade(CallContext ctx, int timeoutMinutes);

    /// <summary>The subject's inbox (reloaded from the database).</summary>
    ApiResult<IReadOnlyList<MailSummary>> Inbox(CallContext ctx);

    /// <summary>getequipisequiped / getequipname / getequiprefinerycnt / getequipisenableref. NotFound when nothing is worn there.</summary>
    ApiResult<EquipSlotInfo> GetEquip(CallContext ctx, int equipSlot);
    /// <summary>getequippercentrefinery: the chance in percent of the next refine (0 when none).</summary>
    ApiResult<int> RefineChance(CallContext ctx, int equipSlot, bool enriched);
    /// <summary>successrefitem: +count; Value = the new refine. NotFound when nothing is worn there.</summary>
    ApiResult<int> RefineSuccess(CallContext ctx, int equipSlot, int count);
    /// <summary>failedrefitem: the worn item breaks and is gone. NotFound when nothing is worn there.</summary>
    ApiResult RefineFail(CallContext ctx, int equipSlot);
    /// <summary>downrefitem: -count; Value = the new refine. NotFound when nothing is worn there.</summary>
    ApiResult<int> RefineDowngrade(CallContext ctx, int equipSlot, int count);
    /// <summary>refineui: opens the refine window.</summary>
    ApiResult OpenRefineUi(CallContext ctx);
    /// <summary>
    /// searchstores: opens the shop search window with uses searches; effect 0 shows where a shop is, 1 opens it.
    /// map limits the search to one map (null: every map). Unavailable when the window is already open,
    /// InvalidArgument for an unknown map, uses outside 1..255 or another effect.
    /// </summary>
    ApiResult OpenSearchStore(CallContext ctx, int uses, int effect, string? map);
}
