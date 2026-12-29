// The item under the mouse, which the hover box and the right click use
// (client_items.cpp): the bag / storage / cart window on each tab and
// scrolled, the trade window's two sides, the rows of a ui::Panel, and the
// item information made from a list row.
#include "ui/ui_panel.hpp"
#include "windows/inventory_window.hpp"
#include "windows/item_source.hpp"
#include "windows/trade_window.hpp"

#include <cstdint>
#include <iostream>
#include <string>
#include <vector>

namespace {

InventoryWindow::Entry entry(std::uint16_t index, std::uint32_t id, std::uint8_t type) {
    InventoryWindow::Entry e;
    e.item.index = index;
    e.item.item_id = id;
    e.item.type = type;
    e.item.amount = 1;
    return e;
}

} // namespace

int main() {
    using namespace ro::protocol;
    int failures = 0;
    const auto require = [&](bool ok, const std::string& what) {
        if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
    };
    using Tab = InventoryWindow::Tab;

    // A storage with 60 potions (nine rows, six in view), two weapons, one card and one etc item.
    InventoryWindow storage;
    storage.visible = true;
    storage.x = 330, storage.y = 140;
    std::vector<InventoryWindow::Entry> items;
    for (std::uint16_t i = 0; i < 60; ++i) items.push_back(entry(std::uint16_t(i + 1), 10000u + i, it_healing));
    items.push_back(entry(100, 1201, it_weapon));
    items.push_back(entry(101, 1202, it_weapon));
    items.back().item.identified = false;
    items.push_back(entry(102, 4001, it_card));
    items.push_back(entry(103, 909, it_etc));
    storage.set_entries(items);

    // Every item of every tab answers at the middle of its own slot, and only while in view.
    const auto each_in_view = [&](const char* where) {
        int seen = 0;
        for (const auto& e : items) {
            const auto at = storage.slot_centre(e.item.index);
            if (!at) continue;
            ++seen;
            const auto* under = storage.item_at((*at)[0], (*at)[1]);
            require(under && under->item.index == e.item.index && under->item.item_id == e.item.item_id,
                    std::string(where) + ": item " + std::to_string(e.item.item_id));
        }
        return seen;
    };
    storage.set_tab(Tab::usable);
    require(each_in_view("usable, top") == 42, "seven columns, six rows in view");
    const auto first = *storage.slot_centre(1);
    storage.scroll_to(2);
    require(each_in_view("usable, scrolled") == 42, "still a full page");
    require(!storage.slot_centre(1), "the first row went out of view");
    const auto* now = storage.item_at(first[0], first[1]);
    require(now && now->item.index == 15, "two rows down: the 15th item where the first was");
    storage.scroll_to(3);
    require(each_in_view("usable, bottom") == 39, "the last page: 60 - 21");
    storage.set_tab(Tab::equip);
    require(each_in_view("equip") == 2, "two weapons, from the top again");
    now = storage.item_at(first[0], first[1]);
    require(now && now->item.item_id == 1201, "the tab's first item, not the other tab's");
    require(!storage.item_at(first[0] + 2 * 34, first[1]), "an empty slot has nothing");
    storage.set_tab(Tab::etc);
    require(each_in_view("etc") == 2, "the card and the etc item");
    require(!storage.item_at(storage.x + 20, storage.y + 5), "title bar");
    require(!storage.item_at(storage.x + 20, storage.y + float(storage.height()) - 4), "footer");
    require(!storage.item_at(storage.x - 5, first[1]) && !storage.item_at(10, 10), "outside");
    storage.visible = false;
    require(!storage.item_at(first[0], first[1]), "a closed window");

    // Trade: theirs left, mine right.
    TradeWindow trade;
    trade.open("partner");
    trade.place.x = 200, trade.place.y = 100;
    TradeWindow::Entry sword, apple;
    sword.item.item_id = 1201;
    apple.item.item_id = 512;
    trade.theirs.items = {sword, apple};
    trade.mine.items = {apple};
    const float left = trade.place.x + 40, right = trade.place.x + float(trade.width()) - 40;
    std::vector<std::uint32_t> on_left, on_right;
    for (float y = trade.place.y; y < trade.place.y + float(trade.height()); ++y) {
        const auto note = [&](std::vector<std::uint32_t>& out, float x) {
            const auto* e = trade.item_at(x, y);
            const auto id = e ? e->item.item_id : 0;
            if (id && (out.empty() || out.back() != id)) out.push_back(id);
        };
        note(on_left, left);
        note(on_right, right);
    }
    require(on_left == std::vector<std::uint32_t>{1201, 512}, "their two items, top to bottom");
    require(on_right == std::vector<std::uint32_t>{512}, "my one item");
    require(!trade.item_at(trade.place.x + float(trade.width()) / 2, trade.place.y + 70), "between the sides");
    trade.close();
    require(!trade.item_at(left, trade.place.y + 70), "closed trade");

    // A panel's rows.
    ui::Panel panel;
    panel.place = {true, 50, 60};
    ui::canvas(panel.canvas(), 200, 100, ui::panel);
    panel.item(10, 30, 180, 28, {.item_id = 501});
    panel.item(10, 58, 180, 28, {.item_id = 0}); // unknown: no box
    require(panel.item_at(70, 100) && panel.item_at(70, 100)->item_id == 501, "row in screen coordinates");
    require(!panel.item_at(70, 125) && !panel.item_at(55, 65), "no item there");
    panel.place.visible = false;
    require(!panel.item_at(70, 100), "closed panel");

    // The information of a list row.
    auto bow = entry(7, 1701, it_weapon).item;
    bow.refine = 7, bow.location = 34, bow.cards = {4001, 0, 0, 0}, bow.identified = false, bow.grade = 2;
    bow.option_count = 3, bow.options[0].index = 1, bow.options[2] = {5, 12, 1}; // the second one is empty
    require(item_tooltip::source_of(bow).options[2].value == 12, "random options kept");
    const auto back = item_tooltip::inventory_item_of(item_tooltip::source_of(bow), 3);
    require(back.item_id == 1701 && back.type == it_weapon && back.location == 34 && back.refine == 7 &&
                back.cards == bow.cards && !back.identified && back.grade == 2 && back.equipment &&
                back.option_count == 3 && back.options[0].index == 1 && back.options[2].value == 12,
            "nothing lost on the way");
    require(item_tooltip::inventory_item_of({.item_id = 2301}, 1).type == it_armor, "no type, card slots: equipment");
    require(item_tooltip::inventory_item_of({.item_id = 501}, 0).type == it_etc, "no type, no slots");

    if (failures == 0) std::cout << "item_hover_test: ok\n";
    return failures == 0 ? 0 : 1;
}
