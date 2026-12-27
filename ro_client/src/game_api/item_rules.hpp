// game_api: what a plugin may never use up or sell, whatever permission it has (263 §3, 266 §15). Pure logic.
#pragma once

#include "ro/protocol.hpp"

#include <cstdint>
#include <string>

namespace client::game_api {

using Item = ro::protocol::InventoryItem;

// A card album, card box or sealed card: opening one is a gamble the player makes by hand.
[[nodiscard]] bool opens_cards(std::uint32_t item_id, const std::string& name);
// Empty: allowed; else a 266 §15 reason. name: the item's in the client's tables, empty when unknown.
[[nodiscard]] std::string use_refusal(const Item& item, const std::string& name);
[[nodiscard]] std::string sell_refusal(const Item& item, const std::string& name, bool quest_item);

// Whether a quest's text speaks of the item: the server never says which items a quest asks for, so the words
// are all there is. text: with its markup; name: the shown one, empty when unknown.
[[nodiscard]] bool quest_text_names(const std::string& text, std::uint32_t item_id, const std::string& name);

} // namespace client::game_api
