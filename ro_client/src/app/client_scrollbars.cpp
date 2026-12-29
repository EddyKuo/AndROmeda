// scrollbar-drag (docs/3-features/33-ui/334-scrollbar.md): the
// list bars of ClientApp's own windows take the mouse. The geometry and the
// drag maths are ui/scroll_bar.hpp (roBrowserLegacy src/UI/Scrollbar.js
// behaviour); here only which window, where on screen, and the MCP state.
#include "app/client_app.hpp"

#include <array>
#include <cmath>
#include <iostream>

namespace client {

namespace {
// The windows whose images draw a scroll bar (the others scroll with the
// wheel or with ▲▼ buttons and draw none; see 334-scrollbar.md §1).
constexpr std::array scroll_layers{MainLayer::inventory, MainLayer::storage, MainLayer::cart, MainLayer::shop,
                                   MainLayer::skill, MainLayer::npc, MainLayer::guild, MainLayer::friends};
} // namespace

std::optional<ui::ScrollBar> ClientApp::layer_scroll_bar(MainLayer layer) const {
    if (!text) return std::nullopt; // render_windows() draws none of them without the font
    std::optional<ui::ScrollBar> bar;
    float ox = 0, oy = 0;
    switch (layer) {
    case MainLayer::inventory:
        if (inventory.visible) bar = inventory.scroll_bar(), ox = inventory.x, oy = inventory.y;
        break;
    case MainLayer::storage:
        if (online && storage_window.visible) bar = storage_window.scroll_bar(), ox = storage_window.x, oy = storage_window.y;
        break;
    case MainLayer::cart:
        if (online && cart_window.visible) bar = cart_window.scroll_bar(), ox = cart_window.x, oy = cart_window.y;
        break;
    case MainLayer::shop:
        if (online && shop.place.visible) bar = shop.scroll_bar(), ox = shop.place.x, oy = shop.place.y;
        break;
    case MainLayer::skill:
        if (online && skill_window.place.visible) bar = skill_window.scroll_bar(), ox = skill_window.place.x, oy = skill_window.place.y;
        break;
    case MainLayer::npc: // npc-menu-scroll
        if (npc_window.place.visible) bar = npc_window.scroll_bar(), ox = npc_window.place.x, oy = npc_window.place.y;
        break;
    case MainLayer::guild:
        if (online && guild_window.place.visible) bar = guild_window.scroll_bar(online->guild), ox = guild_window.place.x, oy = guild_window.place.y;
        break;
    case MainLayer::friends:
        if (online && friend_window.place.visible) bar = friend_window.scroll_bar(online->friends), ox = friend_window.place.x, oy = friend_window.place.y;
        break;
    default: break;
    }
    if (!bar || !bar->active()) return std::nullopt;
    // To screen pixels: the windows sit at whole pixels (Placement, x/y).
    const int dx = int(std::floor(ox)), dy = int(std::floor(oy));
    bar->x += dx, bar->hit_x += dx, bar->y += dy;
    return bar;
}

ui::ScrollBar::Part ClientApp::scroll_bar_part(MainLayer layer, float x, float y) const {
    const auto bar = layer_scroll_bar(layer);
    if (!bar) return ui::ScrollBar::Part::none;
    return bar->part_at(int(std::floor(x)), int(std::floor(y)));
}

namespace {
void scroll_layer_to(ClientApp& app, MainLayer layer, int first) {
    switch (layer) {
    case MainLayer::inventory: app.inventory.scroll_to(first); break;
    case MainLayer::storage: app.storage_window.scroll_to(first); break;
    case MainLayer::cart: app.cart_window.scroll_to(first); break;
    case MainLayer::shop: app.shop.scroll_to(first); break;
    case MainLayer::skill: app.skill_window.scroll_to(first); break;
    case MainLayer::npc: app.npc_window.scroll_to(first); break;
    case MainLayer::guild: app.guild_window.scroll_to(first); break;
    case MainLayer::friends: app.friend_window.scroll_to(first); break;
    default: break;
    }
}
} // namespace

bool ClientApp::scroll_bar_press(float x, float y) {
    using Part = ui::ScrollBar::Part;
    for (const auto layer : scroll_layers) {
        // Only the top window under the mouse (bugfix 2, ui-finish).
        if (!on_top(layer, x, y)) continue;
        const auto bar = layer_scroll_bar(layer);
        if (!bar) return false;
        const int px = int(std::floor(x)), py = int(std::floor(y));
        const auto part = bar->part_at(px, py);
        if (part == Part::none) return false;
        if (part == Part::thumb) {
            // Scrollbar.js thumb pointerdown: remember where on the thumb it was taken.
            scroll_drag = ScrollDrag{layer, py - (bar->y + bar->thumb_top())};
        } else {
            scroll_layer_to(*this, layer, bar->first_for_page(part)); // Scrollbar.js track mousedown
        }
        if (options.trace) {
            std::cerr << "ui: scrollbar " << layer_name(layer) << (part == Part::thumb ? " grab" : " page") << '\n';
        }
        return true;
    }
    return false;
}

void ClientApp::scroll_bar_motion(float, float y) {
    if (!scroll_drag) return;
    const auto bar = layer_scroll_bar(scroll_drag->layer);
    if (!bar) { // the window closed or no longer scrolls
        scroll_drag.reset();
        return;
    }
    // scroll_to sets the window dirty, so its cached image is drawn again.
    scroll_layer_to(*this, scroll_drag->layer, bar->first_for_drag(int(std::floor(y)), scroll_drag->grab));
}

control::Json ClientApp::scroll_bars_state() const {
    using control::Json;
    Json out = Json(Json::Object{});
    for (const auto layer : scroll_layers) {
        const auto bar = layer_scroll_bar(layer);
        if (!bar) continue;
        Json entry;
        entry.set("track", Json(Json::Array{bar->x, bar->y, bar->w, bar->h}))
            .set("thumb", Json(Json::Array{bar->x, bar->y + bar->thumb_top(), bar->w, bar->thumb_h()}))
            .set("hit", Json(Json::Array{bar->hit_x, bar->y, bar->hit_w, bar->h}))
            .set("total", bar->total)
            .set("shown", bar->shown)
            .set("first", bar->first)
            .set("max_first", bar->max_first())
            .set("dragging", scroll_drag && scroll_drag->layer == layer);
        out.set(std::string(layer_name(layer)), entry);
    }
    return out;
}

} // namespace client
