// game_api: what an item is, apart from how many there are (266 §13 bag.fingerprint, 261 §4). Pure logic.
#pragma once

#include "ro/protocol.hpp"

#include <string>

namespace client::game_api {

// Differs when the slot holds another item, or the same one with another refine, grade, cards, options,
// binding, damage, identification or expiry. The amount, the favourite tab and being worn do not count:
// they change without the item becoming another one. 16 hex digits, stable between runs.
[[nodiscard]] std::string item_fingerprint(const ro::protocol::InventoryItem& item);

} // namespace client::game_api
