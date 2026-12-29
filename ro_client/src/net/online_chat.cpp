// Online packet handlers: 聊天、密語、系統訊息、聊天室 (refactor stage B). The cases were moved
// unchanged out of the switch in Online::handle(); a `break` that left the
// switch is now `return`. Registered in register_chat_handlers().
#include "net/online.hpp"
#include "locale/fallback_names.hpp"
#include "ui/npc_markup.hpp"
#include "ui/text_colour.hpp"

namespace client {

void Online::register_chat_handlers(Dispatcher& table) {
    using namespace ro::protocol;
    constexpr const char* here = "online_chat.cpp";
    RO_ONLINE_PACKET(table, zc_room_newentry, on_zc_room_newentry, here);
    RO_ONLINE_PACKET(table, zc_change_chatroom, on_zc_room_newentry, here);
    RO_ONLINE_PACKET(table, zc_destroy_room, on_zc_destroy_room, here);
    RO_ONLINE_PACKET(table, zc_ack_create_chatroom, on_zc_ack_create_chatroom, here);
    RO_ONLINE_PACKET(table, zc_refuse_enter_room, on_zc_refuse_enter_room, here);
    RO_ONLINE_PACKET(table, zc_enter_room, on_zc_enter_room, here);
    RO_ONLINE_PACKET(table, zc_member_newentry, on_zc_member_newentry, here);
    RO_ONLINE_PACKET(table, zc_member_exit, on_zc_member_newentry, here);
    RO_ONLINE_PACKET(table, zc_role_change, on_zc_member_newentry, here);
    RO_ONLINE_PACKET(table, zc_notify_chat, on_zc_notify_chat, here);
    RO_ONLINE_PACKET(table, zc_notify_playerchat, on_zc_notify_chat, here);
    RO_ONLINE_PACKET(table, zc_broadcast, on_zc_notify_chat, here);
    RO_ONLINE_PACKET(table, zc_broadcast2, on_zc_notify_chat, here);
    RO_ONLINE_PACKET(table, zc_npc_chat, on_zc_notify_chat, here);
    RO_ONLINE_PACKET(table, zc_whisper, on_zc_whisper, here);
    RO_ONLINE_PACKET(table, zc_ack_whisper, on_zc_ack_whisper, here);
    RO_ONLINE_PACKET(table, zc_msg, on_zc_msg, here);
    RO_ONLINE_PACKET(table, zc_msg_color, on_zc_msg, here);
}

// zc_room_newentry, zc_change_chatroom
RO_ONLINE_HANDLER(Online::on_zc_room_newentry) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    auto sign = decode_chatroom(packet);
    // twro-text-all: an NPC's waitingroom title (rathena scripts) in Chinese.
    if (twro_text && sign.owner != self) sign.title = twro_text->chat(sign.title);
    if (sign.owner == self && room.id == own_room) room.id = sign.id;
    if (sign.id == room.id) {
        room.title = sign.title;
        room.limit = sign.limit;
        ++room.version;
    }
    room_signs[sign.owner] = std::move(sign);
}

RO_ONLINE_HANDLER(Online::on_zc_destroy_room) {
    using namespace ro::protocol;
    const auto id = decode_chatroom_value(packet);
    std::erase_if(room_signs, [id](const auto& entry) { return entry.second.id == id; });
    // Members leave through ZC_MEMBER_EXIT; this also comes when the
    // owner changes (rathena chat_changechatowner -> clif_clearchat).
}

