#pragma once

// When the death menu (Esc while dead) offers 「原地復活」, which sends
// CZ_STANDING_RESURRECTION 0x0292 (rathena clif_parse_AutoRevive,
// clif.cpp:15783-15789 -> pc_revive_item, pc.cpp:10165-10195).
//
// - roBrowserLegacy src/Engine/MapEngine/Entity.js:2871-2881 haveSiegfriedItem
//   and open-midgard src/gamemode/GameMode.cpp:11730-11740
//   CanRequestStandingResurrection: dead, item 7621 in the bag, and not in a PK,
//   siege or event PvP zone (open-midgard GameModePacket.cpp:2284-2287 sets
//   those from ZC_NOTIFY_MAPPROPERTY: 1 / 5 PK, 2 event PvP, 3 siege).
// - pc_revive_item takes any item of IG_TOKEN_OF_SIEGFRIED (rathena
//   db/re/item_group_db.yml:30055-30069) or, without one, SC_LIGHT_OF_REGENE;
//   under SC_HELLPOWER it refuses. 推論: offering the button for those too
//   matches what the server accepts; the two references check 7621 only.
//   Pure logic, tested in ro_client/tests/unit_counters_test.cpp.

#include <algorithm>
#include <cstdint>

namespace standing_resurrection {

// IG_TOKEN_OF_SIEGFRIED: F_Token_Of_Siegfried 6293, E_Token_Of_Siegfried 6316,
// Token_Of_Siegfried 7621, DF_Token_Of_Siegfried 25310 (item_db_etc.yml).
inline constexpr std::uint32_t token_items[]{6293, 6316, 7621, 25310};
// rathena status.hpp efst_type, counted.
inline constexpr std::uint32_t efst_hellpower = 304;
inline constexpr std::uint32_t efst_light_of_regene = 580;

[[nodiscard]] constexpr bool token(std::uint32_t item_id) {
    return std::ranges::find(token_items, item_id) != std::end(token_items);
}

// ZC_MAPPROPERTY_R2 / ZC_NOTIFY_MAPPROPERTY property (roBrowserLegacy
// src/DB/Map/MapState.js MapProperty): FREEPVPZONE 1, EVENTPVPZONE 2,
// AGITZONE 3, PVPSERVERZONE 5.
[[nodiscard]] constexpr bool blocked_zone(std::uint16_t map_property) {
    return map_property == 1 || map_property == 2 || map_property == 3 || map_property == 5;
}

struct State {
    bool dead = false;
    bool has_token = false;      // any token() item with amount > 0
    bool light_of_regene = false; // EFST_LIGHT_OF_REGENE on the hero
    bool hell_power = false;      // EFST_HELLPOWER on the hero
    std::uint16_t map_property = 0;
};

[[nodiscard]] constexpr bool offered(const State& s) {
    if (!s.dead || s.hell_power || blocked_zone(s.map_property)) return false;
    return s.has_token || s.light_of_regene;
}

} // namespace standing_resurrection
