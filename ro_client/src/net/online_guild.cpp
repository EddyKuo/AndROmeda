// Online packet handlers: 公會 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_guild_handlers().
#include "net/online.hpp"
#include "ui/npc_markup.hpp"

namespace client {

void Online::register_guild_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_guild.cpp";
    RO_ONLINE_PACKET(table, zc_result_make_guild, on_zc_result_make_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_ban_guild, on_zc_ack_ban_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_disorganize_guild_result, on_zc_ack_disorganize_guild_result, here);
    RO_ONLINE_PACKET(table, zc_update_gdid, on_zc_update_gdid, here);
    RO_ONLINE_PACKET(table, zc_guild_info, on_zc_guild_info, here);
    RO_ONLINE_PACKET(table, zc_membermgr_info, on_zc_membermgr_info, here);
    RO_ONLINE_PACKET(table, zc_guild_emblem_img, on_zc_guild_emblem_img, here);
    RO_ONLINE_PACKET(table, zc_change_guild, on_zc_change_guild, here);
    RO_ONLINE_PACKET(table, zc_myguild_basic_info, on_zc_myguild_basic_info, here);
    RO_ONLINE_PACKET(table, zc_req_ally_guild, on_zc_req_ally_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_req_ally_guild, on_zc_ack_req_ally_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_req_hostile_guild, on_zc_ack_req_hostile_guild, here);
    RO_ONLINE_PACKET(table, zc_delete_related_guild, on_zc_delete_related_guild, here);
    RO_ONLINE_PACKET(table, zc_guild_skillinfo, on_zc_guild_skillinfo, here);
    RO_ONLINE_PACKET(table, zc_position_id_name_info, on_zc_position_id_name_info, here);
    RO_ONLINE_PACKET(table, zc_position_info, on_zc_position_info, here);
    RO_ONLINE_PACKET(table, zc_ack_change_guild_positioninfo, on_zc_position_info, here);
    RO_ONLINE_PACKET(table, zc_ack_req_change_members, on_zc_ack_req_change_members, here);
    RO_ONLINE_PACKET(table, zc_update_charstat, on_zc_update_charstat, here);
    RO_ONLINE_PACKET(table, zc_guild_notice, on_zc_guild_notice, here);
    RO_ONLINE_PACKET(table, zc_req_join_guild, on_zc_req_join_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_req_join_guild, on_zc_ack_req_join_guild, here);
    RO_ONLINE_PACKET(table, zc_ack_leave_guild, on_zc_ack_leave_guild, here);
    RO_ONLINE_PACKET(table, zc_guild_chat, on_zc_guild_chat, here);
}

RO_ONLINE_HANDLER(Online::on_zc_result_make_guild) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"公會建立了", "已經在公會裡", "公會名稱已經有人用了", "需要華麗金屬"};
    const auto result = packet.size() > 2 ? packet[2] : 0xff;
    chat_lines.push_back({result < 4 ? why[result] : "建立公會失敗",
                          result == 0 ? ro::Rgba{200, 255, 200, 255} : ro::Rgba{255, 120, 120, 255}});
    if (link_->trace) link_->trace("make guild result " + std::to_string(result));
}

RO_ONLINE_HANDLER(Online::on_zc_ack_ban_guild) {
    using namespace ro::protocol;
    if (packet.size() < 46) return;
    const auto char_id = std::uint32_t(packet[42] | packet[43] << 8 | packet[44] << 16 | std::uint32_t(packet[45]) << 24);
    if (char_id == ticket_.character.char_id) {
        drop_guild();
        chat_lines.push_back({"你被開除出公會了", ro::Rgba{255, 160, 120, 255}});
    } else if (const auto member = guild.members.find(char_id); member != guild.members.end()) {
        chat_lines.push_back({member->second.name + " 被開除出公會", ro::Rgba{200, 220, 255, 255}});
        guild.members.erase(member);
        ++guild.version;
    }
    if (link_->trace) link_->trace("guild expel " + std::to_string(char_id));
}

