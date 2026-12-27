#pragma once

#include "ui/minimap_marks.hpp"

#include <cstddef>
#include <cstdint>
#include <filesystem>
#include <map>
#include <string>
#include <string_view>
#include <vector>

class TwroText;
class WorldInfoDb;

// minimap-markers (docs/3-features/33-ui/335-minimap-markers.md, user decision
// 2026-12-19): every NPC and warp the server loads, per map, from
// map_npcs.tsv beside appearance_db.json (tools/datagen/build_map_npcs.py
// reads the NPC scripts of rathena npc/re/scripts_main.conf and ro_server's
// import confs). Rows:
//   npc  <map> <x> <y> <class> <name>
//   warp <map> <x> <y> <to map> <to x> <to y> <name> [<rx> <ry>]   (to map empty: unknown)
//   boss <map> <class> <mob_db name>                   (boss_monster spawns)
class MapNpcs {
public:
    struct Npc {
        std::uint32_t x = 0, y = 0;
        int job = 0;
        std::string name; // as the server sends it ("Kafra Employee#prt1")
    };
    struct Warp {
        std::uint32_t x = 0, y = 0;
        std::string to_map;
        int to_x = 0, to_y = 0;
        std::string name;
        int rx = 2, ry = 2; // how far round it takes one away; 2: what most have, for a table without them
    };
    struct Boss {
        std::uint32_t job = 0;
        std::string name; // mob_db JapaneseName / Name, what ZC_BOSS_INFO carries
    };
    struct Map {
        std::vector<Npc> npcs;
        std::vector<Warp> warps;
        std::vector<Boss> bosses;
    };

    // Returns how many rows were read (0 when the file is missing).
    std::size_t load(const std::filesystem::path& file);
    // One row; false when it is none of the three.
    bool add_row(std::string_view line);
    [[nodiscard]] bool empty() const { return rows_ == 0; }
    [[nodiscard]] std::size_t size() const { return rows_; }
    // The rows of map ("prontera"; ".gat" / ".rsw" dropped); null when none.
    [[nodiscard]] const Map* map(const std::string& name) const;

private:
    std::map<std::string, Map, std::less<>> maps_;
    std::size_t rows_ = 0;
};

namespace minimap_npcs {

// The listed NPCs and warps of map as minimap spots (Kind::navi_npc,
// Kind::warp). An NPC is named as the client names it in sight
// (twro->npc for its map, cell and name; else the part before '#'). A warp is
// named after the map it leads to ("→ " + WorldInfoDb::map_name); a warp the
// scripts give no destination (an OnTouch script without a plain warp call)
// takes the one of a twRO Navi_Link portal (type 200) within 2 cells, else is
// called "傳送點".
[[nodiscard]] std::vector<minimap_marks::Spot> list_spots(const MapNpcs& npcs, const WorldInfoDb& db,
                                                          const TwroText* twro, const std::string& map);

// The Convex Mirror boss of map for the chat line (ZC_BOSS_INFO carries
// rathena's md->db->jname, clif_bossmapinfo): the boss_monster row of the
// map with that name (any case), else the only boss class of the map; its
// twRO mob name (twro_text.tsv "mob" rows, by class); else the name as sent.
[[nodiscard]] std::string boss_display(const MapNpcs& npcs, const TwroText* twro, const std::string& map,
                                       const std::string& sent);

// System/Towninfo.lub's icons for map (world_info.tsv "town" rows).
struct TownIcon {
    std::uint32_t x = 0, y = 0;
    int type = 0;
    std::string name;
};
[[nodiscard]] std::vector<TownIcon> town_icons(const WorldInfoDb& db, const std::string& map);

// The picture of a town icon type under data/texture/유저인터페이스/information/
// (without ".bmp"); null for an unknown type. roBrowserLegacy
// MiniMapCommon.js init and _render: 0 store, 1 weaponshop, 2 armorshops,
// 3 smithy, 4 guide, 5 inn, 6 kafra. twRO's Towninfo.lub also has type 7
// (造型店, the stylist); style.bmp is the GRF's picture of that name
// (inference: roBrowserLegacy has no type 7).
[[nodiscard]] const char* town_icon_file(int type);

} // namespace minimap_npcs
