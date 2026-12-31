// ui-finish (docs/9-archive/94-client-features/ui-finish.md §1): GameWindows' groups in
// the one window stack (window_stack.hpp): its own panels as "game_windows",
// each drawing module under its module name.
#include "ui/game_windows.hpp"
#include "ui/window_stack.hpp"

#include <algorithm>

std::vector<std::string> GameWindows::layer_keys() {
    // GameWindows::draw: the panels, then module_order().draw (later on top).
    std::vector<std::string> keys{"game_windows"};
    for (const auto* module : client::module_order().draw) keys.emplace_back(module->name());
    return keys;
}

bool GameWindows::owns_layer(std::string_view key) {
    if (key == "game_windows") return true;
    return std::ranges::any_of(client::module_order().draw,
                               [&](const client::ClientModule* module) { return module->name() == key; });
}

bool GameWindows::layer_contains(std::string_view key, float x, float y) const {
    if (key == "game_windows") {
        for (int id = 0; id < count; ++id) {
            if (const_cast<GameWindows*>(this)->panel(id).contains(x, y)) return true;
        }
        return false;
    }
    // The cash shop / roulette buttons are drawn under every window
    // (draw_under), so they are not part of shop_enchant's group.
    if (key == "shop_enchant") return shop_enchant.contains(x, y);
    // gps: the same for the GPS / 取消 / 指令 buttons (world_info draw_under).
    if (key == "world_info") return world_info.windows_contain(x, y);
    if (key == "plugins") return plugin_ui.windows_contain(x, y); // the same for its button
    for (const auto* module : client::module_order().draw) {
        if (module->name() == key) return module->contains(*this, x, y);
    }
    return false;
}

std::optional<item_tooltip::Source> GameWindows::item_at(std::string_view key, float x, float y) const {
    if (key == "game_windows") {
        for (auto it = order_.rbegin(); it != order_.rend(); ++it) {
            const auto& p = const_cast<GameWindows*>(this)->panel(*it);
            if (p.contains(x, y)) return p.item_at(x, y);
        }
        return std::nullopt;
    }
    if (key == "shops_inv") return shops_inv.item_at(x, y);
    if (key == "shop_enchant") return shop_enchant.item_at(x, y);
    if (key == "mail_refine") return mail_refine.item_at(x, y);
    if (key == "equip_misc") return equip_misc.item_at(x, y);
    if (key == "partials") return partials.item_at(x, y);
    if (key == "world_info") return world_info.item_at(x, y);
    return std::nullopt;
}

std::vector<std::string> GameWindows::layers_top_first() const {
    std::vector<std::string> keys;
    const auto& order = ui_stack::stack().order();
    for (auto it = order.rbegin(); it != order.rend(); ++it) {
        if (owns_layer(*it)) keys.push_back(*it);
    }
    if (keys.empty()) {
        // No stack (tests, before ClientApp set it up): the order before
        // ui-finish, modules first (module_order().mouse_down), then the panels.
        for (const auto* module : client::module_order().mouse_down) keys.emplace_back(module->name());
        keys.emplace_back("game_windows");
    }
    return keys;
}
