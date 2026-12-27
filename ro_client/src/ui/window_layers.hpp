// bugfix 2 (docs/9-archive/94-client-features/bugfix.md §2): ClientApp's own windows
// in the order render_windows.cpp draws them, bottom first. A left click and
// the wheel go to the top one under the mouse: top_layer() walks this order
// backwards, as a browser hit-tests roBrowserLegacy's windows by z-index
// (src/UI/GUIComponent.js focus). GameWindows (its panels and the modules) is
// drawn after all of these and asked first, in ClientApp::handle_events().
//
// Keep main_layer_draw_order equal to the drawing order in
// ClientApp::render_windows(); ctest ro_window_layers_test checks the list.
#pragma once

#include <array>
#include <functional>
#include <optional>
#include <string_view>

namespace client {

enum class MainLayer {
    basic_info,
    chat,
    hotbar,
    status,
    skill,
    cart,
    storage,
    inventory,
    equip,
    shop,
    amount,
    room,
    vend_box,
    buystore_box,
    trade_box,
    trade,
    party,
    guild,
    ally_box,
    guild_box,
    friends,
    friend_box,
    family_box,
    invite_box,
    death,
    npc,
};

// render_windows.cpp, bottom first (the cash shop buttons of
// GameWindows::draw_under sit between hotbar and status; they are asked
// last, inside GameWindows::mouse_down, and only where none of these cover them).
inline constexpr std::array main_layer_draw_order{
    MainLayer::basic_info, MainLayer::chat,     MainLayer::hotbar,       MainLayer::status,    MainLayer::skill,
    MainLayer::cart,       MainLayer::storage,  MainLayer::inventory,    MainLayer::equip,     MainLayer::shop,
    MainLayer::amount,     MainLayer::room,     MainLayer::vend_box,     MainLayer::buystore_box,
    MainLayer::trade_box,  MainLayer::trade,    MainLayer::party,        MainLayer::guild,     MainLayer::ally_box,
    MainLayer::guild_box,  MainLayer::friends,  MainLayer::friend_box,   MainLayer::family_box, MainLayer::invite_box,
    MainLayer::death,      MainLayer::npc,
};

[[nodiscard]] std::string_view layer_name(MainLayer layer);
// The other way round; none for a window that is not ClientApp's own.
[[nodiscard]] std::optional<MainLayer> main_layer_named(std::string_view key);

// The last layer in main_layer_draw_order for which contains() is true.
[[nodiscard]] std::optional<MainLayer> top_layer(const std::function<bool(MainLayer)>& contains);

} // namespace client
