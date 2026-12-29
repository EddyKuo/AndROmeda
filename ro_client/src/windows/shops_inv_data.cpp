#include "windows/shops_inv_data.hpp"
#include "locale/fallback_names.hpp"

#include <algorithm>

namespace shops_inv {
namespace {

using ro::protocol::Bytes;

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 2 <= p.size() ? std::uint16_t(p[at] | p[at + 1] << 8) : 0;
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 4 <= p.size() ? std::uint32_t(p[at] | p[at + 1] << 8 | p[at + 2] << 16 | std::uint32_t(p[at + 3]) << 24)
                              : 0;
}
// A stock field: rathena writes -1 for "no limit" (clif_barter_open item.amount = -1).
std::int64_t stock(std::uint32_t v) { return v == 0xffffffffu ? unlimited : std::int64_t(v); }
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
Bytes only(std::uint16_t id) {
    Bytes b;
    put16(b, id);
    return b;
}
// Variable-length packet: id, then the length filled in by finish().
Bytes start(std::uint16_t id) {
    Bytes b;
    put16(b, id);
    put16(b, 0);
    return b;
}
Bytes finish(Bytes b) {
    b[2] = std::uint8_t(b.size());
    b[3] = std::uint8_t(b.size() >> 8);
    return b;
}

} // namespace

// PACKET_ZC_NPC_MARKET_OPEN (0x0b7a, PACKETVER_MAIN_NUM >= 20210203): 4-byte
// header, then 19 bytes: nameid.L type.B price.L qty.L weight.W location.L.
std::vector<StoreItem> decode_market_open(std::span<const std::uint8_t> p) {
    std::vector<StoreItem> out;
    for (std::size_t at = 4; at + 19 <= p.size(); at += 19) {
        StoreItem item;
        item.item_id = u32(p, at);
        item.type = p[at + 4];
        item.price = u32(p, at + 5);
        item.stock = stock(u32(p, at + 9));
        item.weight = u16(p, at + 13);
        item.location = u32(p, at + 15);
        item.shop_index = std::uint32_t(out.size());
        out.push_back(item);
    }
    return out;
}

// PACKET_ZC_NPC_MARKET_PURCHASE_RESULT (0x0b4e, PACKETVER_MAIN_NUM >= 20190807):
// len.W result.W, then 10 bytes: ITID.L qty.W price.L. rathena writes 0 for
// success and -1 otherwise (clif_npc_market_purchase_ack).
std::pair<int, std::vector<Store::Bought>> decode_market_result(std::span<const std::uint8_t> p) {
    std::pair<int, std::vector<Store::Bought>> out{std::int16_t(u16(p, 4)), {}};
    for (std::size_t at = 6; at + 10 <= p.size(); at += 10) {
        out.second.push_back({u32(p, at), u16(p, at + 4), u32(p, at + 6)});
    }
    return out;
}

// PACKET_ZC_NPC_BARTER_MARKET_ITEMINFO (0x0b78, PACKETVER_MAIN_NUM >= 20210203):
// 31 bytes: nameid.L type.B amount.L currencyNameid.L currencyAmount.L
// weight.L index.L viewSprite.W location.L.
std::vector<StoreItem> decode_barter(std::span<const std::uint8_t> p) {
    std::vector<StoreItem> out;
    for (std::size_t at = 4; at + 31 <= p.size(); at += 31) {
        StoreItem item;
        item.item_id = u32(p, at);
        item.type = p[at + 4];
        item.stock = stock(u32(p, at + 5));
        item.currencies.push_back({u32(p, at + 9), 0, u32(p, at + 13), 0});
        item.weight = u32(p, at + 17);
        item.shop_index = u32(p, at + 21);
        item.view = u16(p, at + 25);
        item.location = u32(p, at + 27);
        out.push_back(item);
    }
    return out;
}