RO_ONLINE_HANDLER(Online::on_zc_ack_disorganize_guild_result) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"公會解散了", "公會名稱不對", "公會裡還有其他成員"};
    const auto result = packet.size() > 2 ? packet[2] : 0xff;
    chat_lines.push_back({result < 3 ? why[result] : "解散失敗", ro::Rgba{200, 220, 255, 255}});
    if (result == 0) drop_guild();
    if (link_->trace) link_->trace("break guild result " + std::to_string(result));
}

RO_ONLINE_HANDLER(Online::on_zc_update_gdid) {
    using namespace ro::protocol;
    const auto belong = decode_guild_belong(packet);
    // ZC_GUILD_INFO may come first on login and already set the ID:
    // ask for the members too when none are known yet.
    const bool fresh = guild.id != belong.guild_id || guild.members.empty();
    guild.id = belong.guild_id;
    guild.emblem = belong.emblem;
    guild.name = belong.name;
    guild.is_master = belong.is_master;
    ++guild.version;
    if (fresh) guild_refresh();
    if (link_->trace) link_->trace("guild " + belong.name + (belong.is_master ? " (master)" : ""));
}

RO_ONLINE_HANDLER(Online::on_zc_guild_info) {
    using namespace ro::protocol;
    const auto info = decode_guild_info(packet);
    // A new member gets no ZC_UPDATE_GDID: rathena's clif_guild_belonginfo
    // returns when guild_getposition does not find the member yet.
    if (!guild.id) guild.id = info.guild_id;
    // A new guild level brings a skill point: ask for the skills again.
    if (guild.level && info.level != guild.level && initialized_) {
        send(ro::protocol::encode_guild_info_request(3));
    }
    guild.level = info.level;
    guild.members_now = info.members;
    guild.members_max = info.max_members;
    guild.exp = info.exp;
    guild.max_exp = info.max_exp;
    guild.master = info.master;
    if (!info.name.empty()) guild.name = info.name;
    ++guild.version;
}

RO_ONLINE_HANDLER(Online::on_zc_membermgr_info) {
    using namespace ro::protocol;
    // After leaving, the server still sends the list once more.
    if (!guild.id) return;
    guild.members.clear();
    for (const auto& member : decode_guild_members(packet)) {
        guild.members[member.char_id] = {member.account_id, member.char_id, member.name, member.job, member.level,
                                         member.online, member.position};
    }
    ++guild.version;
    if (link_->trace) link_->trace(std::to_string(guild.members.size()) + " guild members");
}

