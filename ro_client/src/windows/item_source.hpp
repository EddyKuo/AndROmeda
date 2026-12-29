#pragma once

#include "windows/item_tooltip.hpp"

#include "ro/protocol.hpp"

// shoptip56: a bag, cart or storage item as the item tooltip's Source
// (item_tooltip.hpp), for the shop lists that show the hero's own items
// (selling, vending setup, buying store, materials).
namespace item_tooltip {

[[nodiscard]] inline Source source_of(const ro::protocol::InventoryItem& item) {
    Source source;
    source.item_id = item.item_id;
    source.refine = item.refine;
    source.identified = item.identified;
    source.cards = item.cards;
    source.grade = item.grade;
    source.type = item.type;
    source.location = item.location;
    for (std::size_t i = 0; i < item.option_count && i < item.options.size(); ++i) source.options[i] = item.options[i];
    return source;
}

// The other way round, for the item information window of a row in a list
// (its right click). slots: the item's card slots in iteminfo. Where the
// packet told no type, one with card slots, cards or a refine level is taken
// for equipment, so the window shows its cards (own choice).
[[nodiscard]] inline ro::protocol::InventoryItem inventory_item_of(const Source& source, int slots) {
    ro::protocol::InventoryItem item;
    item.item_id = source.item_id;
    item.amount = std::uint16_t(source.amount > 0 ? source.amount : 1);
    item.refine = std::uint8_t(source.refine);
    item.grade = std::uint8_t(source.grade);
    item.identified = source.identified;
    item.cards = source.cards;
    item.options = source.options;
    for (std::size_t i = 0; i < item.options.size(); ++i) {
        if (item.options[i].index) item.option_count = std::uint8_t(i + 1);
    }
    item.location = source.location;
    if (source.type >= 0) {
        item.type = std::uint8_t(source.type);
    } else {
        const bool gear = slots > 0 || source.refine > 0 || !card_ids(source.cards).empty() || item.option_count > 0;
        item.type = gear ? ro::protocol::it_armor : ro::protocol::it_etc;
    }
    item.equipment = item.type == ro::protocol::it_weapon || item.type == ro::protocol::it_armor ||
                     item.type == ro::protocol::it_shadowgear;
    return item;
}

} // namespace item_tooltip
