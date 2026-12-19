// bugfix 2 (docs/9-archive/94-client-features/bugfix.md §2): which of ClientApp's own
// windows is on top under the mouse (window_layers.hpp). Each test is the
// condition the window's block in ClientApp::handle_events() used before, so
// the block that runs is the one whose window is drawn last.
#include "app/client_app.hpp"
#include "ui/window_stack.hpp" // ui-finish

namespace client {

bool ClientApp::layer_contains(MainLayer layer, float x, float y) const {
    // review client#15: without the label font (--no-labels, no font)
    // render_windows() draws none of these windows, so none of them takes
    // the mouse (an NPC dialog or shop opened by a packet used to catch
    // clicks at its unseen place, the NPC dialog's at 0,0).
    if (!text) return false;
    switch (layer) {
    case MainLayer::basic_info:
        return online && text && x >= basic_info.x && y >= basic_info.y && x < basic_info.x + basic_info.width() &&
               y < basic_info.y + basic_info.height();
    case MainLayer::chat: return online && text && chat.contains(x, y);
    case MainLayer::hotbar: return online && text && hotbar.contains(x, y);
    case MainLayer::status: return online && status_window.contains(x, y);
    case MainLayer::skill: return online && skill_window.pick(x, y).part != SkillWindow::Pick::Part::none;
    case MainLayer::cart:
        return online && cart_window.visible && cart_window.pick(x, y).part != InventoryWindow::Pick::Part::none;
    case MainLayer::storage:
        return online && storage_window.visible &&
               storage_window.pick(x, y).part != InventoryWindow::Pick::Part::none;
    case MainLayer::inventory: return inventory.pick(x, y).part != InventoryWindow::Pick::Part::none;
    case MainLayer::equip: return online && equip_window.contains(x, y);
    case MainLayer::shop: return online && shop.pick(x, y).part != ShopWindow::Pick::Part::none;
    case MainLayer::amount: return amount_prompt.pick(x, y) != AmountPrompt::Part::none;
    case MainLayer::room: return room_window.contains(x, y);
    case MainLayer::vend_box: return vend_box.contains(x, y);
    case MainLayer::buystore_box: return buystore_box.contains(x, y);
    case MainLayer::trade_box: return trade_box.contains(x, y);
    case MainLayer::trade: return online && trade_window.contains(x, y);
    case MainLayer::party: return online && party_window.contains(x, y, online->party);
    case MainLayer::guild: return online && guild_window.contains(x, y, online->guild);
    case MainLayer::ally_box: return ally_box.contains(x, y);
    case MainLayer::guild_box: return guild_box.contains(x, y);
    case MainLayer::friends: return online && friend_window.contains(x, y, online->friends);
    case MainLayer::friend_box: return friend_box.contains(x, y);
    case MainLayer::family_box: return family_box.contains(x, y);
    case MainLayer::invite_box: return invite_box.contains(x, y);
    case MainLayer::death: return death_notice.contains(x, y);
    case MainLayer::npc: return npc_window.pick(x, y).part != NpcWindow::Pick::Part::none;
    }
    return false;
}

std::optional<MainLayer> ClientApp::top_layer_at(float x, float y) const {
    // ui-finish: in the window stack's order (the last clicked on top), the
    // drawing order of window_layers.hpp until the stack is set up.
    const auto& order = ui_stack::stack().order();
    for (auto it = order.rbegin(); it != order.rend(); ++it) {
        for (const auto layer : main_layer_draw_order) {
            if (layer_name(layer) == *it && layer_contains(layer, x, y)) return layer;
        }
    }
    if (!order.empty()) return std::nullopt;
    return top_layer([&](MainLayer layer) { return layer_contains(layer, x, y); });
}

} // namespace client
