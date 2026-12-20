// ui-finish (docs/9-archive/94-client-features/ui-finish.md): ClientApp's side of the
// one window stack (window_stack.hpp) and the CLICK cursor over the buttons
// of its own windows (they are not ui::Panel, so game_cursor_ui.cpp cannot
// see their buttons).
#include "app/client_app.hpp"
#include "ui/window_stack.hpp"

namespace client {

namespace {

std::optional<MainLayer> main_layer_named(std::string_view key) {
    for (const auto layer : main_layer_draw_order) {
        if (layer_name(layer) == key) return layer;
    }
    return std::nullopt;
}

} // namespace

void ClientApp::init_window_stack() {
    // The drawing order before anything is raised: ClientApp's windows
    // (render_windows.cpp), then GameWindows (its panels, then the modules).
    // review full A8: every time: the stack and the recorder are one per
    // process, and Escape "char select" starts a new ClientApp (main.cpp),
    // whose windows start in this order again, as they did the first time.
    std::vector<std::string> order;
    for (const auto layer : main_layer_draw_order) order.emplace_back(layer_name(layer));
    for (auto& key : GameWindows::layer_keys()) order.push_back(std::move(key));
    ui_stack::stack().reset(std::move(order));
    ui_stack::stack().keep_on_top(layer_name(MainLayer::amount));
    ui_stack::recorder().reset();
    game_windows.top_window = [this](float x, float y) { return top_window_at(x, y); };
}

bool ClientApp::window_contains(std::string_view key, float x, float y) const {
    if (const auto layer = main_layer_named(key)) {
        // BasicInfo's menu buttons (GameWindows::basic_menu) are part of it.
        if (*layer == MainLayer::basic_info && online && text && game_windows.basic_menu.panel.contains(x, y)) {
            return true;
        }
        return layer_contains(*layer, x, y);
    }
    return game_windows.layer_contains(key, x, y);
}

std::optional<std::string> ClientApp::top_window_at(float x, float y) const {
    return ui_stack::stack().top_at([&](std::string_view key) { return window_contains(key, x, y); });
}

bool ClientApp::on_top(MainLayer layer, float x, float y) const {
    const auto top = top_window_at(x, y);
    return top && *top == layer_name(layer);
}

bool ClientApp::layer_clickable(MainLayer layer, float x, float y) const {
    // roBrowserLegacy src/UI/GUI/MouseMode.js CLICKABLE_SELECTOR (and
    // UI/CursorManager.js): button, ui-button, input, label, select,
    // textarea, .checkbox, .item-link, .draggable, scroll bars. Item and
    // skill icons (draggable="true", not the class), title bars, list rows
    // and plain text are not: they keep DEFAULT.
    if (!layer_contains(layer, x, y)) return false;
    if (close_box_at(x, y) == layer) return true; // window-chrome: the close box
    if (scroll_bar_part(layer, x, y) != ui::ScrollBar::Part::none) return true; // scrollbar-drag: MouseMode.js scroll bars
    switch (layer) {
    case MainLayer::basic_info: return false; // its buttons are basic_menu, a ui::Panel
    case MainLayer::chat: return chat.tab_at(x, y) != ChatBox::none; // tabs, "+", settings (ChatBox.js:209)
    case MainLayer::hotbar: return hotbar.on_close(x, y) || hotbar.on_extend(x, y); // ShortCut.html close, resize
    case MainLayer::status: return online && status_window.plus_at(x, y, online->sheet()).has_value();
    case MainLayer::skill: {
        using Part = SkillWindow::Pick::Part;
        const auto part = skill_window.pick(x, y).part;
        return part == Part::plus || part == Part::toggle || part == Part::tab; // SkillListV2.html ui-button, tabs
    }
    case MainLayer::cart:
    case MainLayer::storage:
    case MainLayer::inventory: {
        using Part = InventoryWindow::Pick::Part;
        const auto& window = layer == MainLayer::cart ? cart_window : layer == MainLayer::storage ? storage_window : inventory;
        const auto part = window.pick(x, y).part;
        return part == Part::tab || part == Part::expand; // InventoryV3.html button.tab, button.extend
    }
    case MainLayer::equip: return equip_window.on_off_button(x, y);
    case MainLayer::shop: {
        using Part = ShopWindow::Pick::Part;
        const auto part = shop.pick(x, y).part;
        return part == Part::buy || part == Part::sell || part == Part::ok || part == Part::cancel;
    }
    case MainLayer::amount: {
        const auto part = amount_prompt.pick(x, y);
        return part == AmountPrompt::Part::ok || part == AmountPrompt::Part::cancel;
    }
    case MainLayer::trade: {
        const auto part = trade_window.pick(x, y);
        return part == TradeWindow::Part::zeny || part == TradeWindow::Part::lock ||
               part == TradeWindow::Part::commit || part == TradeWindow::Part::cancel;
    }
    case MainLayer::guild: return online && guild_window.skill_plus_at(x, y, online->guild).has_value();
    case MainLayer::npc: {
        // NpcBox.html / NpcMenu.html: next, close, ok, cancel are ui-button;
        // the menu entries are plain divs.
        using Part = NpcWindow::Pick::Part;
        const auto part = npc_window.pick(x, y).part;
        return part == Part::button || part == Part::cancel || part == Part::link; // npc-links
    }
    case MainLayer::room: return room_window.on_button(x, y);
    case MainLayer::vend_box: return vend_box.on_button(x, y);
    case MainLayer::buystore_box: return buystore_box.on_button(x, y);
    case MainLayer::death: return death_notice.on_button(x, y);
    case MainLayer::trade_box: return trade_box.on_button(x, y) || trade_box.on_second(x, y);
    case MainLayer::ally_box: return ally_box.on_button(x, y) || ally_box.on_second(x, y);
    case MainLayer::guild_box: return guild_box.on_button(x, y) || guild_box.on_second(x, y);
    case MainLayer::friend_box: return friend_box.on_button(x, y) || friend_box.on_second(x, y);
    case MainLayer::family_box: return family_box.on_button(x, y) || family_box.on_second(x, y);
    case MainLayer::invite_box: return invite_box.on_button(x, y) || invite_box.on_second(x, y);
    case MainLayer::party:
    case MainLayer::friends: return false; // title bar and member rows only
    }
    return false;
}

void ClientApp::tag_layer(MainLayer layer) {
    ui_stack::recorder().tag(layer_name(layer), layer_clickable(layer, mouse_x, mouse_y));
}

std::uint32_t ClientApp::lock_on_target() const {
    if (online && aim_preview) return aim_preview; // target-snap: the unit the aim would hit
    if (online && online->target()) return online->target();
    return options.lock_on_test ? 0xfffffffeu : 0u; // --lock-on-test: a stand-in ID for the hero
}

void ClientApp::draw_lock_on(const Character& who) {
    lock_on.load(files);
    const auto* image = lock_on.image(lock_on_target(), double(SDL_GetTicks()));
    if (!image) return;
    // EntityAttachments.js: the layers at the unit's feet, pulled in front of
    // the units (depth 10; render-gaps' depth pull, a few cells: 推論).
    const float feet_y = world.map->altitude.height_at(who.x, who.z).value_or(0);
    world.renderer->set_depth_pull(5 * cell_size);
    world.renderer->draw_billboard(camera.projection, camera.view, {float(who.x), feet_y, float(who.z)}, *image,
                                   sprite_scale);
    world.renderer->set_depth_pull(0);
}

} // namespace client
