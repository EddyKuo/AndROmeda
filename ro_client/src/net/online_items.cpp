// Online packet handlers: 地上物品、背包、裝備 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_items_handlers().
#include "net/online.hpp"
#include "locale/fallback_names.hpp"

#include "effects/item_use_effects.hpp"

namespace client {

void Online::register_items_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_items.cpp";
    RO_ONLINE_PACKET(table, zc_item_entry, on_zc_item_entry, here);
    RO_ONLINE_PACKET(table, zc_item_fall_entry, on_zc_item_entry, here);
    RO_ONLINE_PACKET(table, zc_item_disappear, on_zc_item_disappear, here);
    RO_ONLINE_PACKET(table, zc_item_pickup_ack, on_zc_item_pickup_ack, here);
    RO_ONLINE_PACKET(table, zc_inventory_start, on_zc_inventory_start, here);
    RO_ONLINE_PACKET(table, zc_inventory_itemlist_normal, on_zc_inventory_itemlist_normal, here);
    RO_ONLINE_PACKET(table, zc_inventory_itemlist_equip, on_zc_inventory_itemlist_normal, here);
    RO_ONLINE_PACKET(table, zc_inventory_end, on_zc_inventory_end, here);
    RO_ONLINE_PACKET(table, zc_item_throw_ack, on_zc_item_throw_ack, here);
    RO_ONLINE_PACKET(table, zc_delete_item_from_body, on_zc_item_throw_ack, here);
    RO_ONLINE_PACKET(table, zc_use_item_ack, on_zc_use_item_ack, here);
    RO_ONLINE_PACKET(table, zc_req_wear_equip_ack, on_zc_req_wear_equip_ack, here);
    RO_ONLINE_PACKET(table, zc_req_takeoff_equip_ack, on_zc_req_takeoff_equip_ack, here);
    RO_ONLINE_PACKET(table, zc_equip_arrow, on_zc_equip_arrow, here);
}

// zc_item_entry, zc_item_fall_entry
RO_ONLINE_HANDLER(Online::on_zc_item_entry) {
    using namespace ro::protocol;
    const auto ground = decode_ground_item(packet);
    if (feed) tap().item_seen(ground.id);
    auto& item = items_[ground.id];
    item.info = ground;
    item.spot.cell = {ground.at.x, ground.at.y};
    item.spot.x = (ground.at.x + ground.sub_x / 12.0) * cell_size;
    item.spot.z = (ground.at.y + ground.sub_y / 12.0) * cell_size;
    item_pending_.push_back(ground.id);
}

RO_ONLINE_HANDLER(Online::on_zc_item_disappear) {
    using namespace ro::protocol;
    const auto id = decode_item_disappear(packet);
    if (feed) tap().item_gone(id);
    items_.erase(id);
    requested_.erase(id);
}