// PACKET_ZC_NPC_EXPANDED_BARTER_MARKET_ITEMINFO (0x0b79, rathena
// src/map/packets.hpp, PACKETVER_MAIN_NUM >= 20250402): len.W items_count.L,
// then per item 36 bytes: nameid.L type.W amount.L weight.L index.L zeny.L
// viewSprite.W location.L currency_count.L refine_level.L, followed by
// currency_count x 12 bytes: nameid.L refine_level.W amount.L type.W.
std::vector<StoreItem> decode_barter_ext(std::span<const std::uint8_t> p) {
    std::vector<StoreItem> out;
    const std::uint32_t count = u32(p, 4);
    std::size_t at = 8;
    for (std::uint32_t i = 0; i < count && at + 36 <= p.size(); ++i) {
        StoreItem item;
        item.item_id = u32(p, at);
        item.type = u16(p, at + 4);
        item.stock = stock(u32(p, at + 6));
        item.weight = u32(p, at + 10);
        item.shop_index = u32(p, at + 14);
        item.price = u32(p, at + 18);
        item.view = u16(p, at + 22);
        item.location = u32(p, at + 24);
        const std::uint32_t currencies = u32(p, at + 28);
        item.refine = u32(p, at + 32);
        at += 36;
        for (std::uint32_t c = 0; c < currencies && at + 12 <= p.size(); ++c, at += 12) {
            item.currencies.push_back({u32(p, at), u16(p, at + 4), u32(p, at + 6), u16(p, at + 10)});
        }
        out.push_back(std::move(item));
    }
    return out;
}

// PACKET_ZC_PC_CASH_POINT_ITEMLIST (0x0287): len.W cashPoints.L kafraPoints.L,
// then 13 bytes: price.L discountPrice.L itemType.B itemId.L (rathena
// src/config/core.hpp leaves ENABLE_OLD_CASHSHOP_PREVIEW_PATCH off).
// roBrowserLegacy PacketStructure.js names the first point field KafraPoint;
// rathena's clif_cashshop_show writes the shop's currency there (cost[0]).
Store decode_cash_list(std::span<const std::uint8_t> p) {
    Store store;
    store.kind = Store::Kind::cash;
    store.points = u32(p, 4);
    store.kafra_points = u32(p, 8);
    for (std::size_t at = 12; at + 13 <= p.size(); at += 13) {
        StoreItem item;
        item.price = u32(p, at);
        item.discount = u32(p, at + 4);
        item.type = p[at + 8];
        item.item_id = u32(p, at + 9);
        item.shop_index = std::uint32_t(store.items.size());
        store.items.push_back(item);
    }
    return store;
}

// PACKET_CZ_NPC_MARKET_PURCHASE (0x09d6): len.W { ITID.L qty.L }*.
Bytes encode_market_purchase(const std::vector<std::pair<std::uint32_t, std::int32_t>>& items) {
    Bytes b = start(cz_npc_market_purchase);
    for (const auto& [id, qty] : items) {
        put32(b, id);
        put32(b, std::uint32_t(qty));
    }
    return finish(std::move(b));
}

// PACKET_CZ_NPC_BARTER_MARKET_PURCHASE (0x0b0f): len.W { itemId.L amount.L
// invIndex.W shopIndex.L }*.
Bytes encode_barter_purchase(const std::vector<BarterLine>& lines) {
    Bytes b = start(cz_npc_barter_market_purchase);
    for (const auto& l : lines) {
        put32(b, l.item_id);
        put32(b, l.amount);
        put16(b, l.inventory_index);
        put32(b, l.shop_index);
    }
    return finish(std::move(b));
}

// PACKET_CZ_NPC_EXPANDED_BARTER_MARKET_PURCHASE (0x0b57): len.W { itemId.L
// shopIndex.L amount.L }*.
Bytes encode_barter_ext_purchase(const std::vector<BarterLine>& lines) {
    Bytes b = start(cz_npc_expanded_barter_market_purchase);
    for (const auto& l : lines) {
        put32(b, l.item_id);
        put32(b, l.shop_index);
        put32(b, l.amount);
    }
    return finish(std::move(b));
}

