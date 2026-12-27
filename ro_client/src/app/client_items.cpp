// The item under the mouse, in every window that lists items, and its
// information window. One place for all of them: the storage and the cart
// once had neither, because each window was wired on its own.
#include "app/client_app.hpp"
#include "ui/window_stack.hpp"
#include "windows/item_source.hpp"

namespace client {

std::optional<ClientApp::PointedItem> ClientApp::pointed_item(float x, float y) const {
    using Place = PointedItem::Place;
    if (!online || !text) return std::nullopt;
    const auto top = top_window_at(x, y);
    if (!top) return std::nullopt;
    const auto own = [](Place place, const ro::protocol::InventoryItem& item) {
        return PointedItem{place, item, item_tooltip::source_of(item)};
    };
    const auto listed = [&](const std::optional<item_tooltip::Source>& source) -> std::optional<PointedItem> {
        if (!source || !source->item_id) return std::nullopt;
        const auto* info = game_windows.partials.db.item(source->item_id);
        return PointedItem{Place::listed, item_tooltip::inventory_item_of(*source, info ? info->slots : 0), *source};
    };
    const auto layer = main_layer_named(*top);
    if (!layer) return listed(game_windows.item_at(*top, x, y));
    switch (*layer) {
    case MainLayer::inventory:
        if (const auto* entry = inventory.item_at(x, y)) return own(Place::bag, entry->item);
        break;
    case MainLayer::storage: // the personal and the guild storage
        if (const auto* entry = storage_window.item_at(x, y)) return own(Place::stored, entry->item);
        break;
    case MainLayer::cart:
        if (const auto* entry = cart_window.item_at(x, y)) return own(Place::stored, entry->item);
        break;
    case MainLayer::equip:
        if (const auto index = equip_window.item_at(x, y)) {
            if (const auto* entry = inventory.entry(*index)) return own(Place::worn, entry->item);
        }
        break;
    case MainLayer::trade:
        if (const auto* entry = trade_window.item_at(x, y)) {
            auto pointed = own(Place::listed, entry->item);
            pointed.source.amount = int(entry->amount);
            return pointed;
        }
        break;
    case MainLayer::shop: return listed(shop.item_at(x, y));
    default: break;
    }
    return std::nullopt;
}

bool ClientApp::item_info_in_front() const {
    const auto& panel = game_windows.partials.item_info().panel;
    if (!panel.place.visible) return false;
    // Its corners, the middles of its sides and its centre: windows are
    // larger than half of it, so one that lies over it covers one of these.
    for (const float down : {0.0f, 0.5f, 1.0f}) {
        for (const float across : {0.0f, 0.5f, 1.0f}) {
            const auto top = top_window_at(panel.place.x + across * float(panel.width() - 1),
                                           panel.place.y + down * float(panel.height() - 1));
            if (!top || *top != "partials") return false;
        }
    }
    return true;
}

void ClientApp::show_item_info(const PointedItem& pointed, bool info_in_front) {
    using Place = PointedItem::Place;
    const bool in_bag = pointed.in_bag();
    // Own choice: open but under other windows, it comes up instead of closing unseen.
    if (!info_in_front && game_windows.partials.item_info().shows(pointed.item, in_bag)) {
        ui_stack::stack().raise("equip_misc");
        ui_stack::stack().raise("partials");
        return;
    }
    // InventoryCommon.js, StorageCommon.js, CartItems.js, Trade.js onItemInfo.
    const bool open = game_windows.partials.item_right_click(pointed.item, in_bag);
    // With it: the comparison with what is worn, or the book. Not for what is worn itself.
    const bool more = pointed.place != Place::worn &&
                      game_windows.equip_misc.item_right_click(pointed.item, in_bag, window_context(),
                                                               game_windows.partials.item_info().panel);
    // Over the window that was clicked, which the same press brought up.
    if (more) ui_stack::stack().raise("equip_misc");
    if (open) ui_stack::stack().raise("partials");
}

} // namespace client
