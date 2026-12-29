#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// NPC market / barter / point shops, the inventory expansion, the bag's
// favourite tab and the material list (ZC_ITEMLISTWIN_OPEN), from the
// coverage inventory (docs/4-status/42-coverage/421-client-coverage.md §8 items 1, 5, 6;
// docs/9-archive/94-client-features/shops-inv.md). Ports of roBrowserLegacy
// src/Engine/MapEngine/Store.js, Item.js, src/UI/Components/NpcStore/NpcStore.js,
// Inventory/InventoryCommon.js and MakeItemSelection/ItemListWindowSelection.js
// (+ ItemConvertSelection/ConvertItems.js).
//
// Packet layouts at PACKETVER 20260219 (Main) from rathena
// src/map/packets_struct.hpp, packets.hpp and clif.cpp; client -> server
// opcodes from the compiled packet table (clif_packetdb.hpp + clif_shuffle.hpp,
// last definition wins), cross-checked with Hercules src/map/packets_struct.h.
namespace shops_inv {

inline constexpr std::uint16_t
    // NPC market (marketshop): clif_npc_market_open / clif_npc_market_purchase_ack.
    zc_npc_market_open = 0x0b7a, zc_npc_market_purchase_result = 0x0b4e, cz_npc_market_purchase = 0x09d6,
    cz_npc_market_close = 0x09d8,
    // Barter and extended barter: clif_barter_open / clif_barter_extended_open.
    zc_npc_barter_market_iteminfo = 0x0b78, zc_npc_expanded_barter_market_iteminfo = 0x0b79,
    cz_npc_barter_market_purchase = 0x0b0f, cz_npc_barter_market_close = 0x0b12,
    cz_npc_expanded_barter_market_purchase = 0x0b57, cz_npc_expanded_barter_market_close = 0x0b58,
    // Cash / point shops (cashshop, pointshop, itemshop): clif_cashshop_show / clif_cashshop_ack.
    zc_pc_cash_point_itemlist = 0x0287, zc_pc_cash_point_update = 0x0289, cz_pc_buy_cash_point_item = 0x0288,
    // Closing any other NPC shop (clif_parse_NPCShopClosed).
    cz_npc_trade_quit = 0x09d4,
    // ZC_PC_PURCHASE_RESULT, also the barter result (clif_npc_buy_result).
    zc_pc_purchase_result = 0x00ca,
    // Inventory expansion (clif_parse_inventory_expansion_*).
    cz_req_open_msgbox_extend_bodyitem_size = 0x0b14, zc_ack_open_msgbox_extend_bodyitem_size = 0x0b15,
    cz_req_extend_bodyitem_size = 0x0b16, zc_ack_extend_bodyitem_size = 0x0b17, zc_extend_bodyitem_size = 0x0b18,
    cz_close_msgbox_extend_bodyitem_size = 0x0b19,
    // Favourite tab (clif_parse_MoveItem / clif_favorite_item).
    cz_inventory_tab = 0x0907, zc_inventory_tab = 0x0908,
    // Material list (clif_skill_itemlistwindow / clif_parse_ItemListWindowSelected).
    zc_itemlistwin_open = 0x07e3, cz_itemlistwin_res = 0x07e4;

// rathena src/common/mmo.hpp INVENTORY_BASE_SIZE; the expansion items
// (src/map/itemdb.hpp ITEMID_INVENTORY_EX_EVT / _DIS / plain), in the order
// rathena and InventoryCommon.js onInventoryExpand look for them.
inline constexpr int inventory_base_size = 100;
inline constexpr std::uint32_t expansion_items[]{25791, 25792, 25793};

// "No limit" in the stock fields (rathena sends -1).
inline constexpr std::int64_t unlimited = -1;

struct Currency { // ZC_NPC_EXPANDED_BARTER_MARKET_ITEMINFO_sub2
    std::uint32_t item_id = 0;
    std::uint16_t refine = 0;
    std::uint32_t amount = 0;
    std::uint16_t type = 0;
};

struct StoreItem {
    std::uint32_t item_id = 0;
    std::uint16_t type = 0;
    std::int64_t price = 0;    // Zeny (market, extended barter) or points (cash / point shop)
    std::int64_t discount = 0; // cash / point shop discountPrice
    std::int64_t stock = unlimited;
    std::uint32_t weight = 0;   // tenths, as rathena's item_data::weight
    std::uint32_t shop_index = 0;
    std::uint32_t location = 0, refine = 0;
    std::uint16_t view = 0;
    std::vector<Currency> currencies; // barter: one; extended barter: any number
    int count = 0;                    // in the purchase list
    [[nodiscard]] std::int64_t unit_price() const { return discount ? discount : price; }
};

struct Store {
    enum class Kind { none, market, barter, barter_ext, cash } kind = Kind::none;
    std::vector<StoreItem> items;
    std::int64_t points = 0, kafra_points = 0; // cash / point shop
    // NpcStore.onMarketShopResultUI: what a market purchase bought.
    struct Bought {
        std::uint32_t item_id = 0;
        std::uint16_t amount = 0;
        std::uint32_t price = 0;
    };
    std::optional<std::vector<Bought>> result;
};

// Decoders (exposed for the test). Packets include the header.
[[nodiscard]] std::vector<StoreItem> decode_market_open(std::span<const std::uint8_t> p);
[[nodiscard]] std::pair<int, std::vector<Store::Bought>> decode_market_result(std::span<const std::uint8_t> p);
[[nodiscard]] std::vector<StoreItem> decode_barter(std::span<const std::uint8_t> p);
[[nodiscard]] std::vector<StoreItem> decode_barter_ext(std::span<const std::uint8_t> p);
[[nodiscard]] Store decode_cash_list(std::span<const std::uint8_t> p);

// Encoders (exposed for the test).
struct BarterLine {
    std::uint32_t item_id = 0, amount = 0;
    std::uint16_t inventory_index = 0xffff; // the currency's bag slot (Store.js onBarterBuyList; -1 when missing)
    std::uint32_t shop_index = 0;
};
[[nodiscard]] ro::protocol::Bytes encode_market_purchase(const std::vector<std::pair<std::uint32_t, std::int32_t>>& items);
[[nodiscard]] ro::protocol::Bytes encode_barter_purchase(const std::vector<BarterLine>& lines);
[[nodiscard]] ro::protocol::Bytes encode_barter_ext_purchase(const std::vector<BarterLine>& lines);
[[nodiscard]] ro::protocol::Bytes encode_cash_purchase(std::uint32_t kafra_points,
                                                       const std::vector<std::pair<std::uint16_t, std::uint32_t>>& items);
[[nodiscard]] ro::protocol::Bytes encode_inventory_tab(std::uint16_t index, bool to_favorite);
[[nodiscard]] ro::protocol::Bytes encode_itemlist_res(std::uint32_t type, std::uint32_t action,
                                                      const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items);

} // namespace shops_inv

