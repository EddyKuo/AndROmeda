// Online packet handlers: 隊伍 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_party_handlers().
#include "net/online.hpp"
#include "ro/packets_gen.hpp"
#include "ui/npc_markup.hpp"

namespace client {

void Online::register_party_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_party.cpp";
    RO_ONLINE_PACKET(table, zc_ack_make_group, on_zc_ack_make_group, here);
    RO_ONLINE_PACKET(table, zc_group_list, on_zc_group_list, here);
    RO_ONLINE_PACKET(table, zc_add_member_to_group, on_zc_add_member_to_group, here);
    RO_ONLINE_PACKET(table, zc_delete_member_from_group, on_zc_delete_member_from_group, here);
    RO_ONLINE_PACKET(table, zc_notify_hp_to_groupm, on_zc_notify_hp_to_groupm, here);
    constexpr auto zc_notify_memberinfo_to_groupm = gen::ZcNotifyMemberinfoToGroupm::id;
    RO_ONLINE_PACKET(table, zc_notify_memberinfo_to_groupm, on_zc_notify_memberinfo_to_groupm, here);
    RO_ONLINE_PACKET(table, zc_party_join_req, on_zc_party_join_req, here);
    RO_ONLINE_PACKET(table, zc_party_join_req_ack, on_zc_party_join_req_ack, here);
    RO_ONLINE_PACKET(table, zc_notify_chat_party, on_zc_notify_chat_party, here);
    RO_ONLINE_PACKET(table, zc_notify_position_to_groupm, on_zc_notify_position_to_groupm, here);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_make_group) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"隊伍建立了", "隊名已經有人用了", "已經在隊伍裡", "這張地圖不能組隊"};
    const auto result = decode_party_made(packet);
    if (feed) tap().party_made(int(result));
    chat_lines.push_back({result < 4 ? why[result] : "建立隊伍失敗",
                          result == 0 ? ro::Rgba{200, 255, 200, 255} : ro::Rgba{255, 120, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_group_list) {
    using namespace ro::protocol;
    auto list = decode_party_list(packet);
    party.name = list.name;
    party_invite.reset(); // whichever it was, it cannot be accepted any more
    std::map<std::uint32_t, PartyState::Member> members;
    for (auto& info : list.members) {
        auto& member = members[info.account_id];
        if (const auto old = party.members.find(info.account_id); old != party.members.end()) member = old->second;
        member.info = std::move(info);
    }
    party.members = std::move(members);
    ++party.version;
    if (link_->trace) link_->trace("party " + party.name + " with " + std::to_string(party.members.size()));
}

RO_ONLINE_HANDLER(Online::on_zc_add_member_to_group) {
    using namespace ro::protocol;
    auto [info, name] = decode_party_member(packet);
    if (info.x != 0xffff && info.y != 0xffff) party_spots[info.account_id] = {info.x, info.y};
    party.name = name;
    auto& member = party.members[info.account_id];
    member.info = std::move(info);
    ++party.version;
}

RO_ONLINE_HANDLER(Online::on_zc_delete_member_from_group) {
    using namespace ro::protocol;
    const auto left = decode_party_left(packet);
    const auto told = social::party_exit(left.name, left.result);
    chat_lines.push_back({told.line, told.gone ? ro::Rgba{200, 255, 200, 255} : ro::Rgba{255, 120, 120, 255}});
    if (!told.gone) return; // refused: everybody is still in the party
    if (left.account_id == ticket_.login.account_id) {
        party = {};
        social.party_options = {};
        party.version = 1 + unsigned(std::rand());
    } else {
        party.members.erase(left.account_id);
        ++party.version;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_notify_hp_to_groupm) {
    using namespace ro::protocol;
    const auto hp = decode_party_hp(packet);
    if (const auto it = party.members.find(hp.account_id); it != party.members.end()) {
        it->second.hp = hp.hp;
        it->second.max_hp = hp.max_hp;
        ++party.version;
    }
}

// rathena clif_party_job_and_level: a member changed job or level.
RO_ONLINE_HANDLER(Online::on_zc_notify_memberinfo_to_groupm) {
    using namespace ro::protocol;
    const auto told = gen::decode_as<gen::ZcNotifyMemberinfoToGroupm>(packet);
    if (const auto it = party.members.find(told.aid); it != party.members.end()) {
        it->second.info.job = std::uint16_t(told.job);
        it->second.info.level = std::uint16_t(told.level);
        ++party.version;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_party_join_req) {
    using namespace ro::protocol;
    party_invite = decode_party_invite(packet);
    if (link_->trace) link_->trace("party invitation from " + party_invite->party_name);
}

RO_ONLINE_HANDLER(Online::on_zc_party_join_req_ack) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"已經在別的隊伍", "拒絕了邀請",   "加入了隊伍", "隊伍已滿",
                                       "同帳號已有角色在隊伍裡", "不接受組隊邀請", "不明錯誤",
                                       "不在線上或不存在", "這張地圖不能組隊", "這張地圖不能加入隊伍",
                                       "副本中不能邀請或退出"};
    const auto answer = decode_party_invite_result(packet);
    if (feed) tap().party_answer(answer.name, int(answer.result));
    chat_lines.push_back({answer.name + "：" + (answer.result < 11 ? why[answer.result] : "邀請失敗"),
                          answer.result == 2 ? ro::Rgba{200, 255, 200, 255} : ro::Rgba{255, 200, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_notify_chat_party) {
    using namespace ro::protocol;
    auto line = decode_party_chat(packet);
    chat_lines.push_back({npc_markup::chat_line(line.text, false, window_data.item_name), ro::Rgba{255, 200, 220, 255},
                          chat_filter::party});
}

RO_ONLINE_HANDLER(Online::on_zc_notify_position_to_groupm) {
    using namespace ro::protocol;
    const auto where = decode_party_position(packet);
    // rathena clif_party_xy_remove: -1, -1 when the member leaves this map.
    if (where.x == 0xffff || where.y == 0xffff) party_spots.erase(where.account_id);
    else party_spots[where.account_id] = {where.x, where.y};
}

} // namespace client
