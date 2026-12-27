// game_api: how the client's numbers become the words of the sections (266 §13). Pure logic.
#pragma once

#include "game_api/agent_catalog.hpp"
#include "game_api/game_port.hpp"

#include <cstdint>
#include <string>
#include <vector>

namespace client::game_api {

// An item's kind in the control files (265): card, equipment, healing, ammo, material, usable, other. From
// the type the server sent with it (ro::protocol::ItemType).
[[nodiscard]] const char* item_category(int type);
// From the catalog, for an item on the ground, which comes without a type. Null when it is not there.
[[nodiscard]] Json item_category(const ItemFacts* facts);

// kind: the unit type of the spawn packet (rathena clif_bl_type). character_id 0 on a "player": a monster or
// an NPC wearing a player's body, "other". A summon of the Alchemist line fights like a companion.
// rathena START_NPC_NUM: the ids of NPCs and monsters begin here, those of accounts end below.
[[nodiscard]] constexpr bool is_npc_id(std::uint32_t id) { return id >= 110000000; }
[[nodiscard]] const char* unit_kind(int kind, std::uint32_t character_id, std::uint32_t job);

// session.storage.kind: "personal", "guild" or "other", from the name the list came with (rathena
// conf/inter_server.yml storage 0, storage.cpp storage_guild_storageopen; the further storages of
// inter_server.yml have their own). Plugins may only use the personal one, so a name nobody knows is "other".
[[nodiscard]] const char* storage_kind(const std::string& name);

// self.mounts: warg, mado, riding from the option bits of rathena, cash from the status 613.
[[nodiscard]] Json mounts(std::uint32_t option, bool all_riding);

// skills.target from the type bits of the skill list (rathena e_skill_inf); known: the catalog's word, for a
// packet without the bits. 0 is a passive one.
[[nodiscard]] Json skill_target(std::uint32_t bits, const SkillFacts* known);

// The element a monster has now: petrified is earth, frozen water (rathena status_calc_element). -1: unknown.
[[nodiscard]] int element_now(int element, int body_state);

// Petrified, frozen, poisoned, blind and the like come as the unit's state words (rathena opt1, a number, and opt2, a
// bit each) and not as status icons: the EFST_BODYSTATE_* and EFST_HEALTHSTATE_* numbers they stand for.
[[nodiscard]] std::vector<std::uint32_t> state_statuses(std::uint32_t body_state, std::uint32_t health_state);

} // namespace client::game_api
