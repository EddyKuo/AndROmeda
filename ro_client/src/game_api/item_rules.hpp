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
// char_id: our own character's. A potion with its maker's name is nothing to keep when the maker is ourselves.
[[nodiscard]] std::string sell_refusal(const Item& item, const std::string& name, bool quest_item, std::uint32_t char_id = 0);

// A weapon or armour that can be refined or hold cards, as far as the bag's list tells: no pet egg, which the server
// also calls armour.
[[nodiscard]] bool is_gear(const Item& item);
// How many cards still go in; slots: how many it has in all. A forged or named thing holds none (rathena
// itemdb_isspecial).
[[nodiscard]] int free_slots(const Item& gear, int slots);
// Whether the card belongs on this part of the body (rathena pc_insert_card). True also when the client was not told
// where the card goes: a card that was just picked up has no place until the next full list.
[[nodiscard]] bool card_fits(const Item& gear, const Item& card);

// Whether a quest's text speaks of the item: the server never says which items a quest asks for, so the words
// are all there is. text: with its markup; name: the shown one, empty when unknown.
[[nodiscard]] bool quest_text_names(const std::string& text, std::uint32_t item_id, const std::string& name);

} // namespace client::game_api