RO_ONLINE_HANDLER(Online::on_zc_guild_emblem_img) {
    using namespace ro::protocol;
    const auto received = decode_guild_emblem(packet);
    auto& known = emblems[received.guild_id];
    known.asked = true;
    known.version = received.emblem;
    known.image = {};
    const auto bmp = ro::protocol::inflate_bytes(received.data, 64 * 1024);
    try {
        if (!bmp.empty()) {
            known.image.image = ro::read_bmp(std::as_bytes(std::span(bmp)), ro::BmpTransparency::magenta_key);
        }
    } catch (const std::exception& error) {
        if (link_->trace) link_->trace(std::string("emblem: ") + error.what());
    }
    if (received.guild_id == guild.id) guild.emblem = received.emblem, ++guild.version;
    ++emblems_version;
    if (link_->trace) {
        link_->trace("emblem of guild " + std::to_string(received.guild_id) + " version " +
                     std::to_string(received.emblem) + ", " + std::to_string(known.image.image.width) + "x" +
                     std::to_string(known.image.image.height));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_change_guild) {
    using namespace ro::protocol;
    const auto change = decode_guild_change(packet);
    if (const auto actor = actors_.find(change.account_id); actor != actors_.end()) {
        actor->second.info.guild_id = change.guild_id;
        actor->second.info.emblem = std::uint16_t(change.emblem);
    }
    if (change.account_id == this->self() && change.guild_id == guild.id) guild.emblem = change.emblem, ++guild.version;
    if (link_->trace) {
        link_->trace("unit " + std::to_string(change.account_id) + " guild " + std::to_string(change.guild_id) +
                     " emblem " + std::to_string(change.emblem));
    }
}

RO_ONLINE_HANDLER(Online::on_zc_myguild_basic_info) {
    using namespace ro::protocol;
    if (!guild.id) return;
    guild.relations.clear();
    for (const auto& relation : decode_guild_relations(packet)) {
        guild.relations.push_back({relation.relation, relation.guild_id, relation.name});
        if (link_->trace) {
            link_->trace(std::string(relation.relation ? "enemy guild " : "allied guild ") + relation.name);
        }
    }
    ++guild.version;
}

RO_ONLINE_HANDLER(Online::on_zc_req_ally_guild) {
    using namespace ro::protocol;
    ally_invite = decode_ally_invite(packet);
    if (link_->trace) link_->trace("alliance offer from " + ally_invite->guild);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_req_ally_guild) {
    using namespace ro::protocol;
    static const char* const why[] = {"已經是同盟了", "對方拒絕結盟", "結盟成功", "對方的同盟太多", "我方的同盟太多",
                                      "這裡不能結盟"};
    const auto flag = packet.size() >= 3 ? packet[2] : 0;
    chat_lines.push_back({flag < 6 ? why[flag] : "結盟失敗", ro::Rgba{200, 220, 255, 255}});
    if (link_->trace) link_->trace("alliance result " + std::to_string(flag));
}

RO_ONLINE_HANDLER(Online::on_zc_ack_req_hostile_guild) {
    using namespace ro::protocol;
    static const char* const why[] = {"已設為敵對公會", "敵對公會太多", "已經是敵對公會", "這裡不能設敵對"};
    const auto flag = packet.size() >= 3 ? packet[2] : 0;
    chat_lines.push_back({flag < 4 ? why[flag] : "設敵對失敗", ro::Rgba{200, 220, 255, 255}});
    if (link_->trace) link_->trace("enemy result " + std::to_string(flag));
}

RO_ONLINE_HANDLER(Online::on_zc_delete_related_guild) {
    using namespace ro::protocol;
    const auto id = packet.size() >= 10 ? std::uint32_t(packet[2] | packet[3] << 8 | packet[4] << 16 |
                                                        std::uint32_t(packet[5]) << 24)
                                        : 0u;
    const auto relation = packet.size() >= 10 ? packet[6] : 0;
    std::erase_if(guild.relations, [&](const auto& known) { return known.guild_id == id && known.relation == relation; });
    ++guild.version;
    chat_lines.push_back({relation ? "解除敵對" : "解除同盟", ro::Rgba{200, 220, 255, 255}});
    if (link_->trace) link_->trace("relation with guild " + std::to_string(id) + " removed");
}

RO_ONLINE_HANDLER(Online::on_zc_guild_skillinfo) {
    using namespace ro::protocol;
    if (!guild.id) return;
    const auto learned = decode_guild_skills(packet);
    guild.skill_points = learned.points;
    guild.skills.clear();
    for (const auto& skill : learned.skills) {
        GuildState::Skill known{skill.id, skill.level, 0, skill.upgradable, skill.name, skill.inf};
        if (const auto* info = db ? db->skill(skill.id) : nullptr) {
            if (!info->name.empty()) known.name = info->name;
            known.max_level = std::uint16_t(info->max_level);
        }
        guild.skills.push_back(std::move(known));
    }
    ++guild.version;
    if (link_->trace) {
        link_->trace(std::to_string(guild.skills.size()) + " guild skills, " + std::to_string(guild.skill_points) +
                     " points");
    }
}

RO_ONLINE_HANDLER(Online::on_zc_position_id_name_info) {
    using namespace ro::protocol;
    if (!guild.id) return;
    for (const auto& position : decode_guild_position_names(packet)) guild.positions[position.id].name = position.name;
    ++guild.version;
    if (link_->trace) link_->trace(std::to_string(guild.positions.size()) + " guild position names");
}

// zc_position_info, zc_ack_change_guild_positioninfo
RO_ONLINE_HANDLER(Online::on_zc_position_info) {
    using namespace ro::protocol;
    if (!guild.id) return;
    for (const auto& position : decode_guild_positions(packet)) {
        auto& known = guild.positions[position.id];
        known.mode = position.mode;
        known.pay_rate = position.pay_rate;
        if (packet[0] == 0x74) known.name = position.name;
        if (link_->trace && packet[0] == 0x74) {
            link_->trace("guild position " + std::to_string(position.id) + " " + position.name + " mode " +
                         std::to_string(position.mode) + " tax " + std::to_string(position.pay_rate));
        }
    }
    ++guild.version;
}

RO_ONLINE_HANDLER(Online::on_zc_ack_req_change_members) {
    using namespace ro::protocol;
    for (const auto& moved : decode_guild_member_positions(packet)) {
        if (const auto member = guild.members.find(moved.char_id); member != guild.members.end()) {
            member->second.position = moved.position;
        }
        if (link_->trace) {
            link_->trace("guild member " + std::to_string(moved.char_id) + " position " +
                         std::to_string(moved.position));
        }
    }
    ++guild.version;
}

RO_ONLINE_HANDLER(Online::on_zc_update_charstat) {
    using namespace ro::protocol;
    const auto state = decode_guild_member_state(packet);
    if (const auto member = guild.members.find(state.char_id); member != guild.members.end()) {
        member->second.online = state.online;
        ++guild.version;
    }
}

RO_ONLINE_HANDLER(Online::on_zc_guild_notice) {
    using namespace ro::protocol;
    auto [subject, notice] = decode_guild_notice(packet);
    guild.notice_subject = std::move(subject);
    guild.notice = std::move(notice);
    ++guild.version;
    if (!guild.notice_subject.empty()) {
        chat_lines.push_back({"[公會公告] " + guild.notice_subject + (guild.notice.empty() ? "" : "：" + guild.notice),
                              ro::Rgba{180, 255, 180, 255}});
    }
    if (link_->trace) link_->trace("guild notice: " + guild.notice_subject + " / " + guild.notice);
}

RO_ONLINE_HANDLER(Online::on_zc_req_join_guild) {
    using namespace ro::protocol;
    guild_invite = decode_guild_invite(packet);
    if (link_->trace) link_->trace("guild invitation from " + guild_invite->name);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_req_join_guild) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"對方已經在公會裡", "對方拒絕加入", "對方加入了公會", "公會人數已滿"};
    const auto result = packet.size() > 2 ? packet[2] : 0xff;
    chat_lines.push_back({result < 4 ? why[result] : "邀請失敗", ro::Rgba{200, 220, 255, 255}});
    if (result == 2) guild_refresh();
    if (link_->trace) link_->trace("guild invite result " + std::to_string(result));
}