RO_ONLINE_HANDLER(Online::on_zc_ack_create_chatroom) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    static constexpr const char* why[]{"", "聊天室數量已達上限", "已經有同樣的聊天室"};
    const auto flag = decode_chatroom_value(packet);
    if (flag == 0) {
        room.id = own_room;
        room.members = {{ticket_.character.name, true}};
        room_signs[self] = {self, own_room, room.limit, 1, 1, room.title};
        ++room.version;
    }
    if (flag != 0) chat_lines.push_back({flag < 3 ? why[flag] : "無法建立聊天室", ro::Rgba{255, 120, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_refuse_enter_room) {
    using namespace ro::protocol;
    static constexpr const char* why[]{"聊天室已滿", "密碼錯誤", "被踢出過", "", "Zeny 不足", "等級太低",
                                       "等級太高", "職業不符"};
    const auto result = decode_chatroom_value(packet);
    if (feed) tap().room_refused(int(result));
    if (result != 3) chat_lines.push_back({std::string("無法進入聊天室：") + (result < 8 ? why[result] : "原因不明"),
                                           ro::Rgba{255, 120, 120, 255}});
}

RO_ONLINE_HANDLER(Online::on_zc_enter_room) {
    using namespace ro::protocol;
    auto entered = decode_chatroom_entered(packet);
    room.id = entered.id;
    room.members = std::move(entered.members);
    for (const auto& [owner, sign] : room_signs) {
        if (sign.id == room.id) {
            room.title = sign.title;
            room.limit = sign.limit;
        }
    }
    ++room.version;
    if (link_->trace) link_->trace("entered room " + std::to_string(room.id) + " with " + std::to_string(room.members.size()));
}

// zc_member_newentry, zc_member_exit, zc_role_change
RO_ONLINE_HANDLER(Online::on_zc_member_newentry) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    const auto change = decode_chatroom_member(packet);
    const auto kind = packet_id(packet);
    if (kind == zc_member_newentry) {
        room.members.push_back({change.name, false});
        chat_lines.push_back({change.name + " 進入聊天室", ro::Rgba{200, 220, 255, 255}});
    } else if (kind == zc_member_exit) {
        if (change.name == ticket_.character.name) {
            leave_room();
            if (link_->trace) link_->trace("left room");
            return;
        } else {
            std::erase_if(room.members, [&](const auto& member) { return member.name == change.name; });
            chat_lines.push_back({change.name + (change.kicked ? " 被踢出聊天室" : " 離開聊天室"),
                                  ro::Rgba{200, 220, 255, 255}});
        }
    } else {
        for (auto& member : room.members) {
            if (member.name == change.name) member.owner = change.owner;
        }
        if (change.name == ticket_.character.name) {
            if (change.owner) {
                room_signs[self] = {self, room.id, room.limit, std::uint16_t(room.members.size()), 1, room.title};
            } else {
                room_signs.erase(self);
            }
        }
        if (change.owner) chat_lines.push_back({change.name + " 成為聊天室房主", ro::Rgba{200, 220, 255, 255}});
    }
    if (const auto own = room_signs.find(self); own != room_signs.end()) {
        own->second.users = std::uint16_t(room.members.size());
    }
    ++room.version;
    if (link_->trace) link_->trace("room member " + change.name);
}

// zc_notify_chat, zc_notify_playerchat, zc_broadcast, zc_broadcast2, zc_npc_chat
RO_ONLINE_HANDLER(Online::on_zc_notify_chat) {
    using namespace ro::protocol;
    const auto self = ticket_.login.account_id;
    auto line = decode_chat(packet);
    const auto kind = packet_id(packet);
    ro::Rgba color{255, 255, 255, 255};
    // ChatBox.FILTER (chat_tabs.hpp): players' talk is PUBLIC_CHAT,
    // server messages and announcements PUBLIC_LOG.
    int filter = kind == zc_notify_chat ? chat_filter::public_chat : chat_filter::public_log;
    if (kind == zc_notify_playerchat) {
        // The echo of the hero's own chat, or a server message
        // (rathena clif_displaymessage uses the same packet).
        const auto own = ticket_.character.name + " : ";
        if (line.text.starts_with(own)) {
            line.id = self;
            color = {200, 255, 200, 255};
            filter = chat_filter::public_chat;
        } else {
            color = {170, 215, 255, 255};
        }
    } else if (kind == zc_broadcast) {
        color = {255, 240, 120, 255};
        // rathena prefixes "blue" for blue announcements (intif_broadcast BC_BLUE).
        if (line.text.starts_with("blue")) {
            line.text.erase(0, 4);
            color = {140, 200, 255, 255};
        } else if (line.text.starts_with("ssss")) {
            // BC_WOE (rathena clif.cpp:6734-6735, "the client recognizes it
            // as a WoE broadcast"): roBrowserLegacy MapEngine/Main.js:628-630
            // strips it and shows the rest in #FFFF00. The Chinese lookup
            // below sees the stripped text.
            line.text.erase(0, 4);
            color = {255, 255, 0, 255};
        }
    } else if ((kind == zc_broadcast2 || kind == zc_npc_chat) && line.color) {
        // Server colours are for the official light chat box (text_colour.hpp).
        color = text_colour::readable_on_dark(
            {std::uint8_t(line.color >> 16), std::uint8_t(line.color >> 8), std::uint8_t(line.color), 255});
    }
    // twro-text-all: npctalk, announcements, dispbottom and the server's own
    // messages in Chinese (TwroText::chat); the hero's own words stay.
    if (twro_text && line.id != self) {
        const auto chinese = twro_text->chat(line.text);
        // Note what stayed English, but not what players say: public chat
        // from a player's account id (rathena NPC ids start at START_NPC_NUM
        // 110000000, npc.hpp; monsters and other units below it but above
        // the account ids) is left out.
        const bool from_player = kind == zc_notify_chat && line.id < 100000000;
        if (chinese == line.text && !from_player) twro_text->note_missing("chat", line.text, world.name);
        line.text = chinese;
    }
    // Item links by name; colour codes and tags of the server's and the NPCs' own lines are not shown.
    line.text = npc_markup::chat_line(line.text, line.id != self && !(kind == zc_notify_chat && line.id < 100000000),
                                      window_data.item_name);
    chat_lines.push_back({line.text, color, filter});
    if (line.id && kind != zc_broadcast2) speech[line.id] = {line.text, 0};
    if (link_->trace) link_->trace("chat: " + line.text);
}

RO_ONLINE_HANDLER(Online::on_zc_whisper) {
    using namespace ro::protocol;
    const auto heard = decode_whisper(packet);
    if (!partials.takes_whisper_from(heard.from)) { // partials / ui-polish: else in the whisper box
        chat_lines.push_back({"（來自 " + heard.from + "）：" +
                                  npc_markup::chat_line(heard.text, false, window_data.item_name),
                              ro::Rgba{255, 220, 120, 255},
                              chat_filter::whisper});
    }
    if (link_->trace) link_->trace("whisper from " + heard.from + ": " + heard.text);
}

RO_ONLINE_HANDLER(Online::on_zc_ack_whisper) {
    using namespace ro::protocol;
    // rathena clif_wis_end: 1 not online, 2 ignored, 3 everyone ignored.
    const auto result = decode_whisper_result(packet);
    static const char* const why[] = {"", "對方不在線上", "對方拒絕你的悄悄話", "對方拒絕所有悄悄話"};
    if (result) {
        chat_lines.push_back({std::string("悄悄話沒有送出：") + (result < 4 ? why[result] : "原因不明"),
                              ro::Rgba{255, 120, 120, 255}});
    }
    if (link_->trace) link_->trace("whisper result " + std::to_string(result));
}

// zc_msg, zc_msg_color
RO_ONLINE_HANDLER(Online::on_zc_msg) {
    using namespace ro::protocol;
    const auto msg = decode_table_message(packet);
    const auto text = msg.id < messages.size() ? messages[msg.id] : fallback_names::message(msg.id);
    const ro::Rgba color = msg.color ? text_colour::readable_on_dark({std::uint8_t(msg.color >> 16),
                                                                     std::uint8_t(msg.color >> 8),
                                                                     std::uint8_t(msg.color), 255})
                                     : ro::Rgba{170, 215, 255, 255};
    chat_lines.push_back({text, color});
    if (link_->trace) link_->trace("msg " + std::to_string(msg.id) + ": " + text);
}

} // namespace client