// PACKET_CZ_PC_BUY_CASH_POINT_ITEM (0x0288, PACKETVER >= 20101116): len.W
// kafraPoints.L count.W { amount.W itemId.L }*.
Bytes encode_cash_purchase(std::uint32_t kafra_points, const std::vector<std::pair<std::uint16_t, std::uint32_t>>& items) {
    Bytes b = start(cz_pc_buy_cash_point_item);
    put32(b, kafra_points);
    put16(b, std::uint16_t(items.size()));
    for (const auto& [amount, id] : items) {
        put16(b, amount);
        put32(b, id);
    }
    return finish(std::move(b));
}

// PACKET_CZ_INVENTORY_TAB (0x0907): index.W favorite.B, where 0 moves the item
// to the favourite tab and 1 back (rathena clif_parse_MoveItem;
// InventoryCommon.js onTabDrop: itemfav = targetTab === 'fav' ? 0 : 1).
Bytes encode_inventory_tab(std::uint16_t index, bool to_favorite) {
    Bytes b;
    put16(b, cz_inventory_tab);
    put16(b, index);
    b.push_back(to_favorite ? 0 : 1);
    return b;
}

// CZ_ITEMLISTWIN_RES (0x07e4; rathena clif.cpp clif_parse_ItemListWindowSelected:
// "07e4 <length>.w <option>.l <val>.l {<index>.w <amount>.w}*"; roBrowserLegacy
// PacketStructure.js PACKET.CZ.ITEMLISTWIN_RES).
Bytes encode_itemlist_res(std::uint32_t type, std::uint32_t action,
                          const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items) {
    Bytes b = start(cz_itemlistwin_res);
    put32(b, type);
    put32(b, action);
    for (const auto& [index, amount] : items) {
        put16(b, index);
        put16(b, amount);
    }
    return finish(std::move(b));
}

} // namespace shops_inv

using namespace shops_inv;