class ShopsInvData {
public:
    // rathena struct sizes at PACKETVER 20260219; -1 = length at offset 2.
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Returns false when the packet is not one of the above.
    bool handle(std::span<const std::uint8_t> packet);
    // ZC_PC_PURCHASE_RESULT: true when it answered a barter (consumed here,
    // Store.js onBuyResult closes the barter window).
    bool purchase_result(std::uint8_t code);

    // Set by the caller every frame (main.cpp window_context).
    std::int64_t zeny = 0, weight = 0, max_weight = 0;
    std::string hero_name;
    const std::map<std::uint16_t, ro::protocol::InventoryItem>* inventory = nullptr;
    std::function<std::string(std::uint32_t)> item_name;

    // --- the store window (NpcStore.js) ---
    shops_inv::Store store;
    unsigned store_version = 0;
    // Adds delta (negative takes away) of row to the purchase list with
    // NpcStore.js transferItem's checks; false when refused (with a notice).
    bool add(std::size_t row, int delta);
    // NpcStore.submit: sends the purchase list and empties it.
    void submit();
    // The market's list while something can be bought from it; null once it shows what was bought.
    [[nodiscard]] const shops_inv::Store* market() const {
        return store.kind == shops_inv::Store::Kind::market && !store.result ? &store : nullptr;
    }
    // An open barter shop, plain or extended.
    [[nodiscard]] const shops_inv::Store* barter() const {
        using Kind = shops_inv::Store::Kind;
        return store.kind == Kind::barter || store.kind == Kind::barter_ext ? &store : nullptr;
    }
    // For a plugin: exchanges these rows (shop_index, how many), whatever is in the window's own list. The answer
    // closes the shop (purchase_result).
    void barter_rows(const std::vector<std::pair<std::uint32_t, std::uint32_t>>& rows);
    // For a plugin: sends this list, whatever is in the window's own. Nobody would click the result away, and the
    // server lets one do nothing else while the market is open, so a success closes it.
    void buy_and_close(const std::vector<std::pair<std::uint32_t, std::int32_t>>& items);
    // NpcStore.onRemove / StoreClosePacket: closes the window and tells the server.
    void close_store();
    // The server has ended it by itself (a map change): gone without a word to it.
    void drop_store();
    [[nodiscard]] std::int64_t total_price() const;  // NpcStore.calculateCost
    [[nodiscard]] std::int64_t total_weight() const; // NpcStore.calculateWeight (all kinds here)
    // The ordinary NPC shop (shop_window.hpp) was closed: CZ_NPC_TRADE_QUIT
    // (NpcStore.StoreClosePacket default case).
    void npc_trade_quit();

