// The client's own copy of the bag after an answer the server does not follow with the item (window_data.hpp).
#include "ui/window_data.hpp"

#include <array>
#include <iostream>
#include <stdexcept>
#include <string>

namespace {

void require(bool condition, const std::string& message) {
    if (!condition) throw std::runtime_error(message);
}

ro::protocol::InventoryItem item(std::uint16_t index, std::uint32_t id, std::uint16_t amount = 1) {
    ro::protocol::InventoryItem out;
    out.index = index, out.item_id = id, out.amount = amount;
    return out;
}

// 017d equip.W card.W result.B, then the edits it asks for
void answer(Bag& bag, std::uint8_t equip, std::uint8_t card, std::uint8_t result) {
    WindowData data;
    const std::array<std::uint8_t, 7> packet{0x7d, 0x01, equip, 0, card, 0, result};
    require(data.handle(packet), "handled");
    for (const auto& edit : data.take_inventory_edits()) apply_edit(bag, edit);
}

void test_card() {
    constexpr std::uint32_t clip = 2607, creamy = 4040, poring = 4001;
    Bag bag{{2, item(2, clip)}, {3, item(3, creamy)}, {4, item(4, poring, 2)}};
    answer(bag, 2, 3, 1);
    require(bag.at(2).cards[0] == 0 && bag.contains(3), "a failure changes nothing");
    answer(bag, 2, 3, 0);
    require(bag.at(2).cards[0] == creamy, "the last card of a stack is shown in the item");
    require(!bag.contains(3), "and has left the bag");
    answer(bag, 2, 4, 0);
    require(bag.at(2).cards[0] == creamy && bag.at(2).cards[1] == poring, "the next card goes into the next slot");
    require(bag.at(4).amount == 1, "one of two is left");
}

// Until its list is answered rathena drops every other skill (menuskill_id).
void test_pick() {
    const std::array<std::uint8_t, 8> list{0x77, 0x01, 8, 0, 2, 0, 5, 0};
    WindowData data;
    data.pick(std::nullopt);
    require(data.take_outbox().empty(), "nothing to answer");
    require(data.handle(list) && std::string(pick_kind(data.pick_list.kind)) == "identify" && data.pick_list.rows.size() == 2, "a list of two");
    data.pick(1);
    auto sent = data.take_outbox();
    require(sent.size() == 1 && sent[0] == ro::protocol::Bytes{0x78, 0x01, 5, 0}, "the second one is picked");
    require(data.pick_list.kind == ItemPick::Kind::none, "and the list is gone");
    require(data.handle(list), "again");
    data.pick(std::nullopt);
    sent = data.take_outbox();
    require(sent.size() == 1 && sent[0] == ro::protocol::Bytes{0x78, 0x01, 0xff, 0xff}, "the server is told that it was cancelled");
    require(data.handle(list), "once more");
    data.drop_pick();
    require(data.pick_list.kind == ItemPick::Kind::none && data.take_outbox().empty(), "a map move ends it on both sides");

    Bag bag{{2, item(2, 1705)}};
    bag.at(2).identified = false;
    const std::array<std::uint8_t, 5> known{0x79, 0x01, 2, 0, 0};
    require(data.handle(known), "the answer");
    for (const auto& edit : data.take_inventory_edits()) apply_edit(bag, edit);
    require(bag.at(2).identified, "the bag shows it");
}

} // namespace

int main() {
    try {
        test_pick();
        test_card();
        std::cout << "bag edit tests passed\n";
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
