// Online packet handlers: 交易 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_trade_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_trade_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_trade.cpp";
    RO_ONLINE_PACKET(table, zc_req_exchange_item, on_zc_req_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_ack_exchange_item, on_zc_ack_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_add_exchange_item, on_zc_add_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_ack_add_exchange_item, on_zc_ack_add_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_conclude_exchange_item, on_zc_conclude_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_cancel_exchange_item, on_zc_cancel_exchange_item, here);
    RO_ONLINE_PACKET(table, zc_exec_exchange_item, on_zc_exec_exchange_item, here);
}

RO_ONLINE_HANDLER(Online::on_zc_req_exchange_item) {
    using namespace ro::protocol;
    trade_request = decode_trade_request(packet);
    trade_request->name = display_name(trade_request->name);
    if (link_->trace) link_->trace("trade request from " + trade_request->name);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_exchange_item) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"距離太遠", "找不到這個角色", "交易失敗", "", "對方拒絕交易", "對方正在忙"};
    const auto result = decode_trade_answer(packet);
    if (result == 3) {
        trade = {};
        trade.open = true;
        trade.partner = trade_asked_;
        trade.version = 1 + unsigned(std::rand());
        if (link_->trace) link_->trace("trade open with " + trade.partner);
    } else {
        chat_lines.push_back({result < 6 ? why[result] : "交易失敗", ro::Rgba{255, 200, 120, 255}});
    }
}

RO_ONLINE_HANDLER(Online::on_zc_add_exchange_item) {
    using namespace ro::protocol;
    const auto offered = decode_trade_item(packet);
    if (offered.item.item_id == 0) trade.their_zeny = offered.zeny;
    else trade.theirs.push_back(offered.item);
    ++trade.version;
    if (link_->trace) link_->trace("partner offers " + std::to_string(offered.item.item_id));
}

RO_ONLINE_HANDLER(Online::on_zc_ack_add_exchange_item) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"", "對方超重", "交易已取消", "對方背包已滿", "超過可堆疊數量"};
    const auto added = decode_trade_added(packet);
    if (const auto it = trade.pending.find(added.index); it != trade.pending.end()) {
        const auto bag = inventory_.find(added.index);
        if (added.result == 0 && bag != inventory_.end()) {
            auto& offer = trade.offered[added.index];
            const auto amount = std::uint16_t(std::min<std::uint32_t>(it->second, bag->second.amount));
            const auto before = offer.item_id ? offer.amount : std::uint16_t(0);
            offer = bag->second;
            offer.amount = std::uint16_t(before + amount);
            if (bag->second.amount <= amount) inventory_.erase(bag);
            else bag->second.amount = std::uint16_t(bag->second.amount - amount);
            ++inventory_version_;
        }
        trade.pending.erase(it);
    }
    if (added.result != 0) {
        chat_lines.push_back({std::string("無法放上交易：") + (added.result < 5 ? why[added.result] : "原因不明"),
                              ro::Rgba{255, 120, 120, 255}});
    }
    ++trade.version;
}

RO_ONLINE_HANDLER(Online::on_zc_conclude_exchange_item) {
    using namespace ro::protocol;
    (decode_trade_byte(packet) == 0 ? trade.my_lock : trade.their_lock) = true;
    ++trade.version;
}

RO_ONLINE_HANDLER(Online::on_zc_cancel_exchange_item) {
    using namespace ro::protocol;
    trade = {};
    trade.version = 1 + unsigned(std::rand());
    chat_lines.push_back({"交易取消", ro::Rgba{255, 200, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_exec_exchange_item) {
    using namespace ro::protocol;
    const bool done = decode_trade_byte(packet) == 0;
    // Offered items already left the bag when they went on the
    // table (rathena removes them with pc_delitem type 1, no packet).
    trade = {};
    trade.version = 1 + unsigned(std::rand());
    chat_lines.push_back({done ? "交易完成" : "交易失敗",
                          done ? ro::Rgba{200, 255, 200, 255} : ro::Rgba{255, 120, 120, 255}});
    if (link_->trace) link_->trace(done ? "trade done" : "trade failed");
}

} // namespace client
