#include "windows/world_map_window.hpp"

#include "windows/world_info_ui.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;

namespace {

// WorldMap.js C_BASEWIDTH / C_BASEHEIGHT: the rectangles are in a 1280 x 1024
// picture; this window shows it at 760 x 608 (the same 5:4 aspect).
constexpr int base_w = 1280, base_h = 1024, view_w = 760, view_h = 608;
constexpr int view_x = pad, view_y = title_h + 32;
constexpr int window_w = view_w + 2 * pad, window_h = view_y + view_h + pad;

const std::string interface_path = "data/texture/유저인터페이스/";

int sx(int v) { return v * view_w / base_w; }
int sy(int v) { return v * view_h / base_h; }

std::string lower(std::string s) {
    for (auto& c : s) c = char(std::tolower(static_cast<unsigned char>(c)));
    return s;
}

} // namespace

void WorldMapWindow::hover(float x, float y) {
    if (!panel.place.visible) return;
    mouse_x_ = x - panel.place.x, mouse_y_ = y - panel.place.y;
    int found = -1;
    if (const auto hot = panel.hot_at(x, y); hot && hot->action == section) found = hot->arg;
    if (found != hover_) {
        hover_ = found;
        ++state_;
    }
}

std::optional<std::string> WorldMapWindow::on_hot(const ui::Hot& hot, const WorldInfoDb& db) {
    switch (hot.action) {
    case pick:
        world_ = hot.arg;
        hover_ = -1;
        ++state_;
        return std::nullopt;
    case monsters:
        // WorldMap.js onShowLVL: the monster list in the hover card.
        monsters_ = !monsters_;
        ++state_;
        return std::nullopt;
    case teleport:
        teleport_ = !teleport_;
        ++state_;
        return std::nullopt;
    case section:
        if (world_ < int(db.world_maps.size()) && hot.arg >= 0 &&
            hot.arg < int(db.world_maps[std::size_t(world_)].sections.size())) {
            return normalize_map(db.world_maps[std::size_t(world_)].sections[std::size_t(hot.arg)].map);
        }
        return std::nullopt;
    default: return std::nullopt;
    }
}

void WorldMapWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db, const std::string& hero_map,
                             const Navigator& navi) {
    const std::string here = normalize_map(hero_map);
    if (drawn_ == state_ && panel.width() && drawn_map_ == here && drawn_route_ == navi.version) return;
    drawn_ = state_, drawn_map_ = here, drawn_route_ = navi.version;

    auto& out = panel.begin(ctx.text, window_w, window_h, "世界地圖", "Alt+0");
    // The world maps of this episode (WorldMap.js setMapList).
    std::vector<int> worlds;
    for (std::size_t i = 0; i < db.world_maps.size(); ++i) {
        const auto& w = db.world_maps[i];
        if (episode >= w.ep_from && episode < w.ep_to) worlds.push_back(int(i));
    }
    if (worlds.empty()) {
        panel.label(ctx.text, pad, view_y, "沒有 world_info.tsv（tools/datagen/build_world_info.py）", warn);
        return;
    }
    if (std::ranges::find(worlds, world_) == worlds.end()) world_ = worlds.front();
    static const std::map<std::string, std::string> names{{"worldmap.jpg", "米德加爾特"},
                                                          {"worldmap_localizing1.bmp", "東方王國"},
                                                          {"worldmap_localizing2.bmp", "南方地區"},
                                                          {"worldmap_dimension.bmp", "異世界"}};
    int bx = pad;
    for (const int i : worlds) {
        const auto& w = db.world_maps[std::size_t(i)];
        const auto name = names.contains(w.picture) ? names.at(w.picture) : w.name;
        panel.button(ctx.text, bx, title_h + 5, 118, 22, name, pick, i, true, i == world_);
        bx += 122;
    }
    panel.button(ctx.text, window_w - pad - 80 - 4 - 96, title_h + 5, 96, 22, teleport_ ? "點擊：傳送" : "點擊：導航",
                 teleport, 0, true, teleport_);
    panel.button(ctx.text, window_w - pad - 80, title_h + 5, 80, 22, monsters_ ? "魔物：開" : "魔物：關", monsters, 0,
                 true, monsters_);

    const auto& world = db.world_maps[std::size_t(world_)];
    auto picture = pictures_.find(world.picture);
    if (picture == pictures_.end()) {
        ro::TextureImage image;
        if (ctx.read_file) {
            if (const auto bytes = ctx.read_file(interface_path + world.picture)) image = wi::decode_picture(*bytes);
        }
        picture = pictures_.emplace(world.picture, std::move(image)).first;
    }
    fill(out, view_x, view_y, view_w, view_h, field_bg);
    if (picture->second.width) {
        wi::blit_scaled(out, picture->second, view_x, view_y, view_w, view_h);
    } else {
        panel.label(ctx.text, view_x + 8, view_y + 8, "找不到地圖圖片 " + world.picture, warn);
    }

    // Maps on the navigation route.
    std::vector<std::string> route;
    for (const auto& step : navi.steps()) route.push_back(step.map);

    const WorldInfoDb::Section* hovered = nullptr;
    for (std::size_t i = 0; i < world.sections.size(); ++i) {
        const auto& s = world.sections[i];
        if (!shown(s)) continue;
        const int x = view_x + sx(s.left), y = view_y + sy(s.top), w = std::max(2, sx(s.width)),
                  h = std::max(2, sy(s.height));
        const std::string map = normalize_map(s.map);
        const bool is_here = map == here, on_route = std::ranges::find(route, map) != route.end();
        const bool is_target = !navi.target_map().empty() && map == navi.target_map();
        if (is_here) wi::tint(out, x, y, w, h, {255, 214, 90, 110});
        else if (is_target) wi::tint(out, x, y, w, h, {255, 120, 120, 100});
        else if (on_route) wi::tint(out, x, y, w, h, {120, 230, 140, 90});
        if (int(i) == hover_) {
            wi::tint(out, x, y, w, h, {255, 255, 255, 70});
            frame(out, x, y, w, h, white);
            hovered = &s;
        } else {
            wi::tint(out, x, y, w, 1, {255, 255, 255, 60});
            wi::tint(out, x, y + h - 1, w, 1, {255, 255, 255, 60});
            wi::tint(out, x, y, 1, h, {255, 255, 255, 60});
            wi::tint(out, x + w - 1, y, 1, h, {255, 255, 255, 60});
        }
        if (is_here) frame(out, x, y, w, h, gold);
        panel.area(x, y, w, h, section, int(i));
    }

    // The hover card: Navi_Map name, map ID and (WorldMap.showLVLMode) the
    // monsters of that map from Navi_Mob (DB.getNavigationMapMonsters).
    if (hovered) {
        std::vector<std::string> lines{db.map_name(normalize_map(hovered->map)), hovered->map};
        if (normalize_map(hovered->map) == here) lines.push_back("（目前所在）");
        if (monsters_) {
            std::vector<const WorldInfoDb::Mob*> mobs;
            for (const auto& m : db.mobs) {
                if (m.map == normalize_map(hovered->map)) mobs.push_back(&m);
            }
            std::ranges::sort(mobs, [](const auto* a, const auto* b) { return a->level < b->level; });
            for (std::size_t i = 0; i < mobs.size() && i < 8; ++i) {
                lines.push_back("Lv" + std::to_string(mobs[i]->level) + " " + mobs[i]->name + " ×" +
                                std::to_string(mobs[i]->amount()));
            }
            if (mobs.empty()) lines.push_back("沒有魔物資料");
        }
        lines.push_back(teleport_ ? "點一下傳送過去（@warp，需要 GM 權限）" : "點一下開始導航");
        const auto card = tooltip(ctx.text, lines);
        int tx = view_x + sx(hovered->left + hovered->width) + 8, ty = view_y + sy(hovered->top);
        if (tx + int(card.image.width) > window_w - 4) tx = view_x + sx(hovered->left) - int(card.image.width) - 8;
        ty = std::clamp(ty, view_y, window_h - int(card.image.height) - 4);
        blit(out, card.image, std::max(4, tx), ty);
    }
}

// --- Navigation --------------------------------------------------------------

namespace {
constexpr int nav_w = 380, list_rows = 8, row_h = 20;
} // namespace

void NavigationWindow::type(const std::string& utf8) {
    if (query_.size() < 60) query_ += utf8;
    ++state_;
}

void NavigationWindow::backspace() {
    if (query_.empty()) return;
    std::size_t cut = query_.size() - 1;
    while (cut > 0 && (static_cast<unsigned char>(query_[cut]) & 0xc0) == 0x80) --cut;
    query_.resize(cut);
    ++state_;
}

void NavigationWindow::submit(const WorldInfoDb& db) {
    typing_ = false;
    run_search(db);
}

