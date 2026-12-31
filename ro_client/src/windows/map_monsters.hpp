#pragma once

#include "windows/mob_drops.hpp"
#include "windows/world_info_db.hpp"

#include <cstdint>
#include <string>
#include <vector>

// The monsters of one map for the world map's hover card and tile colours
// (docs/3-features/33-ui/336-world-map-monsters.md), from twRO's Navi_Mob
// (WorldInfoDb::mobs). No GL here, so it is unit tested
// (ro_client/tests/map_monsters_test.cpp).
//
// Navi_Mob rows hold no positions, one row per spawn line; the same monster
// can have several rows on a map. Rows are grouped by monster class and name
// like roBrowserLegacy DB/Map/NavigationSystem.js getNavigationMapMonsters
// (the biggest amount of the rows is kept there; here the amounts are added,
// because each row is a separate rathena spawn line, rathena
// src/map/navi.cpp write_spawn: one row per map_data::moblist entry).
namespace map_monsters {

struct Monster {
    std::string name;
    std::uint32_t mob_class = 0;
    int level = 0, amount = 0;
    bool mvp = false;   // Navi_Mob type 301: the monster gives MVP exp (navi.cpp write_spawn: mexp ? 301 : 300)
    bool plant = false; // a herb or mushroom (classes 1078..1085), not counted for the level
    int respawn_ms = -1; // from the server's spawn lines; -1 not known
};

struct Summary {
    std::vector<Monster> monsters; // by level, then name
    // Over the counted monsters (not MVP, not a herb, level > 0); 0 when none.
    int min_level = 0, max_level = 0;
    // The amount-weighted median level of the counted monsters ("typical").
    int typical_level = 0;
    // Suggested base level range (inference, see suggest()); 0 when none.
    int suggest_from = 0, suggest_to = 0;
    int counted = 0; // how many monsters (by amount) the levels are from
    bool served = false; // the list is the server's own (MobDropDb::spawns), not Navi_Mob's
    [[nodiscard]] bool has_levels() const { return typical_level > 0; }
};

// Herbs and mushrooms (rathena db/re/mob_db.yml 1078 RED_PLANT .. 1085
// RED_MUSHROOM): level 1 on maps of every level, so they are listed but
// left out of the level range.
[[nodiscard]] bool is_plant(std::uint32_t mob_class);

// The suggested range for a typical monster level (inference, this
// project's own rule): rathena renewal's exp table (db/re/level_penalty.yml,
// Difference = monster level - player level) gives 100% or more from -5 to
// +15 and the most (140%) at +10, so a player from 10 below the typical
// monster level to 5 above it gets full or bonus exp without fighting
// monsters far above their level. Clamped to 1..max_level.
struct Range {
    int from = 0, to = 0;
};
[[nodiscard]] Range suggest(int typical_level, int max_level = 275);

// The monsters of map (normalized name, no ".gat"): what the server's scripts
// put there when drops has a line for the map, with Navi_Mob's names where it
// knows the monster; else everything Navi_Mob has. The two tables agree on
// 298 of the 363 maps both have (336-world-map-monsters.md section 7).
[[nodiscard]] Summary summarize(const WorldInfoDb& db, const std::string& map, const MobDropDb* drops = nullptr);

// How the hero's base level fits the suggested range: -1 below it (the map is
// hard), 0 inside, 1 above it (easy). 0 also when either is unknown.
[[nodiscard]] int fit(const Summary& s, int hero_level);

} // namespace map_monsters
