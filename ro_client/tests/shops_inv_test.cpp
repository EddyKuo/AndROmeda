// shops_inv: market / barter / point shop packets, inventory expansion, the
// favourite tab and the material list at PACKETVER 20260219 (rathena
// src/map/packets_struct.hpp, packets.hpp, clif.cpp).
#include "windows/shops_inv_data.hpp"

#include <cstdio>
#include <tuple>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
using ro::protocol::Bytes;
void put16(Bytes& b, std::uint32_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, v & 0xffff);
    put16(b, v >> 16);
}
Bytes header(std::uint16_t id) {
    Bytes b;
    put16(b, id);
    put16(b, 0);
    return b;
}
Bytes done(Bytes b) {
    b[2] = std::uint8_t(b.size());
    b[3] = std::uint8_t(b.size() >> 8);
    return b;
}
} // namespace

int main() {
    using namespace shops_inv;
    // ZC_NPC_MARKET_OPEN: two 19-byte rows, the second with qty -1.
    Bytes market = header(zc_npc_market_open);
    for (const auto& [id, price, qty] : {std::tuple{501u, 50u, 100u}, std::tuple{502u, 100u, 0xffffffffu}}) {
        put32(market, id);
        market.push_back(0); // type
        put32(market, price);
        put32(market, qty);
        put16(market, 70); // weight
        put32(market, 0);  // location
    }
    market = done(market);
    check(market.size() == 4 + 2 * 19, "market row size 19");
    const auto rows = decode_market_open(market);
    check(rows.size() == 2 && rows[0].item_id == 501 && rows[0].price == 50 && rows[0].stock == 100 &&
              rows[0].weight == 70 && rows[1].stock == unlimited,
          "market rows");

    { // a plugin buys: sent as told, and closed by the success, since nobody clicks the result away
        ShopsInvData plugin;
        plugin.buy_and_close({{501, 3}});
        check(plugin.take_outbox().empty(), "no market is open");
        const auto answer = [](std::uint16_t code) {
            Bytes b = header(zc_npc_market_purchase_result);
            put16(b, code);
            return done(b);
        };
        (void)plugin.handle(market);
        plugin.buy_and_close({{501, 3}, {502, 1000}});
        auto sent = plugin.take_outbox();
        check(sent.size() == 1 && sent[0].size() == 4 + 2 * 8, "both lines in one packet");
        (void)plugin.handle(answer(0xffff));
        check(plugin.take_market_answer() == -1 && plugin.market(), "refused: the list stays");
        plugin.buy_and_close({{501, 3}});
        (void)plugin.take_outbox();
        (void)plugin.handle(answer(0));
        sent = plugin.take_outbox();
        check(plugin.take_market_answer() == 0 && !plugin.take_market_answer() && !plugin.market() &&
                  plugin.store.kind == Store::Kind::none, "bought and closed");
        check(sent.size() == 1 && sent[0].size() == 2 && sent[0][0] == 0xd8 && sent[0][1] == 0x09, "CZ_NPC_MARKET_CLOSE");
    }

    { // ended by the server: nothing is sent, and what was asked of it closes no later one
        ShopsInvData moved;
        (void)moved.handle(market);
        moved.buy_and_close({{501, 1}});
        (void)moved.take_outbox();
        const auto version = moved.store_version;
        moved.drop_store();
        check(moved.store.kind == Store::Kind::none && !moved.market() && moved.store_version == version + 1 && moved.take_outbox().empty(), "dropped");
        moved.drop_store();
        check(moved.store_version == version + 1, "nothing left to drop");
    }

    ShopsInvData data;
    data.zeny = 1000;
    check(data.handle(market) && data.store.kind == Store::Kind::market && data.store.items.size() == 2, "market opens");
    check(data.add(0, 10) && data.store.items[0].count == 10, "add 10");
    check(!data.add(0, 11), "11 more costs 1050 > 1000 zeny (NpcStore transferItem)");
    check(data.add(1, -1) == true && data.store.items[1].count == 0, "taking from an empty row is harmless");
    data.submit();
    auto out = data.take_outbox();
    check(out.size() == 1 && out[0].size() == 4 + 8 && out[0][0] == 0xd6 && out[0][1] == 0x09 && out[0][2] == 12 &&
              out[0][4] == 0xf5 && out[0][5] == 0x01 && out[0][8] == 10,
          "CZ_NPC_MARKET_PURCHASE 501 x10");
    // ZC_NPC_MARKET_PURCHASE_RESULT 0x0b4e: result.W then ITID.L qty.W price.L.
    Bytes result = header(zc_npc_market_purchase_result);
    put16(result, 0);
    put32(result, 501);
    put16(result, 10);
    put32(result, 50);
    result = done(result);
    check(data.handle(result) && data.store.result && data.store.result->size() == 1 &&
              (*data.store.result)[0].amount == 10,
          "market result list");
    data.close_store();
    out = data.take_outbox();
    check(out.size() == 1 && out[0].size() == 2 && out[0][0] == 0xd8 && out[0][1] == 0x09, "CZ_NPC_MARKET_CLOSE");
    check(data.store.kind == Store::Kind::none, "closed");

    // review U7: the Zeny check counts what the stock lets in. 2 left at 400
    // each: asking for 10 adds 2 (800 <= 1000), not "10 x 400 > 1000".
    Bytes few = header(zc_npc_market_open);
    put32(few, 503);
    few.push_back(0);
    put32(few, 400);
    put32(few, 2);
    put16(few, 10);
    put32(few, 0);
    few = done(few);
    check(data.handle(few) && data.store.kind == Store::Kind::market && data.store.items.size() == 1, "market with 2 left");
    check(data.add(0, 10) && !data.store.items.empty() && data.store.items[0].count == 2, "10 asked, the 2 in stock added");
    check(!data.add(0, 1), "nothing more in stock");
    data.close_store();
    (void)data.take_outbox();
    check(data.store.kind == Store::Kind::none, "closed again");

    // ZC_NPC_BARTER_MARKET_ITEMINFO: 31-byte rows.
    Bytes barter = header(zc_npc_barter_market_iteminfo);
    put32(barter, 1000);  // Gemstone_Blue (example)
    barter.push_back(3);  // type
    put32(barter, 0xffffffffu);
    put32(barter, 717);   // currency
    put32(barter, 500);   // currency amount
    put32(barter, 10);    // weight
    put32(barter, 2);     // shop index
    put16(barter, 0);
    put32(barter, 0);
    barter = done(barter);
    check(barter.size() == 4 + 31, "barter row size 31");
    std::map<std::uint16_t, ro::protocol::InventoryItem> bag;
    bag[7].index = 7, bag[7].item_id = 717, bag[7].amount = 500;
    data.inventory = &bag;
    data.max_weight = 1000;
    data.weight = 0;
    // review T4: every items[0] below is read only when the list has a row.
    check(data.handle(barter) && data.store.kind == Store::Kind::barter && !data.store.items.empty() &&
              data.store.items[0].currencies.size() == 1 &&
              data.store.items[0].currencies[0].amount == 500 && data.store.items[0].shop_index == 2,
          "barter row");
    check(!data.add(0, 101), "barter weight check (NpcStore data-weight)");
    check(data.add(0, 1), "barter add 1");
    data.submit();
    out = data.take_outbox();
    // itemId.L amount.L invIndex.W shopIndex.L
    check(out.size() == 1 && out[0].size() == 4 + 14 && out[0][0] == 0x0f && out[0][1] == 0x0b && out[0][4] == 0xe8 &&
              out[0][5] == 0x03 && out[0][8] == 1 && out[0][12] == 7 && out[0][14] == 2,
          "CZ_NPC_BARTER_MARKET_PURCHASE with the currency's bag index");
    check(data.purchase_result(12) && data.store.kind == Store::Kind::none, "barter result closes");
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x12 && out[0][1] == 0x0b, "CZ_NPC_BARTER_MARKET_CLOSE after the result");
    check(!data.purchase_result(0), "ZC_PC_PURCHASE_RESULT without a barter is the NPC shop's");
    { // a plugin's order: by the server's number of the row, whatever the window's own list holds
        data.barter_rows({{2, 3}});
        check(data.take_outbox().empty() && !data.barter(), "no barter shop is open");
        (void)data.handle(barter);
        check(data.barter() && !data.market() && data.add(0, 1), "open, one in the window's list");
        data.barter_rows({{0, 3}});
        check(data.take_outbox().empty(), "no such row");
        data.barter_rows({{2, 3}});
        const auto sent = data.take_outbox();
        check(sent.size() == 1 && sent[0].size() == 4 + 14 && sent[0][0] == 0x0f && sent[0][8] == 3 && sent[0][12] == 7 && sent[0][14] == 2,
              "only what the plugin asked for");
        check(data.purchase_result(0) && !data.barter() && data.take_outbox().size() == 1, "the answer closes it");
    }

    // ZC_NPC_EXPANDED_BARTER_MARKET_ITEMINFO (PACKETVER_MAIN_NUM >= 20250402): 36 + 12 * currencies.
    Bytes ext = header(zc_npc_expanded_barter_market_iteminfo);
    put32(ext, 1);   // items_count
    put32(ext, 531); // nameid
    put16(ext, 0);   // type
    put32(ext, 0xffffffffu);
    put32(ext, 40);  // weight
    put32(ext, 0);   // index
    put32(ext, 100); // zeny
    put16(ext, 0);
    put32(ext, 0);
    put32(ext, 2); // currency_count
    put32(ext, 0); // refine_level
    for (const auto id : {512u, 702u}) {
        put32(ext, id);
        put16(ext, 0);
        put32(ext, id == 512 ? 2 : 1);
        put16(ext, 3);
    }
    ext = done(ext);
    check(ext.size() == 8 + 36 + 24, "expanded barter size");
    check(data.handle(ext) && data.store.kind == Store::Kind::barter_ext && !data.store.items.empty() &&
              data.store.items[0].currencies.size() == 2 &&
              data.store.items[0].price == 100 && data.store.items[0].currencies[0].amount == 2,
          "expanded barter row");
    check(data.add(0, 3), "expanded barter add 3");
    data.submit();
    out = data.take_outbox();
    check(out.size() == 1 && out[0].size() == 4 + 12 && out[0][0] == 0x57 && out[0][1] == 0x0b && out[0][4] == 0x13 &&
              out[0][5] == 0x02 && out[0][12] == 3,
          "CZ_NPC_EXPANDED_BARTER_MARKET_PURCHASE itemId shopIndex amount");
    data.close_store();
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x58 && out[0][1] == 0x0b, "CZ_NPC_EXPANDED_BARTER_MARKET_CLOSE");

    // ZC_PC_CASH_POINT_ITEMLIST: cash.L kafra.L then 13-byte rows.
    Bytes cash = header(zc_pc_cash_point_itemlist);
    put32(cash, 30);
    put32(cash, 0);
    put32(cash, 10);
    put32(cash, 10);
    cash.push_back(0);
    put32(cash, 501);
    cash = done(cash);
    check(cash.size() == 12 + 13, "cash list size");
    check(data.handle(cash) && data.store.kind == Store::Kind::cash && data.store.points == 30 &&
              !data.store.items.empty() && data.store.items[0].item_id == 501,
          "point shop opens");
    check(data.add(0, 2), "point shop add");
    data.submit();
    out = data.take_outbox();
    // len.W kafraPoints.L count.W { amount.W itemId.L }
    check(out.size() == 1 && out[0].size() == 10 + 6 && out[0][0] == 0x88 && out[0][1] == 0x02 && out[0][8] == 1 &&
              out[0][10] == 2 && out[0][12] == 0xf5,
          "CZ_PC_BUY_CASH_POINT_ITEM");
    Bytes update;
    put16(update, zc_pc_cash_point_update);
    put32(update, 10);
    put32(update, 0);
    put16(update, 0);
    check(data.handle(update) && data.store.points == 10 && data.store.kind == Store::Kind::cash, "points update, stays open");
    data.close_store();
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0xd4 && out[0][1] == 0x09, "point shop closes with CZ_NPC_TRADE_QUIT");

    // Inventory expansion.
    Bytes size;
    put16(size, zc_extend_bodyitem_size);
    put16(size, 20);
    check(data.handle(size) && data.capacity() == 120, "ZC_EXTEND_BODYITEM_SIZE");
    data.request_expansion();
    out = data.take_outbox();
    check(out.empty(), "no expansion item: nothing sent (msg 3564)");
    bag[9].index = 9, bag[9].item_id = 25793, bag[9].amount = 1;
    data.request_expansion();
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x14 && out[0][1] == 0x0b, "CZ_REQ_OPEN_MSGBOX_EXTEND_BODYITEM_SIZE");
    Bytes ask;
    put16(ask, zc_ack_open_msgbox_extend_bodyitem_size);
    ask.push_back(0);
    put32(ask, 25793);
    check(data.handle(ask) && data.expand_ask && data.expand_ask->from == 120 && data.expand_ask->to == 130, "ask");
    data.answer_expansion(true);
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x16 && out[0][1] == 0x0b && !data.expand_ask, "CZ_REQ_EXTEND_BODYITEM_SIZE");
    check(data.handle(ask), "ask again");
    data.answer_expansion(false);
    out = data.take_outbox();
    check(out.size() == 1 && out[0][0] == 0x19 && out[0][1] == 0x0b, "CZ_CLOSE_MSGBOX_EXTEND_BODYITEM_SIZE");

    // Favourite tab.
    data.move_tab(7, true);
    out = data.take_outbox();
    check(out.size() == 1 && out[0].size() == 5 && out[0][0] == 0x07 && out[0][1] == 0x09 && out[0][2] == 7 && out[0][4] == 0,
          "CZ_INVENTORY_TAB favourite = 0 moves into the tab");
    Bytes tab;
    put16(tab, zc_inventory_tab);
    put16(tab, 7);
    tab.push_back(0);
    check(data.handle(tab), "ZC_INVENTORY_TAB");
    const auto moves = data.take_tab_moves();
    check(moves.size() == 1 && moves[0].first == 7 && moves[0].second, "favorite 0 = in the favourite tab");

    // Material list.
    Bytes win;
    put16(win, zc_itemlistwin_open);
    put32(win, 0);
    check(data.handle(win) && data.materials_type == 0u, "ZC_ITEMLISTWIN_OPEN");
    data.send_materials(true, {{7, 3}});
    out = data.take_outbox();
    check(out.size() == 1 && out[0].size() == 12 + 4 && out[0][0] == 0xe4 && out[0][1] == 0x07 && out[0][8] == 1 &&
              out[0][12] == 7 && out[0][14] == 3 && !data.materials_type,
          "CZ_ITEMLISTWIN_RES type 0 action 1 index amount");

    if (failures) return 1;
    std::puts("shops_inv: all checks passed");
    return 0;
}