void NavigationWindow::add_links(const std::vector<NaviLink>& links) {
    for (const auto& l : links) {
        std::erase_if(links_, [&](const NaviLink& o) { return o.map == l.map && o.x == l.x && o.y == l.y; });
        links_.insert(links_.begin(), l);
    }
    if (links_.size() > 4) links_.resize(4);
    ++state_;
}

void NavigationWindow::set_query(std::string text, const WorldInfoDb& db) {
    query_ = std::move(text);
    run_search(db);
}

void NavigationWindow::scroll(int rows) {
    scroll_ = std::clamp(scroll_ + rows, 0, std::max(0, int(results_.size()) - list_rows));
    ++state_;
}

// NavigationSystem.js searchNavigation: maps by ID or display name, NPCs and
// monsters by name (case-insensitive substring).
void NavigationWindow::run_search(const WorldInfoDb& db) {
    results_.clear();
    selected_ = -1, scroll_ = 0;
    ++state_;
    const auto q = lower(query_);
    if (q.empty()) return;
    constexpr std::size_t limit = 300;
    for (const auto& [map, info] : db.maps) {
        if (results_.size() >= limit) break;
        if (lower(map).find(q) != std::string::npos || lower(info.display).find(q) != std::string::npos) {
            results_.push_back({0, map, info.display.empty() ? map : info.display, map, 0, 0});
        }
    }
    for (const auto& n : db.npcs) {
        if (results_.size() >= limit) break;
        if (lower(n.name).find(q) != std::string::npos) {
            results_.push_back({1, n.map, n.name, db.map_name(n.map), n.x, n.y});
        }
    }
    std::map<std::string, bool> seen; // one row per monster and map
    for (const auto& m : db.mobs) {
        if (results_.size() >= limit) break;
        if (lower(m.name).find(q) == std::string::npos) continue;
        if (!seen.emplace(m.map + "\t" + m.name, true).second) continue;
        results_.push_back({2, m.map, m.name, db.map_name(m.map) + " Lv" + std::to_string(m.level), 0, 0});
    }
}

std::optional<NavigationWindow::Target> NavigationWindow::on_hot(const ui::Hot& hot, const WorldInfoDb& db) {
    switch (hot.action) {
    case search_field:
        typing_ = true;
        ++state_;
        break;
    case search: submit(db); break;
    case kind:
        kind_ = hot.arg;
        scroll_ = 0;
        ++state_;
        break;
    case scroll_up: scroll(-list_rows); break;
    case scroll_down: scroll(list_rows); break;
    case services:
        use_services = !use_services;
        ++state_;
        break;
    case stop: return Target{};
    case link:
        if (hot.arg >= 0 && hot.arg < int(links_.size())) {
            const auto& l = links_[std::size_t(hot.arg)];
            return Target{l.map, l.name, l.x, l.y};
        }
        break;
    case result: {
        if (hot.arg < 0 || hot.arg >= int(results_.size())) break;
        selected_ = hot.arg;
        ++state_;
        const auto& r = results_[std::size_t(hot.arg)];
        // Navigation.js navigateToSearchResult: NPCs with their cell, maps
        // and monsters as a map only.
        return Target{r.map, r.kind == 1 ? r.name + "（" + r.extra + "）" : r.name, r.x, r.y};
    }
    default: break;
    }
    return std::nullopt;
}

