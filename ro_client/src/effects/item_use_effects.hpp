#pragma once
// The effect the client plays on a unit when ZC_USE_ITEM_ACK says it used an
// item: a red potion's EF_POTION1 (204), a blue potion's EF_POTION5 (208),
// food's EF_POTION7 (210), Awakening Potion's EF_POTION_ (219) ...
//
// The server sends none of these: rathena pc_itemheal only updates HP
// (status_heal flag 1 -> pc_heal type 1 -> clif_updatestatus), so every client
// picks the effect from the item id and plays it on the user for every
// accepted ack, its own or another player's (clif_useitemack goes to AREA).
// rustnarok-client events.rs MapEvent::ItemUsed (MIT) plays table.item(item)
// on the user; roBrowserLegacy Item.js onItemUseAnswer does the same through
// EffectManager.spamItem (behaviour only, GPL).
//
// The table is generated from rustnarok-client src/fx/effects.txt `item`
// lines (MIT OR Apache-2.0) by tools/datagen/gen_item_use_effects.py.
#include <algorithm>
#include <array>
#include <cstdint>
#include <iterator>
#include <optional>

namespace client::item_use_effects {

struct Entry {
    std::uint32_t item;
    int effect;
};

inline constexpr Entry table[]{
#include "effects/item_use_effects_table.inc"
};

/// The effect for a used item, or none for items that show nothing (wings, boxes, scrolls ...).
[[nodiscard]] constexpr std::optional<int> effect_for(std::uint32_t item) {
    const auto* found = std::lower_bound(std::begin(table), std::end(table), item,
                                         [](const Entry& e, std::uint32_t id) { return e.item < id; });
    if (found == std::end(table) || found->item != item) return std::nullopt;
    return found->effect;
}

} // namespace client::item_use_effects
