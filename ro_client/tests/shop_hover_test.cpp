// shoptip56: the item under the mouse in every NPC shop list, for the item
// tooltip (item_tooltip.hpp): the ordinary NPC shop / vending / buying store
// window (shop_window.hpp), the market / barter / point shop and its
// purchase result (shops_inv_windows.hpp), and the cash shop's items and cart
// (cash_shop_window.hpp). The rows hand over the item ID and what the packet
// told of it (refine, cards, random options, grade).
#include "render/text.hpp"
#include "windows/cash_shop_window.hpp"
#include "windows/shop_window.hpp"
#include "windows/shops_inv_windows.hpp"

#include <cstdio>
#include <optional>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}

void test_shop_window() {
    ShopWindow shop;
    shop.place = {true, 100, 50};
    shop.choose(1);
    check(!shop.item_at(150, 100), "buy or sell question: no items");
    ShopWindow::Row potion{501, 0, "紅色藥水", nullptr, 50, 30000, 0};
    ShopWindow::Row sword{1201, 7, "短劍", nullptr, 5000, 1, 0};
    sword.refine = 7;
    sword.cards = {4001, 0, 0, 0};
    sword.options[0] = {17, 30, 0}, sword.options[1] = {18, 5, 0};
    sword.grade = 3;
    sword.identified = false;
    shop.show(ShopWindow::Mode::buy, {potion, sword});
    const auto first = shop.row_centre(0), second = shop.row_centre(1);
    check(first && second, "rows shown");
    if (!first || !second) return;
    const auto a = shop.item_at((*first)[0], (*first)[1]);
    check(a && a->item_id == 501 && a->refine == 0 && a->cards[0] == 0, "NPC buy row: the item");
    const auto b = shop.item_at((*second)[0] - 100, (*second)[1]);
    check(b && b->item_id == 1201 && b->refine == 7 && b->cards[0] == 4001 && b->options[0].value == 30 && b->options[1].index == 18 && b->grade == 3 &&
              !b->identified,
          "vending row: refine, cards, options, grade, identified");
    const auto ok = shop.button_centre(ShopWindow::Pick::Part::ok);
    check(!shop.item_at(ok[0], ok[1]), "buttons are not items");
    check(!shop.item_at(10, 10), "outside the window");
    shop.close();
    check(!shop.item_at((*first)[0], (*first)[1]), "closed");
}

void test_store(const TextRenderer& text) {
    ShopsInvData data;
    ShopsInvWindows windows;
    windows.data = &data;
    WindowContext ctx{text};
    const auto put = [](const ro::RasterImage&, float, float) {};

    // Extended barter: an item for two materials (NpcStore.js
    // ZC_NPC_EXPANDED_BARTER_MARKET_ITEMINFO).
    shops_inv::StoreItem sold;
    sold.item_id = 1201;
    sold.refine = 4;
    sold.price = 100;
    sold.currencies = {{909, 2, 10, 3}, {910, 0, 5, 3}};
    shops_inv::StoreItem other;
    other.item_id = 502;
    data.store.kind = shops_inv::Store::Kind::barter_ext;
    data.store.items = {sold, other};
    ++data.store_version;
    windows.draw(ctx, put);
    const auto plus0 = windows.centre_of("store", ShopsInvWindows::plus, 0);
    const auto plus1 = windows.centre_of("store", ShopsInvWindows::plus, 1);
    check(plus0 && plus1, "store rows");
    if (!plus0 || !plus1) return;
    // The name (first line), left of the buttons.
    const float name_x = (*plus0)[0] - 300;
    const auto item = windows.item_at(name_x, (*plus0)[1] - 8);
    check(item && item->item_id == 1201 && item->refine == 4, "store row: the item sold, with its refine");
    const auto row1 = windows.item_at(name_x, (*plus1)[1] - 8);
    check(row1 && row1->item_id == 502, "second row");
    // The materials on the second line, left to right.
    const float cost_y = (*plus0)[1] + 8;
    // Scanned from the window's left edge: 909 first, then 910.
    std::vector<std::uint32_t> seen;
    std::optional<item_tooltip::Source> first_material;
    for (float x = (*plus0)[0] - 460; x < (*plus0)[0] - 60; x += 2) {
        const auto m = windows.item_at(x, cost_y);
        if (!m || m->item_id == 1201) continue;
        if (seen.empty() || seen.back() != m->item_id) seen.push_back(m->item_id);
        if (!first_material) first_material = m;
    }
    check(seen == std::vector<std::uint32_t>{909, 910}, "materials left to right on the second line");
    check(first_material && first_material->refine == 2 && first_material->amount == 10,
          "first material: refine and amount");
    check(!windows.item_at((*plus0)[0], (*plus0)[1]), "the + button is not an item");

    // The market's purchase result (NpcStore.onMarketShopResultUI).
    data.store.kind = shops_inv::Store::Kind::market;
    data.store.result = std::vector<shops_inv::Store::Bought>{{503, 4, 100}};
    ++data.store_version;
    windows.draw(ctx, put);
    const auto ok = windows.centre_of("store", ShopsInvWindows::result_ok, 0);
    check(ok.has_value(), "result window");
    bool bought = false;
    if (ok) {
        for (float y = (*ok)[1]; y > (*ok)[1] - 120 && !bought; y -= 4) {
            const auto r = windows.item_at((*ok)[0] - 200, y);
            bought = r && r->item_id == 503 && r->amount == 4;
        }
    }
    check(bought, "result row: what was bought");
}

void test_cash_shop(const TextRenderer& text) {
    ShopEnchantData shop;
    shop.cash.open = true;
    shop.cash.tabs[0] = {{12210, 300}, {12211, 500}};
    ++shop.cash_version;
    WindowContext ctx{text};
    ctx.shop = &shop;
    CashShopWindow cash;
    cash.refresh(ctx);
    const auto add0 = cash.panel.centre_of(CashShopWindow::add, 0);
    const auto add1 = cash.panel.centre_of(CashShopWindow::add, 1);
    check(add0 && add1, "cash shop items");
    if (!add0 || !add1) return;
    const auto a = cash.item_at((*add0)[0] - 100, (*add0)[1] - 20);
    check(a && a->item_id == 12210, "cash shop item card");
    const auto b = cash.item_at((*add1)[0] - 100, (*add1)[1] - 20);
    check(b && b->item_id == 12211, "second card");
    check(!cash.item_at((*add0)[0], (*add0)[1]), "the add button is not an item");
}

} // namespace

int main() {
    test_shop_window();
    if (const auto font = TextRenderer::find_system_font()) {
        TextRenderer text(*font);
        test_store(text);
        test_cash_shop(text);
    } else {
        std::fprintf(stderr, "no system font: store and cash shop parts skipped\n");
    }
    if (failures == 0) std::printf("shop_hover_test: ok\n");
    return failures == 0 ? 0 : 1;
}
