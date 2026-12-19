// minimap-markers (docs/3-features/33-ui/335-minimap-markers.md): the marks on the
// minimap and the name under the mouse. Which units get a mark and how they
// look is minimap_marks.hpp; this file gathers them from what the client
// knows (units in sight, server marks, party and guild positions, twRO's
// navigation table) and draws the tooltip.
#include "app/client_app.hpp"
#include "ui/minimap_marks.hpp"
#include "ui/window_stack.hpp"

#include <SDL3/SDL.h>

#include <set>
#include <exception>
#include <iostream>

namespace client {

namespace {
Minimap::Dot dot_of(const minimap_marks::Spot& spot) {
    using minimap_marks::Kind;
    const auto look = minimap_marks::look(spot.kind);
    const bool boss = spot.kind == Kind::mvp || spot.kind == Kind::mini_boss || spot.kind == Kind::boss_info;
    return {spot.x, spot.y, look.colour, look.size, spot.name, look.cross, boss};
}
} // namespace

std::vector<Minimap::Dot> ClientApp::minimap_dots() {
    using minimap_marks::Kind;
    std::vector<Minimap::Dot> dots;
    if (!online) return dots;
    const bool npcs = game_windows.settings.minimap_npcs;
    const auto unit_name = [&](std::uint32_t id) -> std::string {
        const auto& actors = online->actors();
        const auto found = actors.find(id);
        return found == actors.end() ? std::string{} : found->second.info.name;
    };

    // world_info: the navigation route on this map, under everything.
    const auto& route = game_windows.world_info.route_on_map(world.map->altitude);
    for (std::size_t i = 0; i < route.size(); i += 2) {
        const auto look = minimap_marks::look(Kind::route);
        dots.push_back({route[i].x, route[i].y, look.colour, look.size});
    }

    // Units in sight: NPCs and warps (switch "NPC"), MVPs and mini-bosses
    // from the server's isBoss (rathena clif_set_unit_idle).
    std::vector<minimap_marks::Spot> seen;
    for (const auto& [id, actor] : online->actors()) {
        if (actor.dying || actor.remove_in_ms >= 0 || actor.info.state == ro::protocol::unit_dead) continue;
        const auto kind = minimap_marks::classify(actor.info);
        if (!kind) continue;
        // Warps come under their script names (rathena npc name, e.g.
        // "mazewarp5355"); drop_seen gives them the Navi_Link destination.
        auto name = *kind == Kind::warp ? std::string("傳送點") : actor.info.name;
        seen.push_back({std::uint32_t(actor.motion.cell.x), std::uint32_t(actor.motion.cell.y), *kind, std::move(name)});
    }
    // twRO's Navi_Npc / Navi_Link rows of this map: every NPC and portal,
    // also out of sight. The server's unit replaces a row near it.
    auto navi = minimap_navi;
    minimap_marks::drop_seen(navi, seen);
    if (npcs) {
        for (const auto& spot : navi) dots.push_back(dot_of(spot));
    }
    const auto add_seen = [&](bool bosses) {
        for (const auto& spot : seen) {
            const bool boss = spot.kind == Kind::mvp || spot.kind == Kind::mini_boss;
            if (boss != bosses || (!boss && !npcs)) continue;
            dots.push_back(dot_of(spot));
        }
    };
    add_seen(false);
    // Towninfo.lub's town icons (tool dealer, Kafra, inn...), with the NPC
    // switch as MiniMapCommon.js townInfoShow; over the NPC marks so the
    // icon of a Kafra stays visible on her mark.
    if (npcs) {
        for (const auto& town : minimap_towns) {
            const auto picture = town_icon_images.find(town.type);
            if (picture == town_icon_images.end()) continue;
            Minimap::Dot dot{town.x, town.y, {}, 12, town.name};
            dot.icon = &picture->second;
            dots.push_back(std::move(dot));
        }
    }

    // Server marks: ZC_COMPASS (15 s or until the map changes), quest marks
    // (0xfe) and the Convex Mirror boss (0xff), named after their NPC.
    const double now = double(SDL_GetTicks());
    std::erase_if(online->marks, [now](const auto& entry) {
        return entry.second.until_ms > 0 && now >= entry.second.until_ms;
    });
    for (const auto& [key, mark] : online->marks) {
        if (key.second == 0xff) continue; // drawn last, over everything
        const auto look = minimap_marks::look(key.second == 0xfe ? Kind::quest : Kind::compass);
        auto name = unit_name(key.first);
        if (name.empty()) name = key.second == 0xfe ? "任務" : "NPC 標記";
        dots.push_back({mark.x, mark.y, mark.colour, look.size, std::move(name), look.cross});
    }

    // Party and guild members on this map.
    for (const auto& [id, member] : online->party.members) {
        if (id == online->self() || !member.info.online) continue;
        auto map = member.info.map;
        if (map.ends_with(".gat")) map.resize(map.size() - 4);
        if (!world.name.starts_with(map)) continue;
        if (const auto spot = online->party_spots.find(id); spot != online->party_spots.end()) {
            dots.push_back(dot_of({spot->second.first, spot->second.second, Kind::party, member.info.name}));
        }
    }
    // social: guild members on this map (Guild.js onMemberMove -> MiniMap.addGuildMark).
    for (const auto& [id, spot] : online->social.guild_spots) {
        if (id == online->self()) continue;
        std::string name;
        for (const auto& [char_id, member] : online->guild.members) {
            if (member.account_id == id) name = member.name;
        }
        if (name.empty()) name = unit_name(id);
        dots.push_back(dot_of({std::uint32_t(spot.first), std::uint32_t(spot.second), Kind::guild, std::move(name)}));
    }

    add_seen(true); // mini-bosses and MVPs over the NPCs and members
    // boss55: ro_server's map-wide bosses, out of sight (boss_radar.hpp).
    if (!online->boss_radar.marks().empty()) {
        std::set<std::uint32_t> in_sight;
        for (const auto& [id, actor] : online->actors()) in_sight.insert(id);
        const auto monster = [&](std::uint32_t cls) { return online->twro_text ? online->twro_text->monster(cls) : nullptr; };
        for (const auto& spot : online->boss_radar.spots(in_sight, monster)) dots.push_back(dot_of(spot));
    }

    if (const auto it = online->marks.find({0, 0xff}); it != online->marks.end()) {
        const auto name = minimap_marks::boss_name(game_windows.world_info.db, world.name, online->fx.boss_name());
        dots.push_back(dot_of({it->second.x, it->second.y, Kind::boss_info, name.empty() ? "MVP" : "MVP " + name}));
    }
    if (online->store_search_mark) {
        dots.push_back(dot_of({std::uint32_t((*online->store_search_mark)[0]),
                               std::uint32_t((*online->store_search_mark)[1]), Kind::store, "搜尋到的商店"}));
    }
    if (const auto goal = game_windows.world_info.route_goal()) {
        dots.push_back(dot_of({goal->x, goal->y, Kind::goal, "導航目的地"}));
    }
    return dots;
}

void ClientApp::set_minimap_navi() {
    const auto& db = game_windows.world_info.db;
    // The server's NPC scripts (map_npcs.tsv, user decision 2026-12-19);
    // without that file twRO's Navi_Npc / Navi_Link rows as before.
    if (map_npcs.empty()) {
        minimap_navi = minimap_marks::navi_spots(db, world.name);
    } else {
        minimap_navi = minimap_npcs::list_spots(map_npcs, db, online ? online->twro_text : nullptr, world.name);
    }
    minimap_towns = minimap_npcs::town_icons(db, world.name);
    if (!town_icons_loaded) {
        town_icons_loaded = true;
        // MiniMapCommon.js init: DB.INTERFACE_PATH + "information/<name>.bmp".
        for (int type = 0; minimap_npcs::town_icon_file(type); ++type) {
            const auto path = std::string("data/texture/\uc720\uc800\uc778\ud130\ud398\uc774\uc2a4/information/") +
                              minimap_npcs::town_icon_file(type) + ".bmp";
            const auto bytes = files.read(path);
            if (!bytes) continue;
            try {
                town_icon_images[type] = ro::read_bmp(*bytes, ro::BmpTransparency::magenta_key);
            } catch (const std::exception& error) {
                std::cerr << "minimap " << path << ": " << error.what() << '\n';
            }
        }
    }
}

void ClientApp::draw_minimap_tip() {
    // Only when no window covers the minimap there (it is under every window).
    if (!online || !text || !minimap.visible || top_window_at(mouse_x, mouse_y)) return;
    const float left = float(width - minimap.width() - 8), top = 8;
    const auto name = minimap.name_at(mouse_x - left, mouse_y - top);
    if (!name) return;
    ui_stack::recorder().tag(ui_stack::over); // over every window, as the hotbar tooltip
    const auto box = ui::tooltip(*text, {*name});
    // Left of the mouse: the minimap sits at the right edge of the screen.
    float x = mouse_x - 14 - float(box.image.width), y = mouse_y + 14;
    if (x < 0) x = std::min(mouse_x + 14, std::max(0.f, float(width) - float(box.image.width)));
    if (y + float(box.image.height) > float(height)) y = std::max(0.f, float(height) - float(box.image.height));
    world.renderer->draw_overlay(box, x, y, width, height);
}

} // namespace client