RO_ONLINE_HANDLER(Online::on_zc_item_pickup_ack) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto got = decode_pickup_result(packet);
    if (feed) tap().pickup_answer(got.result, got.inventory_index, got.item_id, got.amount, last_pickup_);
    if (got.result == 0) {
        auto& slot = inventory_[got.inventory_index];
        if (slot.item_id == got.item_id) {
            slot.amount = std::uint16_t(slot.amount + got.amount);
        } else {
            slot = got.as_item(); // with refine, cards and options (clif_additem)
        }
        ++inventory_version_;
        const auto plain = item_names.contains(got.item_id) ? item_names[got.item_id] : fallback_names::item(got.item_id);
        const auto name = (got.item.refine ? "+" + std::to_string(got.item.refine) + " " : std::string{}) +
                          (got.item.identified ? social.name_on(got.item_id, got.item.cards, plain) : plain);
        status_ = "picked up " + name + " x" + std::to_string(got.amount);
        if (link_->trace && (got.item.cards[0] || got.item.option_count || got.item.grade)) {
            std::string opts; // live-verify2: index=value/param of each random option
            for (const auto& o : got.item.options) {
                if (o.index) opts += " " + std::to_string(o.index) + "=" + std::to_string(o.value) + "/" + std::to_string(o.param);
            }
            link_->trace("pickup " + std::to_string(got.item_id) + " cards " + std::to_string(got.item.cards[0]) +
                         "," + std::to_string(got.item.cards[1]) + "," + std::to_string(got.item.cards[2]) + "," +
                         std::to_string(got.item.cards[3]) + " options " + std::to_string(got.item.option_count) +
                         opts + " grade " + std::to_string(got.item.grade));
        }
        popups.push_back({self, "+" + name + (got.amount > 1 ? " x" + std::to_string(got.amount) : ""),
                          ro::Rgba{170, 255, 170, 255}, 0});
    } else {
        status_ = got.result == 2 ? "too heavy to pick up" : "cannot pick up (" + std::to_string(got.result) + ")";
        // rathena pc.hpp e_additem_result; 6 is also clif_parse_TakeItem's answer
        // to anything else (too far, another player's loot, cannot act).
        const char* why = got.result == 2   ? "太重了，撿不起來"
                          : got.result == 4 ? "背包滿了，撿不起來"
                          : got.result == 5 || got.result == 7 ? "這種物品已達持有上限"
                                                               : "現在撿不起來";
        popups.push_back({self, why, ro::Rgba{255, 160, 120, 255}, 0});
        if (last_pickup_) {
            refused.insert(last_pickup_);
            requested_.erase(last_pickup_); // a click may try again
        }
    }
    if (link_->trace) link_->trace(status_);
}

RO_ONLINE_HANDLER(Online::on_zc_inventory_start) {
    using namespace ro::protocol;
    if (feed && packet.size() > 4) tap().list_begins(packet[4]);
    // Only the character's own bag (type 0) is kept; carts and
    // storage use the same packets with another type.
    inventory_loading_ = packet.size() > 4 && packet[4] == ro::protocol::inventory_bag;
    if (packet.size() > 4 && packet[4] == ro::protocol::inventory_storage) {
        storage_open_ = true;
        storage_.clear();
        storage_name_ = packet.size() > 5 ? std::string(reinterpret_cast<const char*>(packet.data()) + 5, std::find(reinterpret_cast<const char*>(packet.data()) + 5, reinterpret_cast<const char*>(packet.data()) + packet.size(), char(0))) : std::string{};
        ++storage_version_;
        if (link_->trace) link_->trace("storage open");
    }
    if (inventory_loading_) {
        inventory_.clear();
        ++inventory_version_;
    }
    if (packet.size() > 4 && packet[4] == ro::protocol::inventory_cart) {
        has_cart_ = true;
        cart_.clear();
        ++cart_version_;
    }
}

// zc_inventory_itemlist_normal, zc_inventory_itemlist_equip
RO_ONLINE_HANDLER(Online::on_zc_inventory_itemlist_normal) {
    using namespace ro::protocol;
    const auto list = decode_inventory_list(packet);
    if (list.inventory_type == ro::protocol::inventory_storage) {
        for (const auto& item : list.items) storage_[item.index] = item;
        ++storage_version_;
        if (link_->trace) link_->trace("storage items " + std::to_string(storage_.size()));
    }
    if (list.inventory_type == ro::protocol::inventory_cart) {
        for (const auto& item : list.items) cart_[item.index] = item;
        ++cart_version_;
        if (link_->trace) link_->trace("cart items " + std::to_string(cart_.size()));
    }
    if (list.inventory_type != 0) return;
    for (const auto& item : list.items) inventory_[item.index] = item;
    ++inventory_version_;
}

RO_ONLINE_HANDLER(Online::on_zc_inventory_end) {
    using namespace ro::protocol;
    inventory_loading_ = false;
    if (feed && packet.size() > 2) tap().list_ends(packet[2]);
    if (link_->trace) link_->trace("inventory: " + std::to_string(inventory_.size()) + " slots");
}