RO_ONLINE_HANDLER(Online::on_zc_ack_leave_guild) {
    using namespace ro::protocol;
    const auto char_id = packet.size() >= 6 ? std::uint32_t(packet[2] | packet[3] << 8 | packet[4] << 16 |
                                                            std::uint32_t(packet[5]) << 24)
                                            : 0u;
    if (char_id == ticket_.character.char_id) {
        drop_guild();
        chat_lines.push_back({"離開了公會", ro::Rgba{200, 220, 255, 255}});
    } else if (const auto member = guild.members.find(char_id); member != guild.members.end()) {
        chat_lines.push_back({member->second.name + " 離開了公會", ro::Rgba{200, 220, 255, 255}});
        guild.members.erase(member);
        ++guild.version;
    }
    if (link_->trace) link_->trace("guild leave " + std::to_string(char_id));
}

RO_ONLINE_HANDLER(Online::on_zc_guild_chat) {
    using namespace ro::protocol;
    if (packet.size() > 4) {
        std::string line(reinterpret_cast<const char*>(packet.data()) + 4, packet.size() - 4);
        if (const auto end = line.find('\0'); end != std::string::npos) line.resize(end);
        chat_lines.push_back({npc_markup::chat_line(line, false, window_data.item_name), ro::Rgba{180, 255, 180, 255},
                              chat_filter::guild});
        if (link_->trace) link_->trace("guild chat: " + line);
    }
}

} // namespace client
