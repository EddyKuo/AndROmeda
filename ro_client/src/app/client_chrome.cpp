// window-chrome (window_chrome.hpp, docs/3-features/33-ui/331-window-chrome.md):
// the close box on ClientApp's own windows and the neon outline round every
// window.
#include "app/client_app.hpp"
#include "ui/window_chrome.hpp"
#include "ui/window_stack.hpp"

#include <SDL3/SDL.h>

namespace client {

namespace {

std::optional<MainLayer> layer_named(std::string_view key) {
    for (const auto layer : main_layer_draw_order) {
        if (layer_name(layer) == key) return layer;
    }
    return std::nullopt;
}

// ClientApp's windows that get a close box. Not: BasicInfo and the chat box
// (always there), the hotkey bar (its own close box, ShortCut.html .close)
// and the death notice (shown again at once while dead).
bool has_close_box(MainLayer layer) {
    switch (layer) {
    case MainLayer::basic_info:
    case MainLayer::chat:
    case MainLayer::hotbar:
    case MainLayer::death: return false;
    default: return true;
    }
}

ro::RasterImage close_image() {
    ro::RasterImage image;
    auto& out = image.image;
    const int s = int(window_chrome::close_size);
    ui::canvas(out, s, s, ro::Rgba{150, 50, 60, 255});
    ui::frame(out, 0, 0, s, s, ro::Rgba{230, 170, 180, 255});
    // The X: two diagonals, 2 px wide.
    for (int i = 4; i < s - 4; ++i) {
        ui::fill(out, i, i, 2, 1, ui::white);
        ui::fill(out, s - 2 - i, i, 2, 1, ui::white);
    }
    return image;
}

} // namespace

void ClientApp::close_layer(MainLayer layer) {
    // Each the way Esc, its key or its own cancel button closes it
    // (client_events.cpp), so the server gets its answer.
    switch (layer) {
    case MainLayer::status: status_window.place.visible = false; break;
    case MainLayer::skill: skill_window.place.visible = false; break;
    case MainLayer::cart: cart_wanted = false; break; // Alt+W
    case MainLayer::storage:
        if (online) online->storage_close();
        break;
    case MainLayer::inventory: inventory.visible = false; break;
    case MainLayer::equip: equip_window.place.visible = false; break;
    case MainLayer::shop:
        if (online && vend_role == 0 && shop.mode() != ShopWindow::Mode::choose && shop.mode() != ShopWindow::Mode::none) {
            online->shops_inv.npc_trade_quit(); // as Esc: NpcStore.onKeyDown -> remove
        }
        shop.close();
        break;
    case MainLayer::amount:
        amount_prompt.close();
        SDL_StopTextInput(window);
        break;
    case MainLayer::room:
        if (online) online->room_exit();
        break;
    case MainLayer::vend_box:
        if (online) online->vend_close();
        break;
    case MainLayer::buystore_box:
        if (online) online->buystore_close();
        break;
    case MainLayer::trade_box:
        if (online) online->trade_answer(false);
        break;
    case MainLayer::trade:
        if (online) online->trade_cancel();
        break;
    case MainLayer::party: party_window.place.visible = false; break;
    case MainLayer::guild: guild_window.place.visible = false; break;
    case MainLayer::ally_box:
        if (online) online->ally_answer(false);
        break;
    case MainLayer::guild_box:
        if (online) online->guild_answer(false);
        break;
    case MainLayer::friends: friend_window.place.visible = false; break;
    case MainLayer::friend_box:
        if (online) online->friend_answer(false);
        break;
    case MainLayer::family_box:
        if (online) online->family.answer(false);
        break;
    case MainLayer::invite_box:
        if (online) online->party_answer(false);
        break;
    case MainLayer::npc: npc_cancel(); break;
    case MainLayer::basic_info:
    case MainLayer::chat:
    case MainLayer::hotbar:
    case MainLayer::death: break;
    }
}

std::optional<MainLayer> ClientApp::close_box_at(float x, float y) const {
    const auto top = top_window_at(x, y);
    if (!top) return std::nullopt;
    const auto layer = layer_named(*top);
    if (!layer || !has_close_box(*layer)) return std::nullopt;
    const auto& frames = ui_stack::recorder().frames();
    const auto frame = frames.find(*top);
    if (frame == frames.end()) return std::nullopt;
    const auto& f = frame->second;
    if (!window_chrome::on_close_box(f.x, f.y, f.w, x, y)) return std::nullopt;
    return layer;
}

bool ClientApp::click_close_box(float x, float y) {
    const auto layer = close_box_at(x, y);
    if (!layer) return false;
    close_layer(*layer);
    return true;
}

void ClientApp::install_window_chrome(int width, int height) {
    static const ro::RasterImage close = close_image();
    ui_stack::recorder().around = [this, width, height](const std::string& key, const ui_stack::LayerRecorder::Frame& f,
                                                        bool after) {
        if (!world.renderer) return;
        if (!after) {
            // The neon outline under the window: its inner half is covered by
            // the window's own border, the rest glows round it.
            // --chrome-time holds the hues still so screenshots repeat (refactor baseline).
            // glow-styles: the settings window's switch and style.
            if (!window_chrome::glow_on()) return;
            const double seconds = options.chrome_time_s ? *options.chrome_time_s : double(SDL_GetTicks()) / 1000.0;
            for (const auto part : {window_chrome::Part::glow, window_chrome::Part::line}) {
                std::vector<std::array<float, 6>> vertices;
                for (const auto& v : window_chrome::neon_outline(f.x, f.y, f.w, f.h, seconds, part, window_chrome::glow_style())) {
                    vertices.push_back({v.x, v.y, v.rgba[0], v.rgba[1], v.rgba[2], v.rgba[3]});
                }
                world.renderer->draw_overlay_triangles(vertices, width, height, part == window_chrome::Part::glow);
            }
            return;
        }
        if (const auto layer = layer_named(key); layer && has_close_box(*layer)) {
            const auto box = window_chrome::close_box(f.x, f.y, f.w);
            world.renderer->draw_overlay_now(close, box[0], box[1], width, height);
        }
    };
}

} // namespace client
