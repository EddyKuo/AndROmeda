#include "ui/window_layers.hpp"

namespace client {

std::string_view layer_name(MainLayer layer) {
    switch (layer) {
    case MainLayer::basic_info: return "basic_info";
    case MainLayer::chat: return "chat";
    case MainLayer::hotbar: return "hotbar";
    case MainLayer::status: return "status";
    case MainLayer::skill: return "skill";
    case MainLayer::cart: return "cart";
    case MainLayer::storage: return "storage";
    case MainLayer::inventory: return "inventory";
    case MainLayer::equip: return "equip";
    case MainLayer::shop: return "shop";
    case MainLayer::amount: return "amount";
    case MainLayer::room: return "room";
    case MainLayer::vend_box: return "vend_box";
    case MainLayer::buystore_box: return "buystore_box";
    case MainLayer::trade_box: return "trade_box";
    case MainLayer::trade: return "trade";
    case MainLayer::party: return "party";
    case MainLayer::guild: return "guild";
    case MainLayer::ally_box: return "ally_box";
    case MainLayer::guild_box: return "guild_box";
    case MainLayer::friends: return "friends";
    case MainLayer::friend_box: return "friend_box";
    case MainLayer::family_box: return "family_box";
    case MainLayer::invite_box: return "invite_box";
    case MainLayer::death: return "death";
    case MainLayer::npc: return "npc";
    }
    return "?";
}

std::optional<MainLayer> main_layer_named(std::string_view key) {
    for (const auto layer : main_layer_draw_order) {
        if (layer_name(layer) == key) return layer;
    }
    return std::nullopt;
}

std::optional<MainLayer> top_layer(const std::function<bool(MainLayer)>& contains) {
    for (auto it = main_layer_draw_order.rbegin(); it != main_layer_draw_order.rend(); ++it) {
        if (contains(*it)) return *it;
    }
    return std::nullopt;
}

} // namespace client
