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
    for (std::size_t i = 0; i < item.option_count && i < item.options.size(); ++i) {
        source.options += item.options[i].index != 0;
    }
    return source;
}

} // namespace item_tooltip
