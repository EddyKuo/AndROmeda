#pragma once

#include "windows/map_monsters.hpp"
#include "windows/mob_drops.hpp"
#include "windows/navigation.hpp"
#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"
#include "windows/world_info_db.hpp"

#include <map>
#include <optional>
#include <string>
#include <utility>
#include <vector>

// The world map (Alt+0), after roBrowserLegacy
// src/UI/Components/WorldMap/WorldMap.js: one of the world map pictures
// (data/texture/유저인터페이스/worldmap.jpg, worldmap_localizing1/2.bmp,
// worldmap_dimension.bmp) with the map rectangles of DB/Map/WorldMap.js,
// kept at the official 5:4 aspect; the hero's map is marked, hovering a
// rectangle shows its name and the Navi_Mob monsters there with a suggested
// level (map_monsters.hpp; "魔物" on colours and labels every map by it),
// a click starts navigation to that map (onWorldMapSectionClick). Maps on the
// navigation route are marked too. The look is this project's own.
class WorldMapWindow {
public:
    enum Action { pick = 1, section, monsters, teleport, drops, unmark };
    ui::Panel panel;
    WorldMapWindow() { panel.place = {false, 20, 40}; }

    void refresh(const WindowContext& ctx, const WorldInfoDb& db, const std::string& hero_map, const Navigator& navi,
                 const MobDropDb& drop_db);
    // Colours the maps where an item drops, with its best rate (0: none).
    void mark(std::uint32_t item) {
        if (std::exchange(marked_, item) != item) ++state_;
    }
    [[nodiscard]] std::uint32_t marked() const { return marked_; }
    // The map rectangle under a screen point (a right click opens its drops).
    [[nodiscard]] std::optional<std::string> map_at(float x, float y, const WorldInfoDb& db) const;
    // A click on a map rectangle returns that map.
    std::optional<std::string> on_hot(const ui::Hot& hot, const WorldInfoDb& db);
    // "點擊：傳送": a click on a map warps there (@warp, GM only) instead of
    // starting navigation (this project's own; roBrowserLegacy WorldMap.js
    // only navigates).
    [[nodiscard]] bool teleport_mode() const { return teleport_; }
    // Mouse over the window (screen coordinates), for the hover tooltip.
    void hover(float x, float y);
    void dirty() { drawn_ = ~0u; }

    // roBrowserLegacy WorldMap.onAppend: Configs worldMapSettings.episode, default 98.
    double episode = 98;

private:
    [[nodiscard]] bool shown(const WorldInfoDb::Section& s) const { return episode >= s.ep_from && episode < s.ep_to; }
    int world_ = 0;
    bool monsters_ = false, teleport_ = false;
    std::uint32_t marked_ = 0;
    int hover_ = -1; // section index in the current world map
    float mouse_x_ = -1, mouse_y_ = -1;
    std::map<std::string, ro::TextureImage> pictures_;
    unsigned drawn_ = ~0u, state_ = 0;
    std::string drawn_map_;
    unsigned drawn_route_ = ~0u;
    int drawn_level_ = -1;
    // world-map-monsters: map_monsters::summarize per map, built on first use.
    std::map<std::string, map_monsters::Summary> summaries_;
    const WorldInfoDb* summaries_db_ = nullptr;
};

// Navigation (/navi), after roBrowserLegacy
// src/UI/Components/Navigation/Navigation.js: a search over map, NPC and
// monster names of the navi_*.lub tables (NavigationSystem.js), a result
// list, the "use services" switch (MapPathFinder.js link types 201..205)
// and the planned route, step by step. The route is drawn on the minimap
// (world_info_windows.cpp); the look is this project's own.
class NavigationWindow {
public:
    enum Action { search_field = 1, search, kind, result, scroll_up, scroll_down, services, stop, link };
    ui::Panel panel;
    NavigationWindow() { panel.place = {false, 340, 90}; }

    void refresh(const WindowContext& ctx, const WorldInfoDb& db, const Navigator& navi);
    struct Target {
        std::string map, display;
        int x = 0, y = 0;
    };
    // A picked result or "go" returns where to navigate; stop returns a
    // target with an empty map.
    std::optional<Target> on_hot(const ui::Hot& hot, const WorldInfoDb& db);
    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void submit(const WorldInfoDb& db);
    void stop_typing() { typing_ = false, ++state_; }
    void scroll(int rows);
    void set_query(std::string text, const WorldInfoDb& db);
    void dirty() { drawn_ = ~0u; }
    bool use_services = false;
    // Places named in NPC dialogs (<NAVI> links), newest first, as buttons.
    void add_links(const std::vector<NaviLink>& links);

private:
    struct Result {
        int kind = 0; // 0 map, 1 npc, 2 monster
        std::string map, name, extra;
        int x = 0, y = 0;
    };
    void run_search(const WorldInfoDb& db);
    std::string query_;
    bool typing_ = false;
    int kind_ = -1; // filter: -1 all
    std::vector<Result> results_;
    std::vector<NaviLink> links_;
    int selected_ = -1, scroll_ = 0;
    unsigned drawn_ = ~0u, state_ = 0, drawn_route_ = ~0u;
};