void NavigationWindow::refresh(const WindowContext& ctx, const WorldInfoDb& db, const Navigator& navi) {
    if (drawn_ == state_ && panel.width() && drawn_route_ == navi.version) return;
    drawn_ = state_, drawn_route_ = navi.version;
    std::vector<int> shown;
    for (std::size_t i = 0; i < results_.size(); ++i) {
        if (kind_ < 0 || results_[i].kind == kind_) shown.push_back(int(i));
    }
    scroll_ = std::clamp(scroll_, 0, std::max(0, int(shown.size()) - list_rows));

    const int list_top = title_h + 62, links_top = list_top + list_rows * row_h + 8;
    const int route_top = links_top + (links_.empty() ? 2 : 20 + int(links_.size()) * 24);
    const int steps = std::min<int>(int(navi.steps().size()), 7);
    const int h = route_top + 44 + std::max(1, steps) * 18 + 34;
    auto& out = panel.begin(ctx.text, nav_w, h, "導航", "/navi");
    int y = title_h + 6;
    panel.field(ctx.text, pad, y, nav_w - 2 * pad - 64, query_, typing_, search_field);
    panel.button(ctx.text, nav_w - pad - 58, y, 58, 20, "搜尋", search);
    y += 26;
    static const char* kinds[]{"全部", "地圖", "NPC", "魔物"};
    for (int k = -1; k < 3; ++k) {
        panel.button(ctx.text, pad + (k + 1) * 58, y, 54, 22, kinds[k + 1], kind, k, true, k == kind_);
    }
    panel.button(ctx.text, nav_w - pad - 120, y, 120, 22, use_services ? "傳送服務：使用" : "傳送服務：不用", services,
                 0, true, use_services);

    fill(out, pad - 2, list_top - 2, nav_w - 2 * pad + 4, list_rows * row_h + 4, slot_bg);
    if (shown.empty()) {
        panel.label(ctx.text, pad + 4, list_top + 4,
                    query_.empty() ? "輸入地圖、NPC 或魔物名稱後按「搜尋」" : "找不到符合的結果", dim);
    }
    static const char* tags[]{"地圖", "NPC", "魔物"};
    for (int i = 0; i < list_rows && scroll_ + i < int(shown.size()); ++i) {
        const int index = shown[std::size_t(scroll_ + i)];
        const auto& r = results_[std::size_t(index)];
        const int ry = list_top + i * row_h;
        if (index == selected_) fill(out, pad, ry + 1, nav_w - 2 * pad, row_h - 2, row_on);
        panel.area(pad, ry, nav_w - 2 * pad - 26, row_h, result, index);
        panel.label(ctx.text, pad + 4, ry + 3, tags[r.kind], r.kind == 0 ? gold : r.kind == 1 ? good : warn, 12);
        panel.label(ctx.text, pad + 40, ry + 3, r.name, white, 12);
        panel.label_right(ctx.text, nav_w - pad - 30, ry + 3, r.extra, dim, 12);
    }
    if (int(shown.size()) > list_rows) {
        panel.button(ctx.text, nav_w - pad - 22, list_top + 2, 20, 20, "▲", scroll_up, 0, scroll_ > 0);
        panel.button(ctx.text, nav_w - pad - 22, list_top + list_rows * row_h - 22, 20, 20, "▼", scroll_down, 0,
                     scroll_ + list_rows < int(shown.size()));
    }

    // <NAVI> links from NPC dialogs (NpcBox.js: a click navigates there).
    if (!links_.empty()) {
        panel.label(ctx.text, pad, links_top, "NPC 提到的地點", gold, 12);
        for (std::size_t i = 0; i < links_.size(); ++i) {
            const auto& l = links_[i];
            panel.button(ctx.text, pad, links_top + 18 + int(i) * 24, nav_w - 2 * pad, 22,
                         l.name + "（" + db.map_name(l.map) + " " + std::to_string(l.x) + "," + std::to_string(l.y) + "）",
                         link, int(i));
        }
    }
    // The route (Navigation.js updateTargetText / the step list).
    y = route_top;
    if (!navi.active()) {
        panel.label(ctx.text, pad, y, "沒有進行中的導航", dim);
        return;
    }
    panel.label(ctx.text, pad, y, "目的地：" + navi.display(), white);
    y += 18;
    panel.label(ctx.text, pad, y,
                navi.arrived() ? "已抵達目的地"
                : navi.current() < 0
                    ? "找不到從目前位置出發的路線"
                    : "第 " + std::to_string(navi.current() + 1) + " / " + std::to_string(navi.steps().size()) + " 段",
                navi.arrived() ? good : dim);
    y += 22;
    for (int i = 0; i < steps; ++i) {
        const auto& s = navi.steps()[std::size_t(i)];
        std::string line = db.map_name(s.map) + " (" + std::to_string(s.x) + "," + std::to_string(s.y) + ")";
        if (!s.to_map.empty()) {
            line += s.type == 200 ? " → " : " ⇒ ";
            if (!s.label.empty()) line += "[" + s.label + "] ";
            line += db.map_name(s.to_map);
        } else {
            line += " 目的地";
        }
        const bool now = i == navi.current();
        if (now) fill(out, pad, y, nav_w - 2 * pad, 18, row_on);
        panel.label(ctx.text, pad + 4, y + 2, std::to_string(i + 1) + ". " + line, now ? white : dim, 12);
        y += 18;
    }
    panel.button(ctx.text, nav_w - pad - 90, h - 30, 90, 22, "停止導航", stop);
}