void ShopsInvData::add_lengths(ro::protocol::PacketLengths& lengths) {
    constexpr std::pair<std::uint16_t, int> known[]{
        {zc_npc_market_open, -1},
        {zc_npc_market_purchase_result, -1},
        {zc_npc_barter_market_iteminfo, -1},
        {zc_npc_expanded_barter_market_iteminfo, -1},
        {zc_pc_cash_point_itemlist, -1},
        {zc_pc_cash_point_update, 12},           // clif_cashshop_ack: cash.L kafra.L error.W
        {zc_ack_open_msgbox_extend_bodyitem_size, 7}, // result.B itemId.L
        {zc_ack_extend_bodyitem_size, 3},        // result.B
        {zc_extend_bodyitem_size, 4},            // expansionSize.W
        {zc_inventory_tab, 5},                   // index.W favorite.B
        {zc_itemlistwin_open, 6},                // type.L
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

std::string ShopsInvData::name(std::uint32_t item_id) const {
    auto out = item_name ? item_name(item_id) : std::string{};
    return out.empty() ? fallback_names::item(item_id) : out;
}

void ShopsInvData::say(std::string text, bool error) {
    notices_.push_back({std::move(text), error ? ro::Rgba{255, 120, 120, 255} : ro::Rgba{140, 200, 255, 255}});
}

const ro::protocol::InventoryItem* ShopsInvData::find_item(std::uint32_t item_id) const {
    if (!inventory) return nullptr;
    for (const auto& [index, item] : *inventory) {
        if (item.item_id == item_id) return &item;
    }
    return nullptr;
}

void ShopsInvData::open_store(Store::Kind kind, std::vector<StoreItem> items) {
    store = {};
    close_when_bought_ = false;
    store.kind = kind;
    store.items = std::move(items);
    ++store_version;
}

bool ShopsInvData::handle(std::span<const std::uint8_t> p) {
    if (p.size() < 2) return false;
    const auto id = u16(p, 0);
    switch (id) {
    case zc_npc_market_open: // Store.js onMarketShop
        open_store(Store::Kind::market, decode_market_open(p));
        traces_.push_back("market: " + std::to_string(store.items.size()) + " items");
        return true;
    case zc_npc_market_purchase_result: { // Store.js onMarketShopResult
        auto [result, bought] = decode_market_result(p);
        traces_.push_back("market result " + std::to_string(result) + ", " + std::to_string(bought.size()) + " lines");
        market_answer_ = result == 1 ? 0 : result;
        const bool closes = std::exchange(close_when_bought_, false);
        // PACKETVER >= 20190807: 0 is success (roBrowser also takes 1, the
        // older value); other results are not shown (roBrowser: default break).
        if (result == 0 || result == 1) {
            say("購買完成", false); // msgstringtable 54
            if (store.kind == Store::Kind::market && closes) {
                close_store();
            } else if (store.kind == Store::Kind::market) {
                store.result = std::move(bought);
                ++store_version;
            }
        }
        return true;
    }
    case zc_npc_barter_market_iteminfo: // Store.js onBarterBuyList
        open_store(Store::Kind::barter, decode_barter(p));
        traces_.push_back("barter: " + std::to_string(store.items.size()) + " items");
        return true;
    case zc_npc_expanded_barter_market_iteminfo: // Store.js onExpandedBarterBuyList
        open_store(Store::Kind::barter_ext, decode_barter_ext(p));
        traces_.push_back("expanded barter: " + std::to_string(store.items.size()) + " items");
        return true;
    case zc_pc_cash_point_itemlist: { // Store.js onBuyCashList
        auto list = decode_cash_list(p);
        open_store(Store::Kind::cash, std::move(list.items));
        store.points = list.points;
        store.kafra_points = list.kafra_points;
        traces_.push_back("point shop: " + std::to_string(store.items.size()) + " items, " +
                          std::to_string(store.points) + " points");
        return true;
    }
    case zc_pc_cash_point_update: { // Store.js onBuyCashResult
        const std::int64_t points = u32(p, 2), kafra = u32(p, 6);
        const auto error = u16(p, 10);
        traces_.push_back("point shop result " + std::to_string(error) + ", " + std::to_string(points) + " points");
        // roBrowser's msgstringtable ids per error; the wording here follows
        // rathena clif_cashshop_ack's list (msgstringtable has U+FFFD in twRO).
        switch (error) {
        case 0: say("購買完成", false); break;                          // 54
        case 1: say("購買失敗：NPC 不存在", true); break;               // 1227
        case 2: say("購買失敗：點數商店系統異常", true); break;         // 1228
        case 4: say("交易中不能購買", true); break;                     // 1229
        case 5: say("購買失敗：物品資訊不正確", true); break;           // 1230
        case 6: say("點數不足", true); break;                           // 1254
        case 7: say("一次最多只能買 10 種物品", true); break;           // 1813
        default: say("有物品沒有買成（代碼 " + std::to_string(error) + "）", true); break; // 1814
        }
        if (store.kind == Store::Kind::cash) {
            store.points = points;
            store.kafra_points = kafra;
            ++store_version;
        }
        return true;
    }
    case zc_ack_open_msgbox_extend_bodyitem_size: { // InventoryCommon.js onRequestInventoryExpandResult
        const auto result = p.size() > 2 ? p[2] : 0;
        const auto item = u32(p, 3);
        traces_.push_back("expansion ask " + std::to_string(result) + " item " + std::to_string(item));
        switch (result) {
        case 0:
            // The client does not know the slot count per item; roBrowser
            // shows current + 10 (rathena clif.cpp: 10 for all three items).
            expand_ask = ExpandAsk{item, capacity(), capacity() + 10};
            ++expand_version;
            break;
        case 1: say("背包擴充失敗", true); break;                       // 3562
        case 2: say("正在做其他事，現在不能擴充背包", true); break;     // 3563
        case 3: say("身上沒有擴充背包需要的道具", true); break;         // 3564
        case 4: say("背包已經擴充到上限", true); break;                 // 3565
        default: break;
        }
        return true;
    }
    case zc_ack_extend_bodyitem_size: { // onFinalReqInventoryExpandResult
        const auto result = p.size() > 2 ? p[2] : 0;
        traces_.push_back("expansion result " + std::to_string(result));
        switch (result) {
        case 0: say("背包擴充成功", false); break;                      // 3566
        case 1: say("背包擴充失敗", true); break;
        case 2: say("正在做其他事，現在不能擴充背包", true); break;
        case 3: say("身上沒有擴充背包需要的道具", true); break;
        case 4: say("背包已經擴充到上限", true); break;
        default: break;
        }
        return true;
    }
    case zc_extend_bodyitem_size: // Item.js onBodyItemSize: limit = 100 + size
        expansion = std::int16_t(u16(p, 2));
        traces_.push_back("inventory size " + std::to_string(capacity()));
        ++expand_version;
        return true;
    case zc_inventory_tab: { // Item.js onFavItemList: favorite 0 = in the favourite tab
        const auto index = u16(p, 2);
        const bool in_favorite = p.size() > 4 && p[4] == 0;
        tab_moves_.push_back({index, in_favorite});
        traces_.push_back(fallback_names::item(index) + (in_favorite ? " to favourites" : " to its tab"));
        return true;
    }
    case zc_itemlistwin_open: // Item.js onListWinItem
        materials_type = u32(p, 2);
        ++materials_version;
        traces_.push_back("material list type " + std::to_string(*materials_type));
        return true;
    default: return false;
    }
}

bool ShopsInvData::purchase_result(std::uint8_t code) {
    if (store.kind != Store::Kind::barter && store.kind != Store::Kind::barter_ext) return false;
    // Store.js onBuyResult (msgstringtable ids; own wording).
    switch (code) {
    case 0: say("交易完成", false); break;                  // 54
    case 1: say("Zeny 不足", true); break;                   // 55
    case 2: say("超過負重", true); break;                    // 56
    case 4: say("庫存不足", true); break;                    // 230
    case 5: say("交易中不能購買或販賣", true); break;        // 281
    case 7: say("沒有販賣資訊", true); break;                // 1797
    case 11: say("交換失敗", true); break;                   // 3554
    case 12: say("交換完成", false); break;                  // 3555
    case 13: say("物品已售完，沒有庫存", true); break;       // 3557
    case 14: say("交換用的物品不夠", true); break;           // 3556
    default: say("交易失敗（代碼 " + std::to_string(code) + "）", true); break; // 57
    }
    traces_.push_back("barter result " + std::to_string(code));
    // NpcStore.remove(): the close packet goes out (closePacketSent is false).
    close_store();
    return true;
}

std::int64_t ShopsInvData::total_price() const {
    std::int64_t total = 0;
    for (const auto& item : store.items) total += item.unit_price() * item.count;
    return total;
}

std::int64_t ShopsInvData::total_weight() const {
    std::int64_t total = 0;
    for (const auto& item : store.items) total += std::int64_t(item.weight) * item.count;
    return total;
}

bool ShopsInvData::add(std::size_t row, int delta) {
    if (row >= store.items.size() || delta == 0 || store.result) return false;
    auto& item = store.items[row];
    if (delta < 0) {
        item.count = std::max(0, item.count + delta);
        ++store_version;
        return true;
    }
    int next = item.count + delta;
    // roBrowser lets the count grow without a limit (items[i].count is never
    // set from qty / amount); rathena refuses more than the stock
    // (npc.cpp npc_buylist "item_list[i].qty > shop[j].qty"), so it stops there.
    if (item.stock != unlimited) next = int(std::min<std::int64_t>(next, item.stock));
    next = std::min(next, 30000);
    if (next == item.count) return false;
    // review U7: the checks below count what is really added (after the stock
    // limit), not the whole request.
    const int added = next - item.count;
    // NpcStore.js transferItem: Zeny for markets (and the Zeny part of an
    // extended barter, not checked by roBrowser; rathena refuses it in
    // npc_barter_purchase).
    if ((store.kind == Store::Kind::market || store.kind == Store::Kind::barter_ext) &&
        total_price() + item.unit_price() * added > zeny) {
        say("Zeny 不足", true); // 55
        return false;
    }
    // Normal barter: the weight of what is bought (NpcStore.js data-weight).
    if (store.kind == Store::Kind::barter && max_weight > 0 &&
        weight + total_weight() + std::int64_t(item.weight) * added > max_weight) {
        say("超過負重", true); // 56
        return false;
    }
    item.count = next;
    ++store_version;
    return true;
}

void ShopsInvData::submit() {
    if (store.kind == Store::Kind::none || store.result) return;
    std::size_t lines = 0;
    switch (store.kind) {
    case Store::Kind::market: { // Store.js onMarketShop onSubmit
        std::vector<std::pair<std::uint32_t, std::int32_t>> items;
        for (const auto& item : store.items) {
            if (item.count) items.push_back({item.item_id, item.count});
        }
        lines = items.size();
        if (!items.empty()) outbox_.push_back(encode_market_purchase(items));
        break;
    }
    case Store::Kind::barter:
    case Store::Kind::barter_ext: {
        std::vector<std::pair<const StoreItem*, std::uint32_t>> rows;
        for (const auto& item : store.items) {
            if (item.count) rows.push_back({&item, std::uint32_t(item.count)});
        }
        lines = rows.size();
        send_barter(rows);
        break;
    }
    case Store::Kind::cash: { // onBuyCashList onSubmit (kafrapts = 0)
        std::vector<std::pair<std::uint16_t, std::uint32_t>> items;
        for (const auto& item : store.items) {
            if (item.count) items.push_back({std::uint16_t(item.count), item.item_id});
        }
        lines = items.size();
        if (!items.empty()) outbox_.push_back(encode_cash_purchase(0, items));
        break;
    }
    case Store::Kind::none: break;
    }
    if (!lines) {
        say("先選好要買的物品和數量", true);
        return;
    }
    traces_.push_back("store purchase: " + std::to_string(lines) + " lines");
    // NpcStore.submit empties the purchase list; the market keeps the rows
    // until the result shows what was bought.
    if (store.kind == Store::Kind::market) return;
    for (auto& item : store.items) item.count = 0;
    ++store_version;
}

void ShopsInvData::send_barter(const std::vector<std::pair<const StoreItem*, std::uint32_t>>& rows) {
    if (rows.empty()) return;
    std::vector<BarterLine> lines;
    for (const auto& [item, amount] : rows) {
        BarterLine line{item->item_id, amount, 0xffff, item->shop_index};
        // onBarterBuyList onSubmit; rathena looks for the currency itself (npc_barter_purchase).
        if (store.kind == Store::Kind::barter && !item->currencies.empty()) {
            if (const auto* have = find_item(item->currencies.front().item_id)) line.inventory_index = have->index;
        }
        lines.push_back(line);
    }
    // onBarterBuyList / onExpandedBarterBuyList onSubmit
    outbox_.push_back(store.kind == Store::Kind::barter ? encode_barter_purchase(lines) : encode_barter_ext_purchase(lines));
}

void ShopsInvData::barter_rows(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows) {
    if (!barter()) return;
    std::vector<std::pair<const StoreItem*, std::uint32_t>> wanted;
    for (const auto& [row, amount] : rows) {
        const auto found = std::ranges::find(store.items, row, &StoreItem::shop_index);
        if (found == store.items.end()) return;
        wanted.push_back({&*found, amount});
    }
    send_barter(wanted);
    traces_.push_back("store purchase: " + std::to_string(wanted.size()) + " lines");
}

void ShopsInvData::buy_and_close(const std::vector<std::pair<std::uint32_t, std::int32_t>>& items) {
    if (!market() || items.empty()) return;
    close_when_bought_ = true;
    outbox_.push_back(encode_market_purchase(items));
    traces_.push_back("store purchase: " + std::to_string(items.size()) + " lines");
}

void ShopsInvData::close_store() {
    // NpcStore.StoreClosePacket (PACKETVER >= 20131223).
    switch (store.kind) {
    case Store::Kind::market: outbox_.push_back(only(cz_npc_market_close)); break;
    case Store::Kind::barter: outbox_.push_back(only(cz_npc_barter_market_close)); break;
    case Store::Kind::barter_ext: outbox_.push_back(only(cz_npc_expanded_barter_market_close)); break;
    case Store::Kind::cash: outbox_.push_back(only(cz_npc_trade_quit)); break;
    case Store::Kind::none: return;
    }
    traces_.push_back("store closed");
    drop_store();
}

void ShopsInvData::drop_store() {
    if (store.kind == Store::Kind::none) return;
    store = {};
    close_when_bought_ = false;
    ++store_version;
}

void ShopsInvData::npc_trade_quit() {
    outbox_.push_back(only(cz_npc_trade_quit));
    traces_.push_back("npc shop closed (CZ_NPC_TRADE_QUIT)");
}

void ShopsInvData::request_expansion() {
    // InventoryCommon.js onInventoryExpand: one of the three items must be in the bag.
    const bool have = std::ranges::any_of(expansion_items, [&](std::uint32_t id) { return find_item(id) != nullptr; });
    if (!have) {
        say("身上沒有擴充背包需要的道具", true); // 3564
        return;
    }
    outbox_.push_back(only(cz_req_open_msgbox_extend_bodyitem_size));
    traces_.push_back("expansion requested");
}

void ShopsInvData::answer_expansion(bool yes) {
    if (!expand_ask) return;
    // InventoryExpandReq / InventoryExpandCancel.
    outbox_.push_back(only(yes ? cz_req_extend_bodyitem_size : cz_close_msgbox_extend_bodyitem_size));
    traces_.push_back(yes ? "expansion confirmed" : "expansion cancelled");
    expand_ask.reset();
    ++expand_version;
}

void ShopsInvData::move_tab(std::uint16_t index, bool to_favorite) {
    if (!inventory || !inventory->contains(index)) return;
    const auto& item = inventory->at(index);
    if (item.wear_state || item.place_etc_tab == to_favorite) return;
    outbox_.push_back(encode_inventory_tab(index, to_favorite));
    traces_.push_back("move item " + std::to_string(index) + (to_favorite ? " to favourites" : " back"));
}

void ShopsInvData::send_materials(bool ok, const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items) {
    if (!materials_type) return;
    // ConvertItems.validItemSend: Type 0, Action 1 with the list or 0 without.
    // roBrowser always sends Type 0 (it only opens the window for type 0);
    // the server's type is sent back here (rathena clif_parse_ItemListWindowSelected
    // also accepts 1 and 2, Four Spirit Analysis).
    const bool send_list = ok && !items.empty();
    outbox_.push_back(encode_itemlist_res(*materials_type, send_list ? 1 : 0,
                                          send_list ? items : std::vector<std::pair<std::uint16_t, std::uint16_t>>{}));
    traces_.push_back("materials sent: " + std::to_string(send_list ? items.size() : 0) + " lines");
    materials_type.reset();
    ++materials_version;
}
