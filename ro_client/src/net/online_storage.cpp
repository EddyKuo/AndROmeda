// Online packet handlers: 手推車、倉庫 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_storage_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_storage_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_storage.cpp";
    RO_ONLINE_PACKET(table, zc_add_item_to_cart, on_zc_add_item_to_cart, here);
    RO_ONLINE_PACKET(table, zc_delete_item_from_cart, on_zc_delete_item_from_cart, here);
    RO_ONLINE_PACKET(table, zc_notify_cartitem_countinfo, on_zc_notify_cartitem_countinfo, here);
    RO_ONLINE_PACKET(table, zc_cartoff, on_zc_cartoff, here);
    RO_ONLINE_PACKET(table, zc_ack_additem_to_cart, on_zc_ack_additem_to_cart, here);
    RO_ONLINE_PACKET(table, zc_add_item_to_store, on_zc_add_item_to_store, here);
    RO_ONLINE_PACKET(table, zc_delete_item_from_store, on_zc_delete_item_from_store, here);
    RO_ONLINE_PACKET(table, zc_notify_storeitem_countinfo, on_zc_notify_storeitem_countinfo, here);
    RO_ONLINE_PACKET(table, zc_close_store, on_zc_close_store, here);
}

RO_ONLINE_HANDLER(Online::on_zc_add_item_to_cart) {
    using namespace ro::protocol;
    const auto item = decode_storage_added(packet);
    if (feed) tap().container_changed("_cart", item.index, item.item_id, item.amount);
    auto& slot = cart_[item.index];
    const auto before = slot.item_id == item.item_id ? slot.amount : std::uint16_t(0);
    slot = item;
    slot.amount = std::uint16_t(before + item.amount);
    ++cart_version_;
    if (link_->trace) link_->trace("cart got " + std::to_string(item.item_id) + " x" + std::to_string(item.amount));
}

RO_ONLINE_HANDLER(Online::on_zc_delete_item_from_cart) {
    using namespace ro::protocol;
    const auto removed = decode_storage_removed(packet);
    if (const auto it = cart_.find(removed.index); it != cart_.end()) {
        if (feed) tap().container_changed("_cart", removed.index, it->second.item_id, -int(removed.amount));
        if (it->second.amount <= removed.amount) cart_.erase(it);
        else it->second.amount = std::uint16_t(it->second.amount - removed.amount);
        ++cart_version_;
    }
    if (link_->trace) link_->trace("taken from cart index " + std::to_string(removed.index));
}

RO_ONLINE_HANDLER(Online::on_zc_notify_cartitem_countinfo) {
    using namespace ro::protocol;
    has_cart_ = true;
    cart_count_ = decode_cart_count(packet);
    ++cart_version_;
}

RO_ONLINE_HANDLER(Online::on_zc_cartoff) {
    using namespace ro::protocol;
    has_cart_ = false;
    cart_.clear();
    ++cart_version_;
    if (link_->trace) link_->trace("cart off");
}

RO_ONLINE_HANDLER(Online::on_zc_ack_additem_to_cart) {
    using namespace ro::protocol;
    if (feed) tap().cart_refused(packet.size() > 2 ? packet[2] : 0);
    chat_lines.push_back({packet.size() > 2 && packet[2] == 1 ? "手推車的物品種類已滿" : "手推車太重了",
                          ro::Rgba{255, 120, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_add_item_to_store) {
    using namespace ro::protocol;
    const auto item = decode_storage_added(packet);
    if (feed) tap().container_changed("_storage", item.index, item.item_id, item.amount);
    auto& slot = storage_[item.index];
    const bool stacked = slot.item_id == item.item_id;
    const auto before = stacked ? slot.amount : std::uint16_t(0);
    slot = item;
    slot.amount = std::uint16_t(before + item.amount);
    ++storage_version_;
    if (link_->trace) link_->trace("stored " + std::to_string(item.item_id) + " x" + std::to_string(item.amount));
}

RO_ONLINE_HANDLER(Online::on_zc_delete_item_from_store) {
    using namespace ro::protocol;
    const auto removed = decode_storage_removed(packet);
    if (const auto it = storage_.find(removed.index); it != storage_.end()) {
        if (feed) tap().container_changed("_storage", removed.index, it->second.item_id, -int(removed.amount));
        if (it->second.amount <= removed.amount) storage_.erase(it);
        else it->second.amount = std::uint16_t(it->second.amount - removed.amount);
        ++storage_version_;
    }
    if (link_->trace) link_->trace("taken from storage index " + std::to_string(removed.index));
}

RO_ONLINE_HANDLER(Online::on_zc_notify_storeitem_countinfo) {
    using namespace ro::protocol;
    storage_count_ = decode_storage_count(packet);
    ++storage_version_;
}

RO_ONLINE_HANDLER(Online::on_zc_close_store) {
    using namespace ro::protocol;
    storage_open_ = false;
    if (feed) tap().storage_closed();
    ++storage_version_;
    if (link_->trace) link_->trace("storage closed");
}

} // namespace client
