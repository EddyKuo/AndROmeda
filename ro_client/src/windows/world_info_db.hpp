#pragma once

#include <cstdint>
#include <filesystem>
#include <map>
#include <string>
#include <vector>

// The client tables behind the world map, navigation, achievement, attendance
// and reputation windows, as tools/datagen/build_world_info.py writes them
// (world_info.tsv next to appearance_db.json). roBrowserLegacy loads the same
// tables in src/DB/Bootstrap/DBLoadPlan.js: src/DB/Map/WorldMap.js,
// navigation/navi_*.lub, System/achievement_list.lub,
// System/CheckAttendance.lub and data/contentdata/repute/*.bson.
class WorldInfoDb {
public:
    // One map rectangle on a world map picture (roBrowserLegacy
    // DB/Map/WorldMap.js; picture coordinates of a 1280 x 1024 image).
    struct Section {
        std::string map, name;
        int left = 0, top = 0, width = 0, height = 0;
        double ep_from = 0, ep_to = 99;
        int type = 0, index = 0;
    };
    struct WorldMap {
        std::string picture, name; // under data/texture/유저인터페이스/
        double ep_from = 0, ep_to = 99;
        std::vector<Section> sections;
    };
    // Navi_Map: a map's display name and size.
    struct NaviMap {
        std::string display;
        int type = 0, width = 0, height = 0;
    };
    // Navi_Link: a portal (type 200) or a service NPC (201..205) from one
    // map cell to another map (roBrowserLegacy DB/Map/NavigationEra.js
    // "Navi_Link schema").
    struct Link {
        std::string map, label, display, to_map;
        std::uint32_t id = 0;
        int type = 0, sprite = 0, x = 0, y = 0, to_x = 0, to_y = 0;
        // gps-regions: the walkable area of the source cell on map and of the
        // arrival cell on to_map (Navigator::walk_region, written by
        // build_world_info.py link_region_rows from the .gat); -1 unknown
        // (no .gat, no walkable cell within 3, or a file without the fields).
        int from_region = -1, to_region = -1;
    };
    // Navi_Npc: a named NPC position.
    struct Npc {
        std::string map, name, label;
        std::uint32_t id = 0;
        int type = 0, sprite = 0, x = 0, y = 0;
    };
    // Navi_Mob: a monster spawn on a map (no position). Row layout as rathena
    // src/map/navi.cpp write_spawn writes it: map, id, type (300, or 301 for
    // an MVP), amount << 16 | class, name, sprite, level, element / size /
    // race. Before 2026-12-11 the 4th and 8th fields were swapped here, so
    // amount() read the element code.
    struct Mob {
        std::string map, name, sprite;
        std::uint32_t id = 0, amount_class = 0, info = 0;
        int type = 0, level = 0;
        // DB/Map/NavigationSystem.js getNavigationMobAmount / decodeNavigationMobClass.
        [[nodiscard]] int amount() const { return amount_class > 0xffff ? int(amount_class >> 16) : 1; }
        [[nodiscard]] std::uint32_t mob_class() const { return amount_class > 0xffff ? amount_class & 0xffff : amount_class; }
        [[nodiscard]] int race() const { return int(info & 0xff); }
    };
    // minimap-markers: a town icon of System/Towninfo.lub (mapNPCInfoTable:
    // name, X, Y, TYPE; roBrowserLegacy DB/Map/MapLoaders.js loadTownInfoFile).
    struct Town {
        std::string map, name;
        int type = 0, x = 0, y = 0;
    };
    struct Achievement {
        std::uint32_t id = 0;
        int major = 0, minor = 0, score = 0;
        std::string title, summary, details;
        std::uint32_t reward_item = 0, reward_buff = 0, reward_title = 0;
        struct Objective {
            int count = 0;
            std::string text;
        };
        std::vector<Objective> objectives;
    };
    struct AttendanceReward {
        int day = 0;
        std::uint32_t item = 0;
        int amount = 0;
    };
    struct ReputeGroup {
        int order = 0;
        std::string id, name;
        std::vector<int> repute_ids;
    };
    struct ReputeInfo {
        std::string name, visibility; // VISIBLE_TRUE / VISIBLE_EXIST / VISIBLE_FALSE
        int max_negative = 0, max_positive = 0;
    };

    // Returns how many lines were read (0 when the file is missing).
    std::size_t load(const std::filesystem::path& file);
    [[nodiscard]] bool loaded() const { return lines_ > 0; }

    std::vector<WorldMap> world_maps;
    std::map<std::string, NaviMap> maps;
    std::vector<Link> links;
    std::multimap<std::string, std::size_t> links_by_map; // map -> index in links
    std::vector<Npc> npcs;
    std::vector<Mob> mobs;
    std::vector<Town> towns; // minimap-markers
    std::map<std::uint32_t, Achievement> achievements;
    int attendance_start = 0, attendance_end = 0; // yyyymmdd
    std::vector<AttendanceReward> attendance;
    std::vector<ReputeGroup> repute_groups;
    std::map<int, ReputeInfo> repute_info;

    // Navi_Map display name, else the map name.
    [[nodiscard]] std::string map_name(const std::string& map) const;

private:
    std::size_t lines_ = 0;
};
