#pragma once

#include "windows/world_info_db.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <functional>
#include <optional>
#include <set>
#include <string>
#include <utility>
#include <vector>

// Map-to-map route planning for the Navigation window, after roBrowserLegacy
// src/UI/Components/Navigation/MapPathFinder.js: the maps are joined by the
// Navi_Link table; type 200 links are portals, 201..205 are service NPCs
// (Kafra, airship, ...) used only when services are allowed. Routes with
// fewer map changes win; between equal hop counts a walking portal beats a
// service link, then the shorter walk wins (isBetterConnection). The walk
// inside a map is measured as a straight line between the entry point and
// the link (推論: MapPathFinder reads Navi_LinkDistance for this; the
// straight line keeps the table out of the client).
//
// gps-regions: a map can be split into areas a walk cannot join (s_atelier:
// rooms joined only by warps inside the map, rathena
// npc/re/warps/other/s_workshop.txt). The plan works on (map, area) nodes:
// a link leaves from the area of its source cell and arrives in the area of
// its arrival cell (WorldInfoDb::Link from_region / to_region), and a warp
// back into the same map joins two areas without counting as a map change.
// Area -1 is unknown and stands for the whole map (old files, maps without
// a .gat), as before. The steps still list map changes only; walk() goes
// through the warps inside a map (via_portal).
class Navigator {
public:
    struct Step {
        std::string map;        // where this step is walked
        int x = 0, y = 0;       // the portal / service NPC cell, or the goal on the last step
        std::string to_map;     // empty on the last step
        int to_x = 0, to_y = 0; // arrival cell on to_map
        int type = 0;           // Navi_Link type (0: the goal)
        std::string label;      // service NPC name (type 201..205)
        int link = -1;          // index in WorldInfoDb::links (-1 on the last step)
    };
    // gps: an extra test a link must pass to be used (kept for the
    // re-plans update() makes); empty: every walking link, and every
    // service link when services are on.
    std::function<bool(const WorldInfoDb::Link&)> allow;
    // gps-regions: the .gat of a map when the caller has it (the client: the
    // map the hero is on), so start() knows the area of the start cell and
    // of the goal cell; null or empty: unknown, the whole map.
    std::function<const ro::GatMap*(const std::string& map)> gat_of;

    // The walkable area of a cell: the smallest y * width + x of the cells
    // joined to it by 4-neighbour steps (GatMap::find_path cuts no corner,
    // so two cells have a walk between them exactly when they share it);
    // -1 for a blocked cell or one outside. tools/datagen/build_world_info.py
    // region_of computes the same number.
    [[nodiscard]] static int walk_region(const ro::GatMap& gat, ro::GridPoint cell);
    // The (map, area) nodes the plan can get to from (map, region), with
    // the links allow passes (empty: walking links, and service links when
    // services is set). ro_gps_test --reach counts these.
    using Node = std::pair<std::string, int>;
    [[nodiscard]] static std::set<Node> reachable(const WorldInfoDb& db, const std::string& map, int region,
                                                  const std::function<bool(const WorldInfoDb::Link&)>& allow,
                                                  bool services = true);

    // Plans from (map, cell) to (to_map, to_x, to_y); to_x / to_y 0 or less:
    // anywhere on that map (roBrowserLegacy "/navi map -1 -1" walks to the
    // map's entrance). Returns false when no route was found (and keeps the
    // old route).
    bool start(const WorldInfoDb& db, const std::string& map, ro::GridPoint cell, const std::string& to_map,
               int to_x, int to_y, bool services, std::string display);
    void stop();
    [[nodiscard]] bool active() const { return !steps_.empty(); }
    [[nodiscard]] const std::vector<Step>& steps() const { return steps_; }
    [[nodiscard]] const std::string& display() const { return display_; }
    [[nodiscard]] const std::string& target_map() const { return target_map_; }
    [[nodiscard]] int target_x() const { return target_x_; }
    [[nodiscard]] int target_y() const { return target_y_; }
    [[nodiscard]] bool arrived() const { return arrived_; }
    // The step being walked now (the one on the hero's map), or -1.
    [[nodiscard]] int current() const { return current_; }
    unsigned version = 0;

    // Each frame: follows map changes (re-plans from the new map when the
    // hero left the route) and notices the arrival.
    void update(const WorldInfoDb& db, const std::string& map, ro::GridPoint cell);
    // Cells from the hero to the current step's goal on this map (cached).
    // When no walk reaches it, the walk goes to the first portal of a chain
    // of portals back into the same map that does (a maze).
    const std::vector<ro::GridPoint>& walk(const ro::GatMap& gat, ro::GridPoint hero, const WorldInfoDb& db);

private:
    std::vector<Step> steps_;
    std::string display_, target_map_, map_;
    int target_x_ = 0, target_y_ = 0;
    bool services_ = false, arrived_ = false;
    int current_ = -1;
    std::vector<ro::GridPoint> walk_;
    ro::GridPoint walk_from_{~0u, ~0u}, walk_to_{~0u, ~0u};
    // Walkable regions of the map walk() last saw (label_regions).
    const ro::GatMap* regions_of_ = nullptr;
    std::string regions_map_;
    std::vector<int> regions_;
    void label_regions(const ro::GatMap& gat);
    [[nodiscard]] int region(const ro::GatMap& gat, ro::GridPoint cell) const;
    std::optional<ro::GridPoint> via_portal(const ro::GatMap& gat, const WorldInfoDb& db, ro::GridPoint hero,
                                            ro::GridPoint target);
};

// A "<NAVI>[name]<INFO>map,x,y,0,000,flag</INFO></NAVI>" link in NPC or
// quest text (roBrowserLegacy NpcBox.js / QuestHelperCommon.js processNAVITags).
struct NaviLink {
    std::string name, map;
    int x = 0, y = 0;
};

// "map" from "map.gat" / "map.rsw" / "Map".
std::string normalize_map(std::string name);