// zc_item_throw_ack, zc_delete_item_from_body
RO_ONLINE_HANDLER(Online::on_zc_item_throw_ack) {
    using namespace ro::protocol;
    const auto removed = decode_item_removed(packet);
    if (const auto it = inventory_.find(removed.index); it != inventory_.end()) {
        if (feed) tap().container_changed("_bag", removed.index, it->second.item_id, -int(removed.amount));
        if (it->second.amount <= removed.amount) inventory_.erase(it);
        else it->second.amount = std::uint16_t(it->second.amount - removed.amount);
        ++inventory_version_;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_use_item_ack) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto used = decode_use_item_result(packet);
    // clif_useitemack (rathena clif.cpp) sends an accepted use to the area: the
    // drinking effect is the client's own pick by item id, on whoever used it
    // (item_use_effects.hpp; rustnarok-client events.rs MapEvent::ItemUsed).
    if (used.ok) {
        if (const auto effect = item_use_effects::effect_for(used.item_id)) {
            effect_events.push_back({std::to_string(*effect), used.user, {}});
            if (link_->trace) {
                link_->trace("item effect " + std::to_string(*effect) + " for item " + std::to_string(used.item_id) +
                             " on " + std::to_string(used.user));
            }
        }
    }
    if (used.user != self) return;
    if (feed) tap().item_used(used.index, used.item_id, used.ok, used.amount);
    if (!used.ok) {
        status_ = "cannot use that item now";
        if (link_->trace) link_->trace(status_);
        return;
    }
    if (const auto it = inventory_.find(used.index); it != inventory_.end()) {
        if (used.amount == 0) inventory_.erase(it);
        else it->second.amount = used.amount;
        ++inventory_version_;
    }
    cooldowns.item_used(used.item_id, double(SDL_GetTicks())); // cooldowns.hpp
    status_ = "used " + (item_names.contains(used.item_id) ? item_names[used.item_id]
                                                           : fallback_names::item(used.item_id));
    if (link_->trace) link_->trace(status_ + ", " + std::to_string(used.amount) + " left");
}

RO_ONLINE_HANDLER(Online::on_zc_req_wear_equip_ack) {
    using namespace ro::protocol;
    const auto wear = decode_wear_result(packet);
    if (feed) tap().wear_answer(wear.index, wear.result);
    if (wear.result == 0) {
        // What was in those slots before comes off (rathena also sends
        // takeoff acks for it).
        for (auto& [index, item] : inventory_) item.wear_state &= ~wear.location;
        if (const auto it = inventory_.find(wear.index); it != inventory_.end()) it->second.wear_state = wear.location;
        ++inventory_version_;
    } else {
        chat_lines.push_back({wear.result == 1 ? "無法裝備：等級不足" : "無法裝備", ro::Rgba{255, 120, 120, 255}});
    }
    if (link_->trace) {
        link_->trace("wear " + std::to_string(wear.index) + " at " + std::to_string(wear.location) + " result " +
                     std::to_string(wear.result));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_req_takeoff_equip_ack) {
    using namespace ro::protocol;
    const auto off = decode_takeoff_result(packet);
    if (feed) tap().unwear_answer(off.index, off.ok);
    if (off.ok) {
        if (const auto it = inventory_.find(off.index); it != inventory_.end()) it->second.wear_state = 0;
        ++inventory_version_;
    }
    if (link_->trace) link_->trace("take off " + std::to_string(off.index) + (off.ok ? " ok" : " refused"));
}

RO_ONLINE_HANDLER(Online::on_zc_equip_arrow) {
    using namespace ro::protocol;
    const auto index = decode_equip_arrow(packet);
    if (feed) tap().ammo_answer(index);
    for (auto& [i, item] : inventory_) item.wear_state &= ~ro::protocol::equip::ammo;
    if (const auto it = inventory_.find(index); it != inventory_.end()) {
        it->second.wear_state = ro::protocol::equip::ammo;
    }
    ++inventory_version_;
}

} // namespace client
