#pragma once

#include "windows/world_info_db.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// minimap-markers (docs/3-features/33-ui/335-minimap-markers.md): what the
// minimap marks besides the hero, how each kind looks, and which mark is
// under the mouse. No GL and no fonts here, so it is unit tested
// (ro_client/tests/minimap_marks_test.cpp).
namespace minimap_marks {

enum class Kind : std::uint8_t {
    npc,       // an NPC in sight (unit type 6 or 0xC)
    navi_npc,  // a Navi_Npc row of twRO's navigation table (map-wide, not from the server)
    warp,      // a warp portal in sight (job 45) or a Navi_Link portal (type 200)
    mini_boss, // a monster in sight with isBoss 1 (rathena BOSSTYPE_MINIBOSS, Class: Boss)
    mvp,       // a monster in sight with isBoss 2 (rathena BOSSTYPE_MVP, mode MD_MVP)
    boss_info, // ZC_BOSS_INFO: the map's boss from the Convex Mirror (SC_BOSSMAPINFO)
    compass,   // ZC_COMPASS: an NPC's viewpoint mark
    quest,     // ZC_QUEST_NOTIFY_EFFECT: a quest NPC's mark
    party,
    guild,
    store,     // the shop found by the store search
    route,     // a step of the navigation route
    goal,      // the navigation goal
};

// rathena e_mob_bosstype (src/map/mob.hpp), sent as isBoss in
// ZC_NOTIFY_STANDENTRY / NEWENTRY / MOVEENTRY (clif_set_unit_idle,
// clif_spawn_unit, clif_set_unit_walking; s_mob_db::get_bosstype in mob.cpp).
inline constexpr std::uint8_t bosstype_none = 0, bosstype_miniboss = 1, bosstype_mvp = 2;

// NPC classes that draw nothing (rathena npc.hpp JT_HIDDEN_NPC 111,
// JT_HIDDEN_WARP_NPC 139, JT_INVISIBLE 32767; 2337 from roBrowserLegacy's
// "Not visible sprite" list, world/invisible_units.hpp) and the warp portal
// (JT_WARPNPC 45, Entity.js plays EF_WARPZONE2 on it).
inline constexpr std::uint16_t job_warp = 45, job_hidden = 111, job_hidden_warp = 139, job_invisible = 32767,
                               job_not_visible = 2337;

// What a unit in sight is on the minimap: an NPC, a warp, an MVP or a
// mini-boss; nothing for players, ordinary monsters, items, hidden NPCs and
// units under hide / cloak / invisible (option 0x2 | 0x4 | 0x40, as
// online_units.cpp).
[[nodiscard]] std::optional<Kind> classify(const ro::protocol::UnitEntry& unit);

struct Look {
    ro::Rgba colour;
    int size = 3;
    bool cross = false; // roBrowserLegacy MiniMapCommon.js draws NPC marks as a cross
};
[[nodiscard]] Look look(Kind kind);

struct Spot {
    std::uint32_t x = 0, y = 0; // map cells
    Kind kind = Kind::npc;
    std::string name;
};

// The Navi_Npc rows and Navi_Link portals (type 200) of map ("prontera",
// no ".gat"), as navi_npc / warp spots named for the tooltip. A portal is
// named after the map it leads to (WorldInfoDb::map_name).
[[nodiscard]] std::vector<Spot> navi_spots(const WorldInfoDb& db, const std::string& map);

// Drops the navi spots that stand within 2 cells of a unit in sight of the
// same kind: the server's unit is the one drawn (inference: Navi_Npc cells
// and rathena's script cells can differ by a cell or two). A warp in sight
// takes the name of the Navi_Link portal it replaces ("→ map"), since
// rathena sends warps under their script names (e.g. "mazewarp5355").
void drop_seen(std::vector<Spot>& navi, std::vector<Spot>& seen);

// The name to show for ZC_BOSS_INFO's boss on map: the packet carries
// rathena's mob_db name (English, md->db->jname), so it is looked up among
// the map's Navi_Mob MVP rows (type 301): the row whose sprite name matches
// it (spaces as '_', any case), else the only MVP of the map, else the
// name as sent.
[[nodiscard]] std::string boss_name(const WorldInfoDb& db, const std::string& map, const std::string& sent);

// Where a cell lands in the minimap picture (side x side, a 1 px frame
// around it): the longer side of the map fills the square and the other is
// centred, like the shipped pictures; y counts from the south.
[[nodiscard]] std::pair<int, int> place(std::uint32_t x, std::uint32_t y, std::uint32_t map_w, std::uint32_t map_h,
                                        int side);

// The mark under (px, py) in minimap pixels: the last drawn (topmost) one
// whose square, grown to at least 7 px so small dots are easy to point at,
// holds the point. places[i] is where spot i was drawn, sizes[i] its size.
[[nodiscard]] std::optional<std::size_t> hit(const std::vector<std::pair<int, int>>& places,
                                             const std::vector<int>& sizes, int px, int py);

} // namespace minimap_marks
