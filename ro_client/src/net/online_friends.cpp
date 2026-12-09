// Online packet handlers: 好友 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_friends_handlers().
#include "net/online.hpp"

namespace client {

void Online::register_friends_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_friends.cpp";
    RO_ONLINE_PACKET(table, zc_friends_list, on_zc_friends_list, here);
    RO_ONLINE_PACKET(table, zc_friends_state, on_zc_friends_state, here);
    RO_ONLINE_PACKET(table, zc_req_add_friends, on_zc_req_add_friends, here);
    RO_ONLINE_PACKET(table, zc_add_friends_list, on_zc_add_friends_list, here);
    RO_ONLINE_PACKET(table, zc_delete_friends, on_zc_delete_friends, here);
}

RO_ONLINE_HANDLER(Online::on_zc_friends_list) {
    using namespace ro::protocol;
    friends.friends.clear();
    for (const auto& entry : decode_friends(packet)) {
        friends.friends[entry.char_id] = {entry.account_id, entry.char_id, entry.name, false};
    }
    ++friends.version;
    if (link_->trace) link_->trace(std::to_string(friends.friends.size()) + " friends");
}

RO_ONLINE_HANDLER(Online::on_zc_friends_state) {
    using namespace ro::protocol;
    const auto state = decode_friend_state(packet);
    auto& entry = friends.friends[state.who.char_id];
    entry.account_id = state.who.account_id;
    entry.char_id = state.who.char_id;
    if (!state.who.name.empty()) entry.name = state.who.name;
    entry.online = state.online;
    ++friends.version;
    if (link_->trace) link_->trace("friend " + entry.name + (state.online ? " online" : " offline"));
}

RO_ONLINE_HANDLER(Online::on_zc_req_add_friends) {
    using namespace ro::protocol;
    friend_request = decode_friend_request(packet);
    if (link_->trace) link_->trace("friend request from " + friend_request->name);
}

RO_ONLINE_HANDLER(Online::on_zc_add_friends_list) {
    using namespace ro::protocol;
    const auto added = decode_friend_added(packet);
    static constexpr const char* why[]{"成為好友", "拒絕成為好友", "好友名單已滿", "的好友名單已滿"};
    const std::string message = added.result == 2 ? std::string("好友名單已滿")
                                                   : added.who.name + (added.result < 4 ? why[added.result] : "：加入好友失敗");
    chat_lines.push_back({message, added.result == 0 ? ro::Rgba{200, 220, 255, 255} : ro::Rgba{255, 120, 120, 255}});
    if (added.result == 0) {
        friends.friends[added.who.char_id] = {added.who.account_id, added.who.char_id, added.who.name, true};
        ++friends.version;
    }
    if (link_->trace) link_->trace("friend add " + added.who.name + " result " + std::to_string(added.result));
}

RO_ONLINE_HANDLER(Online::on_zc_delete_friends) {
    using namespace ro::protocol;
    const auto gone = decode_friend_removed(packet);
    if (const auto entry = friends.friends.find(gone.char_id); entry != friends.friends.end()) {
        chat_lines.push_back({entry->second.name + " 已不在好友名單", ro::Rgba{200, 220, 255, 255}});
        friends.friends.erase(entry);
    }
    ++friends.version;
    if (link_->trace) link_->trace("friend removed " + std::to_string(gone.char_id));
}

} // namespace client