    // --- inventory expansion (InventoryCommon.js) ---
    int expansion = 0; // ZC_EXTEND_BODYITEM_SIZE
    [[nodiscard]] int capacity() const { return shops_inv::inventory_base_size + expansion; }
    // The expand button: CZ_REQ_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE when the bag
    // holds one of the expansion items.
    void request_expansion();
    // The confirmation (ZC_ACK_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE result 0).
    struct ExpandAsk {
        std::uint32_t item_id = 0;
        int from = 0, to = 0;
    };
    std::optional<ExpandAsk> expand_ask;
    unsigned expand_version = 0;
    void answer_expansion(bool yes);

    // --- favourite tab ---
    // An item dropped on a tab (InventoryCommon.js onTabDrop).
    void move_tab(std::uint16_t index, bool to_favorite);
    // ZC_INVENTORY_TAB: (index, in the favourite tab); main.cpp updates the bag.
    std::vector<std::pair<std::uint16_t, bool>> take_tab_moves() { return std::exchange(tab_moves_, {}); }

    // --- material list (ItemListWindowSelection.js / ConvertItems.js) ---
    std::optional<std::uint32_t> materials_type; // ZC_ITEMLISTWIN_OPEN type while open
    unsigned materials_version = 0;
    // ConvertItems.validItemSend: ok sends the list, otherwise action 0.
    void send_materials(bool ok, const std::vector<std::pair<std::uint16_t, std::uint16_t>>& items);

    // ZC_NPC_MARKET_PURCHASE_RESULT, once: 0 is success.
    std::optional<int> take_market_answer() { return std::exchange(market_answer_, std::nullopt); }

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    // Trace lines (main.cpp prints them with --trace).
    std::vector<std::string> take_traces() { return std::exchange(traces_, {}); }

private:
    std::optional<int> market_answer_;
    bool close_when_bought_ = false;
    [[nodiscard]] std::string name(std::uint32_t item_id) const;
    void say(std::string text, bool error);
    void open_store(shops_inv::Store::Kind kind, std::vector<shops_inv::StoreItem> items);
    [[nodiscard]] const ro::protocol::InventoryItem* find_item(std::uint32_t item_id) const;
    void send_barter(const std::vector<std::pair<const shops_inv::StoreItem*, std::uint32_t>>& rows);

    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::string> traces_;
    std::vector<std::pair<std::uint16_t, bool>> tab_moves_;
};
