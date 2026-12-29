#include "ro/protocol.hpp"
#include "ro/grf.hpp" // cp949_to_utf8
#include "ro/packets_gen.hpp"

#include <zlib.h>
#include <algorithm>
#include <cctype>
#include <cstring>
#include <format>

namespace ro::protocol {
namespace {

void require_size(std::span<const std::uint8_t> packet, std::size_t size, const char* what) {
    if (packet.size() < size) {
        throw ProtocolError(std::format("{}: {} bytes, expected at least {}", what, packet.size(), size));
    }
}

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint16_t(p[at] | (p[at + 1] << 8));
}

std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(p[at]) | std::uint32_t(p[at + 1]) << 8 | std::uint32_t(p[at + 2]) << 16 |
           std::uint32_t(p[at + 3]) << 24;
}

std::int64_t i64(std::span<const std::uint8_t> p, std::size_t at) {
    return std::int64_t(std::uint64_t(u32(p, at)) | std::uint64_t(u32(p, at + 4)) << 32);
}

// A fixed-size, NUL-padded string field.
std::string text(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    const auto* begin = reinterpret_cast<const char*>(p.data() + at);
    return {begin, std::find(begin, begin + size, '\0')};
}

// Network-order IPv4 address: a.b.c.d in byte order.
std::string ip(std::span<const std::uint8_t> p, std::size_t at) {
    return std::format("{}.{}.{}.{}", p[at], p[at + 1], p[at + 2], p[at + 3]);
}

class Writer {
public:
    explicit Writer(std::size_t size) : bytes_(size) {}
    Writer& u8(std::size_t at, std::uint8_t value) {
        bytes_.at(at) = value;
        return *this;
    }
    Writer& u16(std::size_t at, std::uint16_t value) {
        u8(at, std::uint8_t(value));
        return u8(at + 1, std::uint8_t(value >> 8));
    }
    Writer& u32(std::size_t at, std::uint32_t value) {
        u16(at, std::uint16_t(value));
        return u16(at + 2, std::uint16_t(value >> 16));
    }
    // Copies at most size - 1 bytes so the field stays NUL-terminated.
    Writer& text(std::size_t at, std::size_t size, std::string_view value) {
        if (value.size() >= size) throw ProtocolError(std::format("Text longer than {} bytes", size - 1));
        std::copy(value.begin(), value.end(), bytes_.begin() + std::ptrdiff_t(at));
        return *this;
    }
    Bytes take() { return std::move(bytes_); }

private:
    Bytes bytes_;
};

} // namespace

std::size_t PacketLengths::load_text(std::string_view source) {
    std::size_t count = 0;
    std::size_t line_start = 0;
    while (line_start < source.size()) {
        auto line_end = source.find('\n', line_start);
        if (line_end == std::string_view::npos) line_end = source.size();
        const auto line = source.substr(line_start, line_end - line_start);
        line_start = line_end + 1;
        // Only assignment and table lines: comments also mention IDs. A line
        // that starts with 0x is the generated table's "0xID LENGTH"
        // (protocol/packet_lengths_20260219.txt, tools/datagen/gen_packet_lengths.py).
        const auto first = line.find_first_not_of(" \t");
        const bool plain = first != std::string_view::npos && line.substr(first, 2) == "0x";
        if (!plain && line.find("length_list[") == std::string_view::npos &&
            line.find("packetLen(") == std::string_view::npos) {
            continue;
        }
        const auto hex = line.find("0x");
        if (hex == std::string_view::npos) continue;
        std::size_t at = hex + 2;
        std::uint32_t id = 0;
        std::size_t digits = 0;
        while (at < line.size() && std::isxdigit(static_cast<unsigned char>(line[at]))) {
            const char c = char(std::tolower(static_cast<unsigned char>(line[at])));
            id = id * 16 + std::uint32_t(c <= '9' ? c - '0' : c - 'a' + 10);
            ++at;
            ++digits;
        }
        if (digits == 0 || digits > 4) continue;
        // The length is the next integer after the ID.
        while (at < line.size() && line[at] != '-' && !std::isdigit(static_cast<unsigned char>(line[at]))) ++at;
        if (at >= line.size()) continue;
        const bool negative = line[at] == '-';
        if (negative) ++at;
        int length = 0;
        bool any = false;
        while (at < line.size() && std::isdigit(static_cast<unsigned char>(line[at]))) {
            length = length * 10 + (line[at] - '0');
            ++at;
            any = true;
        }
        if (!any) continue;
        set(std::uint16_t(id), negative ? -length : length);
        ++count;
    }
    return count;
}

std::optional<int> PacketLengths::length(std::uint16_t id) const {
    const auto found = lengths_.find(id);
    if (found == lengths_.end()) return std::nullopt;
    return found->second;
}

void add_known_lengths(PacketLengths& lengths) {
    // Fixed lengths from the packet document; -1 = length at offset 2.
    constexpr std::pair<std::uint16_t, int> known[]{
        {ca_login, 55},           {ac_accept_login, -1},  {ac_refuse_login, 26},     {sc_notify_ban, 3},
        {ch_enter, 17},           {hc_accept_enter2, -1}, {hc_accept_enter, -1},     {hc_refuse_enter, 3},
        {hc_charlist_notify, 6},  {hc_block_character, -1}, {hc_second_passwd_login, 12}, {ch_select_char, 3},
        {0x0b72, -1}, {0x09a1, 2}, // final-polish: HC_ACK_CHARINFO_PER_PAGE, CH_CHARLIST_REQ (char_list_pages.cpp)
        {0x7f00, -1}, // ZC_ROSERVER_BOSS_MARKS: ro_server only, not in rathena's packet table (boss55)
        {hc_notify_zonesvr, 156}, {hc_notify_accessible_mapname, -1}, {ch_ping, 6}, {cz_enter, 23},
        {zc_aid, 6},              {zc_refuse_enter, 23},  {zc_accept_enter, 13},     {zc_npcack_mapmove, 22},
        {cz_notify_actorinit, 2}, {cz_request_time, 6},   {zc_notify_time, 6},
        {cz_request_move, 5},     {zc_notify_playermove, 12}, {zc_stopmove, 10},     {zc_notify_vanish, 7},
        {zc_change_direction, 9}, {zc_par_change, 8},     {zc_unit_idle, -1},        {zc_unit_spawn, -1},
        {zc_unit_walking, -1},    {zc_hp_info, 14},
        {cz_request_act, 7},      {cz_cancel_lockon, 2},   {zc_notify_act, 34},       {zc_attack_failure_for_distance, 16},
        {zc_attack_range, 4},     {cz_restart, 3},        {zc_restart_ack, 3},
        {zc_ack_touseskill, 14},  {zc_item_entry, 19},    {zc_item_fall_entry, 24},  {zc_item_disappear, 6},
        {cz_item_pickup, 6},      {zc_item_pickup_ack, 70},
        {zc_inventory_start, -1}, {zc_inventory_itemlist_normal, -1}, {zc_inventory_itemlist_equip, -1},
        {zc_inventory_end, 4},    {zc_item_throw_ack, 6},  {zc_delete_item_from_body, 8},
        {cz_use_item, 8},         {zc_use_item_ack, 15},
        {zc_longpar_change, 8},   {zc_longlongpar_change, 12}, {zc_status, 44},       {zc_status_change, 5},
        {zc_couplestatus, 14},    {cz_status_change, 5},  {zc_status_change_ack, 6}, {zc_notify_effect, 10},
        {zc_skillinfo_list, -1},  {zc_add_skill, 39},     {zc_skillinfo_update, 11}, {zc_skillinfo_update2, 15},
        {zc_skillinfo_delete, 4}, {cz_upgrade_skill, 4},  {cz_use_skill, 10},        {cz_use_skill_ground, 10},
        {zc_useskill_ack, 29},    {zc_notify_skill, 33},  {zc_use_skill, 17},        {zc_notify_groundskill, 18},
        {zc_skill_postdelay, 8},  {zc_dispel, 6},         {zc_recovery, 8},
        {zc_combodelay, 10},
        {cz_request_chat, -1},    {zc_notify_chat, -1},   {zc_notify_playerchat, -1}, {cz_whisper, -1},
        {zc_whisper, -1},         {zc_ack_whisper, 7},    {zc_broadcast, -1},        {zc_broadcast2, -1},
        {zc_npc_chat, -1},        {zc_msg, 4},            {zc_msg_color, 8},
        {cz_contact_npc, 7},      {zc_say_dialog, -1},    {zc_wait_dialog, 6},       {zc_close_dialog, 6},
        {zc_menu_list, -1},       {cz_choose_menu, 7},    {cz_req_next_script, 6},   {zc_open_editdlg, 6},
        {cz_input_editdlg, 10},   {cz_close_dialog, 6},   {zc_open_editdlgstr, 6},   {cz_input_editdlgstr, -1},
        {zc_clear_dialog, 6},
        {cz_req_wear_equip, 8},   {zc_req_wear_equip_ack, 11}, {cz_req_takeoff_equip, 4}, {zc_req_takeoff_equip_ack, 9},
        {zc_equip_arrow, 4},      {zc_sprite_change, 15},      {cz_item_throw, 6},
        {zc_resurrection, 8},      {zc_shortcut_key_list, 271}, {cz_shortcut_key_change, 13},
        {cz_shortcutkeybar_rotate, 5},
        {zc_select_dealtype, 6},  {cz_ack_select_dealtype, 7}, {zc_pc_purchase_itemlist, -1}, {zc_pc_sell_itemlist, -1},
        {cz_pc_purchase_itemlist, -1}, {cz_pc_sell_itemlist, -1}, {zc_pc_purchase_result, 3}, {zc_pc_sell_result, 3},
        {cz_req_emotion, 3},      {zc_emotion, 7},
        {cz_move_item_to_store, 8}, {cz_move_item_from_store, 8}, {cz_close_store, 2}, {zc_add_item_to_store, 58},
        {zc_delete_item_from_store, 8}, {zc_notify_storeitem_countinfo, 6}, {zc_close_store, 2},
        {cz_make_group2, 28},     {cz_party_join_req, 26}, {cz_party_join_req_ack, 7}, {cz_req_leave_group, 2},
        {cz_req_expel_group_member, 30}, {cz_request_chat_party, -1}, {zc_ack_make_group, 3},
        {zc_party_join_req, 30},  {zc_party_join_req_ack, 30}, {zc_add_member_to_group, 89}, {zc_group_list, -1},
        {zc_delete_member_from_group, 31}, {zc_notify_hp_to_groupm, 14}, {zc_notify_position_to_groupm, 10},
        {zc_notify_chat_party, -1}, {zc_party_option, 8},
        {cz_req_exchange_item, 6}, {cz_ack_exchange_item, 3}, {cz_add_exchange_item, 8},
        {cz_conclude_exchange_item, 2}, {cz_cancel_exchange_item, 2}, {cz_exec_exchange_item, 2},
        {zc_req_exchange_item, 32}, {zc_ack_exchange_item, 9}, {zc_add_exchange_item, 62},
        {zc_ack_add_exchange_item, 5}, {zc_conclude_exchange_item, 3}, {zc_cancel_exchange_item, 2},
        {zc_exec_exchange_item, 3}, {zc_show_image, 67}, {zc_compass, 23},
        {cz_create_chatroom, -1}, {cz_req_enter_room, 14}, {cz_exit_room, 2}, {zc_ack_create_chatroom, 3},
        {cz_change_chatroom, -1}, {cz_req_role_change, 30}, {cz_req_expel_member, 26},
        {cz_add_friends, 26},     {cz_delete_friends, 10}, {cz_ack_req_add_friends, 14}, {zc_friends_list, -1},
        {zc_friends_state, 35},   {zc_req_add_friends, 34}, {zc_add_friends_list, 36}, {zc_delete_friends, 10},
        {cz_move_item_from_body_to_cart, 8}, {cz_move_item_from_cart_to_body, 8}, {zc_notify_cartitem_countinfo, 14},
        {zc_delete_item_from_cart, 8}, {zc_cartoff, 2}, {zc_ack_additem_to_cart, 3}, {zc_add_item_to_cart, 58},
        {cz_req_openstore2, -1}, {cz_req_closestore, 2}, {cz_req_buy_frommc, 6}, {cz_pc_purchase_itemlist_frommc2, -1},
        {zc_openstore, 4}, {zc_store_entry, 86}, {zc_disappear_entry, 6}, {zc_pc_purchase_result_frommc, 7},
        {zc_deleteitem_from_mcstore2, 18}, {zc_ack_openstore2, 3}, {zc_pc_purchase_itemlist_frommc, -1},
        {zc_pc_purchase_myitemlist, -1},
        {zc_open_buying_store, 3}, {cz_req_open_buying_store, -1}, {zc_failed_open_buying_store, 8},
        {zc_myitemlist_buying_store, -1}, {zc_buying_store_entry, 86}, {cz_req_close_buying_store, 2},
        {zc_disappear_buying_store_entry, 6}, {cz_req_click_to_buying_store, 6}, {zc_ack_itemlist_buying_store, -1},
        {cz_req_trade_buying_store, -1}, {zc_failed_trade_buying_store_to_buyer, 4}, {zc_item_delete_buying_store, 10},
        {zc_failed_trade_buying_store_to_seller, 8}, {zc_update_item_from_buying_store2, 24},
        {cz_search_store_info, -1}, {zc_search_store_info_failed, 3}, {cz_search_store_info_next_page, 2},
        {zc_open_search_store_info, 5}, {cz_close_search_store_info, 2}, {cz_ssilist_item_click, 14},
        {zc_ssilist_item_click_ack, 6}, {zc_search_store_info_ack, -1},
        {cz_req_change_memberpos, -1}, {zc_ack_req_change_members, -1}, {zc_position_info, -1},
        {cz_reg_change_guild_positioninfo, -1}, {zc_guild_skillinfo, -1},
        {zc_myguild_basic_info, -1}, {cz_req_guild_emblem_img, 6}, {zc_guild_emblem_img, -1},
        {cz_register_guild_emblem_img, -1}, {zc_change_guild, 14},
        {zc_notify_effect2, 10}, {zc_notify_effect3, 18}, {zc_spirits, 8}, {zc_spirits2, 8}, {zc_skill_entry5, 23}, {zc_skill_disappear, 6}, {zc_update_mapinfo, 24}, {cz_req_ally_guild, 14}, {zc_req_ally_guild, 30}, {cz_ally_guild, 10},
        {zc_ack_req_ally_guild, 3}, {cz_req_hostile_guild, 6}, {zc_ack_req_hostile_guild, 3},
        {cz_req_delete_related_guild, 10}, {zc_delete_related_guild, 10}, {zc_position_id_name_info, -1}, {zc_ack_change_guild_positioninfo, -1},
        {0x0229, 15}, {zc_msg_state_change, 9}, {zc_msg_state_change2, 29}, {zc_efst_set_enter, 28}, {cz_reqname, 6}, {zc_ack_reqnameall2, 106}, {0x0128, 8}, {0x0129, 8}, {cz_req_ban_guild, 54}, {cz_guild_notice, 186}, {zc_ack_ban_guild, 46}, {cz_req_disorganize_guild, 42}, {zc_ack_disorganize_guild_result, 6}, {cz_req_guild_menu, 6}, {cz_req_leave_guild, 54}, {cz_req_make_guild, 30}, {cz_join_guild, 10},
        {cz_guild_chat, -1}, {cz_req_join_guild2, 26}, {zc_result_make_guild, 3}, {zc_ack_req_join_guild, 3},
        {zc_req_join_guild, 30}, {zc_guild_notice, 182}, {zc_guild_chat, -1}, {zc_update_charstat, 20},
        {zc_update_gdid, 47}, {zc_ack_leave_guild, 46}, {zc_guild_info, 118}, {zc_membermgr_info, -1},
        {zc_room_newentry, -1},   {zc_destroy_room, 6},   {zc_refuse_enter_room, 3}, {zc_enter_room, -1},
        {zc_member_newentry, 28}, {zc_member_exit, 29},   {zc_change_chatroom, -1}, {zc_role_change, 30},
    };
    for (const auto& [id, length] : known) lengths.set(id, length);
}

void PacketReader::feed(std::span<const std::uint8_t> bytes) {
    // Drop consumed bytes before growing the buffer.
    if (offset_ > 0 && offset_ >= buffer_.size() / 2) {
        buffer_.erase(buffer_.begin(), buffer_.begin() + std::ptrdiff_t(offset_));
        offset_ = 0;
    }
    buffer_.insert(buffer_.end(), bytes.begin(), bytes.end());
}

std::optional<Bytes> PacketReader::take(std::size_t n) {
    if (buffered() < n) return std::nullopt;
    Bytes out(buffer_.begin() + std::ptrdiff_t(offset_), buffer_.begin() + std::ptrdiff_t(offset_ + n));
    offset_ += n;
    return out;
}

std::optional<Bytes> PacketReader::next() {
    if (buffered() < 2) return std::nullopt;
    const std::span<const std::uint8_t> rest(buffer_.data() + offset_, buffered());
    const auto id = u16(rest, 0);
    const auto length = lengths_->length(id);
    if (!length) throw ProtocolError(std::format("Unknown packet 0x{:04x} ({} bytes buffered)", id, rest.size()));
    std::size_t size = 0;
    if (*length < 0) {
        if (rest.size() < 4) return std::nullopt;
        size = u16(rest, 2);
        if (size < 4) throw ProtocolError(std::format("Packet 0x{:04x} declares length {}", id, size));
    } else {
        size = std::size_t(*length);
        if (size < 2) throw ProtocolError(std::format("Packet 0x{:04x} has table length {}", id, size));
    }
    return take(size);
}

std::uint16_t packet_id(std::span<const std::uint8_t> packet) {
    require_size(packet, 2, "packet");
    return u16(packet, 0);
}

// Layouts of the login, char, map-enter, move and chat packets below come
// from protocol/packets.yaml through the generated codecs (packets_gen.hpp);
// these functions only map them to the client's types.

Bytes encode_login(std::string_view user, std::string_view password, std::uint32_t version, std::uint8_t client_type) {
    return gen::encode(gen::CaLogin{version, std::string(user), std::string(password), client_type});
}

LoginAccepted decode_login_accepted(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::AcAcceptLogin>(p);
    LoginAccepted login{in.login_id1, in.aid, in.login_id2, in.sex, {}, in.token};
    for (const auto& s : in.char_servers) login.servers.push_back({s.ip, s.port, s.name, s.users});
    return login;
}

std::uint32_t decode_login_refused(std::span<const std::uint8_t> p) {
    return gen::decode_as<gen::AcRefuseLogin>(p).error;
}

std::uint8_t decode_result_byte(std::span<const std::uint8_t> p) {
    require_size(p, 3, "result packet");
    return p[2];
}

Bytes encode_char_enter(const LoginAccepted& login) {
    gen::ChEnter out;
    out.aid = login.account_id;
    out.login_id1 = login.login_id1;
    out.login_id2 = login.login_id2;
    out.sex = login.sex;
    return gen::encode(out);
}

std::vector<CharacterInfo> decode_character_list(std::span<const std::uint8_t> p) {
    std::vector<CharacterInfo> list;
    for (const auto& c : gen::decode_as<gen::HcAcceptEnter>(p).characters) {
        CharacterInfo info{c.gid, c.name, c.char_num, std::uint16_t(c.job), std::uint16_t(c.level), c.hp, c.maxhp,
                           c.map_name, c.sex, std::uint16_t(c.speed), {}};
        info.base_exp = c.exp;
        info.zeny = c.money;
        info.job_exp = c.jobexp;
        info.job_level = c.joblevel;
        info.status_point = c.jobpoint;
        info.sp = c.sp;
        info.max_sp = c.maxsp;
        info.skill_point = c.sppoint;
        info.stats = {c.str, c.agi, c.vit, c.int_, c.dex, c.luk};
        info.option = std::uint32_t(c.effectstate);
        // accessory is the lower headgear, accessory2 the top, accessory3 the
        // middle; robePalette holds the robe (rathena/src/common/packets.hpp).
        info.look = {info.job, std::uint16_t(c.head), std::uint16_t(c.weapon), std::uint16_t(c.shield),
                     std::uint16_t(c.accessory2), std::uint16_t(c.accessory3), std::uint16_t(c.accessory),
                     std::uint16_t(c.robe_palette), std::uint16_t(c.headpalette), std::uint16_t(c.bodypalette), info.sex};
        list.push_back(std::move(info));
    }
    return list;
}

PincodeState decode_pincode_state(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::HcSecondPasswdLogin>(p);
    return {in.seed, in.aid, in.result};
}

Bytes encode_select_char(std::uint8_t slot) { return gen::encode(gen::ChSelectChar{slot}); }

Bytes encode_char_ping(std::uint32_t account_id) { return gen::encode(gen::Ping{account_id}); }

ZoneServer decode_zone_server(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::HcNotifyZonesvr>(p);
    return {in.cid, in.mapname, in.ip, in.port};
}

Bytes encode_map_enter(std::uint32_t account_id, std::uint32_t char_id, std::uint32_t login_id1,
                       std::uint32_t client_tick, std::uint8_t sex) {
    if (sex > 1) throw ProtocolError("CZ_ENTER sex must be 0 or 1");
    // rathena reads the tick at 14, Hercules at 18: both get it (header comment).
    return gen::encode(gen::CzEnter2{account_id, char_id, login_id1, client_tick, client_tick, sex});
}

Bytes encode_map_enter(const LoginAccepted& login, std::uint32_t char_id, std::uint32_t client_tick) {
    return encode_map_enter(login.account_id, char_id, login.login_id1, client_tick, login.sex);
}

MapAccepted decode_map_accepted(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::ZcAcceptEnter>(p);
    return {in.start_time, in.pos_dir.x, in.pos_dir.y, in.pos_dir.dir};
}

MapMove decode_map_move(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::ZcNpcackMapmove>(p);
    return {in.map_name, in.x, in.y};
}

std::uint32_t decode_account_id(std::span<const std::uint8_t> p) { return gen::decode_as<gen::ZcAid>(p).aid; }

Bytes encode_actor_init() { return gen::encode(gen::CzNotifyActorinit{}); }

Bytes encode_request_time(std::uint32_t client_tick) { return gen::encode(gen::CzRequestTime2{client_tick}); }

std::uint32_t decode_server_time(std::span<const std::uint8_t> p) { return gen::decode_as<gen::ZcNotifyTime>(p).time; }

namespace {

Cell cell_at(std::span<const std::uint8_t> p, std::size_t at) {
    // WBUFPOS: x>>2, (x<<6)|((y>>4)&0x3f), (y<<4)|dir.
    return {std::uint16_t((p[at] << 2) | (p[at + 1] >> 6)), std::uint16_t(((p[at + 1] & 0x3f) << 4) | (p[at + 2] >> 4))};
}

// WBUFPOS2 (rathena/src/map/clif.cpp): two cells in 6 bytes.
std::pair<Cell, Cell> move_at(std::span<const std::uint8_t> p, std::size_t at) {
    const Cell from{std::uint16_t((p[at] << 2) | (p[at + 1] >> 6)),
                    std::uint16_t(((p[at + 1] & 0x3f) << 4) | (p[at + 2] >> 4))};
    const Cell to{std::uint16_t(((p[at + 2] & 0x0f) << 6) | (p[at + 3] >> 2)),
                  std::uint16_t(((p[at + 3] & 0x03) << 8) | p[at + 4])};
    return {from, to};
}

} // namespace

Bytes encode_attack(std::uint32_t target, bool continuous) {
    Writer writer(7);
    writer.u16(0, cz_request_act).u32(2, target).u8(6, continuous ? dmg_repeat : dmg_normal);
    return writer.take();
}

Bytes encode_sit(bool sit) {
    Writer writer(7);
    writer.u16(0, cz_request_act).u32(2, 0).u8(6, sit ? dmg_sit_down : dmg_stand_up);
    return writer.take();
}

SkillFailure decode_skill_failure(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_ACK_TOUSESKILL");
    return {u16(p, 2), std::int32_t(u32(p, 4)), u32(p, 8), p[13]};
}

Bytes encode_stop_attack() {
    Writer writer(2);
    writer.u16(0, cz_cancel_lockon);
    return writer.take();
}

Bytes encode_restart(std::uint8_t type) {
    Writer writer(3);
    writer.u16(0, cz_restart).u8(2, type);
    return writer.take();
}

Damage decode_damage(std::span<const std::uint8_t> p) {
    require_size(p, 34, "ZC_NOTIFY_ACT");
    Damage damage;
    damage.source = u32(p, 2);
    damage.target = u32(p, 6);
    damage.start_time = u32(p, 10);
    damage.attack_motion_ms = std::int32_t(u32(p, 14));
    damage.damage_motion_ms = std::int32_t(u32(p, 18));
    damage.damage = std::int32_t(u32(p, 22));
    damage.sp_damage = p[26] != 0;
    damage.hits = std::int16_t(u16(p, 27));
    damage.type = p[29];
    damage.left_damage = std::int32_t(u32(p, 30));
    return damage;
}

AttackOutOfRange decode_attack_out_of_range(std::span<const std::uint8_t> p) {
    require_size(p, 16, "ZC_ATTACK_FAILURE_FOR_DISTANCE");
    return {u32(p, 2), {u16(p, 6), u16(p, 8)}, {u16(p, 10), u16(p, 12)}, std::int16_t(u16(p, 14))};
}

std::int16_t decode_attack_range(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_ATTACK_RANGE");
    return std::int16_t(u16(p, 2));
}

GroundItem decode_ground_item(std::span<const std::uint8_t> p) {
    GroundItem item;
    switch (packet_id(p)) {
    case zc_item_entry:
        require_size(p, 19, "ZC_ITEM_ENTRY");
        item.id = u32(p, 2);
        item.item_id = u32(p, 6);
        item.identified = p[10] != 0;
        item.at = {u16(p, 11), u16(p, 13)};
        item.amount = u16(p, 15);
        item.sub_x = p[17];
        item.sub_y = p[18];
        break;
    case zc_item_fall_entry:
        // type (2 bytes) sits between the item ID and identified.
        require_size(p, 24, "ZC_ITEM_FALL_ENTRY");
        item.id = u32(p, 2);
        item.item_id = u32(p, 6);
        item.identified = p[12] != 0;
        item.at = {u16(p, 13), u16(p, 15)};
        item.sub_x = p[17];
        item.sub_y = p[18];
        item.amount = u16(p, 19);
        item.dropped = true;
        break;
    default: throw ProtocolError(std::format("0x{:04x} is not a ground item", packet_id(p)));
    }
    return item;
}

std::uint32_t decode_item_disappear(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_ITEM_DISAPPEAR");
    return u32(p, 2);
}

Bytes encode_pickup(std::uint32_t ground_id) {
    Writer writer(6);
    writer.u16(0, cz_item_pickup).u32(2, ground_id);
    return writer.take();
}

namespace {

// EQUIPSLOTINFO at PACKETVER 20260219: four uint32 cards
// (rathena/src/map/packets_struct.hpp; filled by clif_addcards).
void read_cards(std::span<const std::uint8_t> p, std::size_t at, InventoryItem& item) {
    for (std::size_t c = 0; c < 4; ++c) item.cards[c] = u32(p, at + 4 * c);
}

// struct ItemOptions option_data[MAX_ITEM_OPTIONS]: index.W value.W param.B
// (clif_add_random_options). count: EQUIPITEM_INFO's option_count, or the
// options in use for packets without one.
void read_options(std::span<const std::uint8_t> p, std::size_t at, InventoryItem& item, int count = -1) {
    int used = 0;
    for (std::size_t o = 0; o < item.options.size(); ++o) {
        auto& option = item.options[o];
        option.index = std::int16_t(u16(p, at + 5 * o));
        option.value = std::int16_t(u16(p, at + 5 * o + 2));
        option.param = p[at + 5 * o + 4];
        if (option.index) ++used;
    }
    // review ro_core#39: option_count comes from the packet (0-255); the
    // array holds MAX_ITEM_OPTIONS = 5 (rathena common/mmo.hpp).
    item.option_count = std::uint8_t(std::clamp(count >= 0 ? count : used, 0, int(item.options.size())));
}

// review ro_core#10: a variable-length client packet must fit its 16-bit
// length, and rathena clif.cpp clif_parse drops the connection when that
// length is above 32768. header: the bytes before the entries.
constexpr std::size_t max_client_packet = 32768;
void require_fits(std::size_t header, std::size_t count, std::size_t entry, const char* what) {
    if (count > (max_client_packet - header) / entry) {
        throw ProtocolError(std::format("{}: {} entries do not fit in one packet", what, count));
    }
}

} // namespace

PickupResult decode_pickup_result(std::span<const std::uint8_t> p) {
    require_size(p, 70, "ZC_ITEM_PICKUP_ACK");
    PickupResult got{u16(p, 2), u16(p, 4), u32(p, 6), p[10] != 0, u32(p, 28), p[32], p[33]};
    // The rest as rathena clif_additem fills it (protocol.hpp).
    auto& item = got.item;
    item.damaged = p[11] != 0;
    read_cards(p, 12, item);
    item.expire_time = std::int32_t(u32(p, 34));
    item.bind_on_equip = u16(p, 38);
    read_options(p, 40, item);
    item.favorite = p[65] != 0;
    item.look = u16(p, 66);
    item.refine = p[68];
    item.grade = p[69];
    return got;
}

InventoryItem PickupResult::as_item() const {
    InventoryItem out = item;
    out.index = inventory_index;
    out.item_id = item_id;
    out.type = type;
    out.amount = amount;
    out.location = location;
    out.wear_state = 0;
    out.identified = identified;
    out.equipment = location != 0;
    return out;
}

InventoryList decode_inventory_list(std::span<const std::uint8_t> p) {
    const auto id = packet_id(p);
    const bool equip = id == zc_inventory_itemlist_equip;
    if (!equip && id != zc_inventory_itemlist_normal) {
        throw ProtocolError(std::format("0x{:04x} is not an inventory list", id));
    }
    require_size(p, 5, "inventory list");
    const std::size_t length = u16(p, 2), entry = equip ? 68 : 34;
    if (length < 5 || length > p.size() || (length - 5) % entry) {
        throw ProtocolError(std::format("inventory list length {} does not hold whole entries", length));
    }
    InventoryList list;
    list.inventory_type = p[4];
    for (std::size_t at = 5; at < length; at += entry) {
        InventoryItem item;
        item.index = u16(p, at);
        item.item_id = u32(p, at + 2);
        item.type = p[at + 6];
        item.equipment = equip;
        if (equip) {
            // One of each; flag bit 0 is IsIdentified (EQUIPITEM_INFO).
            item.amount = 1;
            // EQUIPITEM_INFO at 20260219 (68 bytes): location 7, WearState 11,
            // slot 15, HireExpireDate 31, bindOnEquipType 35,
            // wItemSpriteNumber 37, option_count 39, option_data 40,
            // RefiningLevel 65, grade 66, Flag 67 (IsIdentified, IsDamaged,
            // PlaceETCTab).
            item.location = u32(p, at + 7);
            item.wear_state = u32(p, at + 11);
            read_cards(p, at + 15, item);
            item.expire_time = std::int32_t(u32(p, at + 31));
            item.bind_on_equip = u16(p, at + 35);
            item.look = u16(p, at + 37);
            read_options(p, at + 40, item, p[at + 39]);
            item.refine = p[at + 65];
            item.grade = p[at + 66];
            item.identified = (p[at + 67] & 1) != 0;
            item.damaged = (p[at + 67] & 2) != 0;
            item.place_etc_tab = (p[at + 67] & 4) != 0;
        } else {
            // NORMALITEM_INFO at 20260219 (34 bytes): count 7, WearState 9,
            // slot 13, HireExpireDate 29, Flag 33 (IsIdentified, PlaceETCTab).
            item.amount = u16(p, at + 7);
            // WearState here is where the item can be worn, not where it is:
            // rathena clif.cpp clif_item_normal fills it with id->equip. The
            // ammo actually worn comes in the ZC_EQUIP_ARROW that
            // clif_inventorylist sends right after this list (cr-1205 P2).
            item.location = u32(p, at + 9);
            item.wear_state = 0;
            read_cards(p, at + 13, item);
            item.expire_time = std::int32_t(u32(p, at + 29));
            item.identified = (p[at + 33] & 1) != 0;
            item.place_etc_tab = (p[at + 33] & 2) != 0;
        }
        list.items.push_back(item);
    }
    return list;
}

ItemRemoved decode_item_removed(std::span<const std::uint8_t> p) {
    switch (packet_id(p)) {
    case zc_item_throw_ack: require_size(p, 6, "ZC_ITEM_THROW_ACK"); return {u16(p, 2), u16(p, 4)};
    case zc_delete_item_from_body: require_size(p, 8, "ZC_DELETE_ITEM_FROM_BODY"); return {u16(p, 4), u16(p, 6)};
    default: throw ProtocolError(std::format("0x{:04x} does not remove an item", packet_id(p)));
    }
}

Bytes encode_use_item(std::uint16_t index, std::uint32_t target) {
    Writer writer(8);
    writer.u16(0, cz_use_item).u16(2, index).u32(4, target);
    return writer.take();
}

UseItemResult decode_use_item_result(std::span<const std::uint8_t> p) {
    require_size(p, 15, "ZC_USE_ITEM_ACK");
    return {u16(p, 2), u32(p, 4), u32(p, 8), u16(p, 12), p[14] != 0};
}

HpInfo decode_hp_info(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_HP_INFO");
    return {u32(p, 2), std::int32_t(u32(p, 6)), std::int32_t(u32(p, 10))};
}

namespace {

// A last letter that is cut short counts as valid with `cut` set.
bool valid_utf8(std::string_view text, bool cut = false) {
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        std::size_t extra = 0;
        if (c < 0x80) extra = 0;
        else if ((c & 0xe0) == 0xc0) extra = 1;
        else if ((c & 0xf0) == 0xe0) extra = 2;
        else if ((c & 0xf8) == 0xf0) extra = 3;
        else return false;
        for (std::size_t k = 1; k <= extra; ++k) {
            if (i + k >= text.size()) return cut;
            if ((static_cast<unsigned char>(text[i + k]) & 0xc0) != 0x80) return false;
        }
        i += extra + 1;
    }
    return true;
}

} // namespace

std::string readable_text(std::string raw) {
    if (valid_utf8(raw, true)) return raw;
    if (auto korean = cp949_to_utf8(raw)) return std::move(*korean);
    std::string latin;
    for (const char c : raw) {
        const auto b = static_cast<unsigned char>(c);
        if (b < 0x80) latin += c;
        else latin += {char(0xc0 | b >> 6), char(0x80 | (b & 0x3f))};
    }
    return latin;
}

std::string display_name(std::string_view raw) {
    std::string name(raw.substr(0, raw.find('#')));
    if (valid_utf8(name)) return name;
    for (auto& c : name) {
        if (static_cast<unsigned char>(c) >= 0x80) c = '?';
    }
    return name;
}

Bytes encode_request_move(Cell target) { return gen::encode(gen::CzRequestMove2{{target.x, target.y, 0}}); }

Bytes encode_change_direction(std::uint8_t head_dir, unsigned server_direction) {
    return gen::encode(gen::CzChangeDirection{head_dir, std::uint8_t(server_direction % 8)});
}

Move decode_player_move(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::ZcNotifyPlayermove>(p);
    const auto& m = in.move_data;
    return {in.move_start_time, {m.x0, m.y0}, {m.x1, m.y1}};
}

Stop decode_stop_move(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::ZcStopmove>(p);
    return {in.aid, {in.x, in.y}};
}

Vanish decode_vanish(std::span<const std::uint8_t> p) {
    const auto in = gen::decode_as<gen::ZcNotifyVanish>(p);
    return {in.gid, in.type};
}

DirectionChange decode_change_direction(std::span<const std::uint8_t> p) {
    require_size(p, 9, "ZC_CHANGE_DIRECTION");
    return {u32(p, 2), u16(p, 6), p[8]};
}

ParameterChange decode_parameter(std::span<const std::uint8_t> p) {
    switch (packet_id(p)) {
    case zc_par_change:
    case zc_longpar_change: require_size(p, 8, "ZC_PAR_CHANGE"); return {u16(p, 2), std::int32_t(u32(p, 4))};
    case zc_longlongpar_change:
        require_size(p, 12, "ZC_LONGLONGPAR_CHANGE");
        return {u16(p, 2), std::int64_t(std::uint64_t(u32(p, 4)) | std::uint64_t(u32(p, 8)) << 32)};
    case zc_status_change: require_size(p, 5, "ZC_STATUS_CHANGE"); return {u16(p, 2), p[4]};
    default: throw ProtocolError(std::format("0x{:04x} is not a parameter change", packet_id(p)));
    }
}

StatusSummary decode_status(std::span<const std::uint8_t> p) {
    // PACKET_ZC_STATUS compiled at 20260219: point 2, str/standardStr 4/5 ...
    // luk 14/15, then 14 int16 values from offset 16.
    require_size(p, 44, "ZC_STATUS");
    StatusSummary s;
    s.points = std::int16_t(u16(p, 2));
    for (int i = 0; i < 6; ++i) {
        s.stats[i] = p[4 + 2 * i];
        s.costs[i] = p[5 + 2 * i];
    }
    const auto v = [&](std::size_t at) { return std::int16_t(u16(p, at)); };
    s.atk = v(16), s.atk_bonus = v(18), s.matk_max = v(20), s.matk_min = v(22), s.def = v(24), s.def_bonus = v(26);
    s.mdef = v(28), s.mdef_bonus = v(30), s.hit = v(32), s.flee = v(34), s.flee_bonus = v(36), s.critical = v(38);
    s.aspd = v(40), s.aspd_bonus = v(42);
    return s;
}

CoupleStatus decode_couple_status(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_COUPLESTATUS");
    return {u32(p, 2), std::int32_t(u32(p, 6)), std::int32_t(u32(p, 10))};
}

Bytes encode_status_up(std::uint16_t id, std::uint8_t amount) {
    Writer writer(5);
    writer.u16(0, cz_status_change).u16(2, id).u8(4, amount);
    return writer.take();
}

StatusUpResult decode_status_up_result(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_STATUS_CHANGE_ACK");
    return {u16(p, 2), p[4] != 0, p[5]};
}

namespace {
constexpr std::size_t skilldata_size = 37;
SkillEntry skill_at(std::span<const std::uint8_t> p, std::size_t at) {
    // SKILLDATA: id 0, inf 2, level 6, sp 8, range2 10, name 12 (24), upFlag 36.
    return {u16(p, at), u32(p, at + 2), u16(p, at + 6), u16(p, at + 8), u16(p, at + 10), text(p, at + 12, 24),
            p[at + 36] != 0};
}
} // namespace

std::vector<SkillEntry> decode_skill_list(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_SKILLINFO_LIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    if ((length - 4) % skilldata_size) throw ProtocolError("ZC_SKILLINFO_LIST length is not whole entries");
    std::vector<SkillEntry> skills;
    for (std::size_t at = 4; at + skilldata_size <= length; at += skilldata_size) skills.push_back(skill_at(p, at));
    return skills;
}

SkillEntry decode_skill_entry(std::span<const std::uint8_t> p) {
    switch (packet_id(p)) {
    case zc_add_skill: require_size(p, 39, "ZC_ADD_SKILL"); return skill_at(p, 2);
    case zc_skillinfo_update2:
        require_size(p, 15, "ZC_SKILLINFO_UPDATE2");
        return {u16(p, 2), u32(p, 4), u16(p, 8), u16(p, 10), u16(p, 12), {}, p[14] != 0};
    case zc_skillinfo_update:
        require_size(p, 11, "ZC_SKILLINFO_UPDATE");
        return {u16(p, 2), 0, u16(p, 4), u16(p, 6), u16(p, 8), {}, p[10] != 0};
    default: throw ProtocolError(std::format("0x{:04x} is not a skill entry", packet_id(p)));
    }
}

std::uint16_t decode_skill_delete(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_SKILLINFO_DELETE");
    return u16(p, 2);
}

Bytes encode_upgrade_skill(std::uint16_t skill) { return Writer(4).u16(0, cz_upgrade_skill).u16(2, skill).take(); }

Bytes encode_use_skill(std::uint16_t level, std::uint16_t skill, std::uint32_t target) {
    return Writer(10).u16(0, cz_use_skill).u16(2, level).u16(4, skill).u32(6, target).take();
}

Bytes encode_use_skill_ground(std::uint16_t level, std::uint16_t skill, Cell at) {
    return Writer(10)
        .u16(0, cz_use_skill_ground)
        .u16(2, level)
        .u16(4, skill)
        .u16(6, at.x)
        .u16(8, at.y)
        .take();
}

SkillCast decode_skill_cast(std::span<const std::uint8_t> p) {
    // srcId 2, dstId 6, x 10, y 12, skillId 14, element 16, delayTime 20.
    require_size(p, 29, "ZC_USESKILL_ACK");
    return {u32(p, 2), u32(p, 6), {u16(p, 10), u16(p, 12)}, u16(p, 14), u32(p, 16), u32(p, 20)};
}

SkillHit decode_skill_hit(std::span<const std::uint8_t> p) {
    require_size(p, 33, "ZC_NOTIFY_SKILL");
    return {u16(p, 2), u32(p, 4), u32(p, 8), u32(p, 12), std::int32_t(u32(p, 16)), std::int32_t(u32(p, 20)),
            std::int32_t(u32(p, 24)), std::int16_t(u16(p, 28)), std::int16_t(u16(p, 30)), p[32]};
}

SkillUsed decode_skill_used(std::span<const std::uint8_t> p) {
    require_size(p, 17, "ZC_USE_SKILL");
    return {u16(p, 2), std::int32_t(u32(p, 4)), u32(p, 8), u32(p, 12), p[16] != 0};
}

GroundSkill decode_ground_skill(std::span<const std::uint8_t> p) {
    require_size(p, 18, "ZC_NOTIFY_GROUNDSKILL");
    return {u16(p, 2), u32(p, 4), std::int16_t(u16(p, 8)), {u16(p, 10), u16(p, 12)}};
}

SkillDelay decode_skill_delay(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_SKILL_POSTDELAY");
    return {u16(p, 2), u32(p, 4)};
}

ComboDelay decode_combo_delay(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_COMBODELAY");
    return {u32(p, 2), u32(p, 6)};
}

std::uint32_t decode_dispel(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_DISPEL");
    return u32(p, 2);
}

Recovery decode_recovery(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_RECOVERY");
    return {u16(p, 2), std::int32_t(u32(p, 4))};
}

namespace {
// Bytes from at to the packet's end (its length field) or the first NUL.
std::string tail_text(std::span<const std::uint8_t> p, std::size_t at) {
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    if (at >= length) return {};
    return text(p, at, length - at);
}
std::uint32_t bgr_to_rgb(std::uint32_t c) { return (c & 0xff) << 16 | (c & 0xff00) | (c >> 16 & 0xff); }
} // namespace

Bytes encode_chat(std::string_view name, std::string_view message) {
    std::string line = std::string(name) + " : " + std::string(message);
    if (line.size() > 255) line.resize(255); // CHAT_SIZE_MAX (rathena map.hpp) without the NUL
    return gen::encode(gen::CzRequestChat{std::move(line)});
}

Bytes encode_whisper(std::string_view to, std::string_view message) {
    const std::string body(message.substr(0, 255));
    const auto size = 28 + body.size() + 1;
    Writer writer(size);
    writer.u16(0, cz_whisper).u16(2, std::uint16_t(size)).text(4, 24, to);
    for (std::size_t i = 0; i < body.size(); ++i) writer.u8(28 + i, std::uint8_t(body[i]));
    return writer.take();
}

ChatLine decode_chat(std::span<const std::uint8_t> p) {
    require_size(p, 4, "chat");
    switch (packet_id(p)) {
    case zc_notify_chat: {
        auto in = gen::decode_as<gen::ZcNotifyChat>(p);
        return {in.gid, readable_text(std::move(in.message)), 0};
    }
    case zc_notify_playerchat: return {0, readable_text(gen::decode_as<gen::ZcNotifyPlayerchat>(p).message), 0};
    case zc_broadcast: return {0, readable_text(tail_text(p, 4)), 0};
    case zc_broadcast2: require_size(p, 16, "ZC_BROADCAST2"); return {0, readable_text(tail_text(p, 16)), u32(p, 4) & 0xffffff};
    case zc_npc_chat: require_size(p, 12, "ZC_NPC_CHAT"); return {u32(p, 4), readable_text(tail_text(p, 12)), bgr_to_rgb(u32(p, 8))};
    default: throw ProtocolError(std::format("0x{:04x} is not a chat packet", packet_id(p)));
    }
}

Whisper decode_whisper(std::span<const std::uint8_t> p) {
    require_size(p, 33, "ZC_WHISPER");
    return {u32(p, 4), text(p, 8, 24), tail_text(p, 33), p[32] != 0};
}

std::uint8_t decode_whisper_result(std::span<const std::uint8_t> p) {
    require_size(p, 7, "ZC_ACK_WHISPER");
    return p[2];
}

TableMessage decode_table_message(std::span<const std::uint8_t> p) {
    if (packet_id(p) == zc_msg_color) {
        require_size(p, 8, "ZC_MSG_COLOR");
        return {u16(p, 2), bgr_to_rgb(u32(p, 4))};
    }
    require_size(p, 4, "ZC_MSG");
    return {u16(p, 2), 0};
}

Bytes encode_wear_equip(std::uint16_t index, std::uint32_t location) {
    return Writer(8).u16(0, cz_req_wear_equip).u16(2, index).u32(4, location).take();
}
Bytes encode_takeoff_equip(std::uint16_t index) { return Writer(4).u16(0, cz_req_takeoff_equip).u16(2, index).take(); }
Bytes encode_drop_item(std::uint16_t index, std::uint16_t amount) {
    return Writer(6).u16(0, cz_item_throw).u16(2, index).u16(4, amount).take();
}

WearResult decode_wear_result(std::span<const std::uint8_t> p) {
    require_size(p, 11, "ZC_REQ_WEAR_EQUIP_ACK");
    return {u16(p, 2), u32(p, 4), u16(p, 8), p[10]};
}
TakeoffResult decode_takeoff_result(std::span<const std::uint8_t> p) {
    require_size(p, 9, "ZC_REQ_TAKEOFF_EQUIP_ACK");
    return {u16(p, 2), u32(p, 4), p[8] == 0};
}
std::uint16_t decode_equip_arrow(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_EQUIP_ARROW");
    return u16(p, 2);
}

SpriteChange decode_sprite_change(std::span<const std::uint8_t> p) {
    require_size(p, 15, "ZC_SPRITE_CHANGE");
    return {u32(p, 2), p[6], u32(p, 7), u32(p, 11)};
}

bool apply_sprite_change(Look& look, const SpriteChange& c) {
    switch (c.type) {
    case 0: look.job = std::uint16_t(c.value); return true;           // LOOK_BASE
    case 1: look.hair = std::uint16_t(c.value); return true;          // LOOK_HAIR
    case 2: look.weapon = c.value; look.shield = c.value2; return true; // LOOK_WEAPON (+ shield)
    case 3: look.head_bottom = std::uint16_t(c.value); return true;   // LOOK_HEAD_BOTTOM
    case 4: look.head_top = std::uint16_t(c.value); return true;      // LOOK_HEAD_TOP
    case 5: look.head_mid = std::uint16_t(c.value); return true;      // LOOK_HEAD_MID
    case 6: look.hair_palette = std::uint16_t(c.value); return true;  // LOOK_HAIR_COLOR
    case 7: look.body_palette = std::uint16_t(c.value); return true;  // LOOK_CLOTHES_COLOR
    case 8: look.shield = c.value; return true;                       // LOOK_SHIELD
    case 12: look.robe = std::uint16_t(c.value); return true;         // LOOK_ROBE
    default: return false;
    }
}

std::uint32_t decode_resurrection(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_RESURRECTION");
    return u32(p, 2);
}

HotkeyList decode_hotkey_list(std::span<const std::uint8_t> p) {
    require_size(p, 5 + hotkeys_per_tab * 7, "ZC_SHORTCUT_KEY_LIST");
    HotkeyList list{p[2], u16(p, 3), {}};
    for (std::size_t i = 0; i < hotkeys_per_tab; ++i) {
        const auto at = 5 + i * 7;
        list.keys.push_back({p[at] != 0, u32(p, at + 1), u16(p, at + 5)});
    }
    return list;
}

Bytes encode_hotkey_change(std::uint16_t tab, std::uint16_t index, const Hotkey& key) {
    return Writer(13)
        .u16(0, cz_shortcut_key_change)
        .u16(2, tab)
        .u16(4, index)
        .u8(6, key.skill ? 1 : 0)
        .u32(7, key.id)
        .u16(11, key.count)
        .take();
}

Bytes encode_hotkey_row(std::uint16_t tab, std::uint8_t row) {
    return Writer(5).u16(0, cz_shortcutkeybar_rotate).u16(2, tab).u8(4, row).take();
}

Bytes encode_storage_put(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, cz_move_item_to_store).u16(2, index).u32(4, amount).take();
}
Bytes encode_storage_take(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, cz_move_item_from_store).u16(2, index).u32(4, amount).take();
}
Bytes encode_storage_close() { return Writer(2).u16(0, cz_close_store).take(); }

InventoryItem decode_storage_added(std::span<const std::uint8_t> p) {
    require_size(p, 58, "ZC_ADD_ITEM_TO_STORE");
    InventoryItem item;
    item.index = u16(p, 2);
    item.amount = std::uint16_t(std::min<std::uint32_t>(u32(p, 4), 0xffff));
    item.item_id = u32(p, 8);
    item.type = p[12];
    item.identified = p[13] != 0;
    // PACKET_ZC_ADD_ITEM_TO_STORE / _TO_CART (0x0b44 / 0x0b45, the same
    // layout): damaged 14, slot 15, option_data 31, refine 56, grade 57.
    item.damaged = p[14] != 0;
    read_cards(p, 15, item);
    read_options(p, 31, item);
    item.refine = p[56];
    item.grade = p[57];
    return item;
}
ItemRemoved decode_storage_removed(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_DELETE_ITEM_FROM_STORE");
    return {u16(p, 2), std::uint16_t(std::min<std::uint32_t>(u32(p, 4), 0xffff))};
}
StorageCount decode_storage_count(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_NOTIFY_STOREITEM_COUNTINFO");
    return {u16(p, 2), u16(p, 4)};
}

PartyList decode_party_list(std::span<const std::uint8_t> p) {
    require_size(p, 28, "ZC_GROUP_LIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    PartyList list{text(p, 4, 24), {}};
    for (std::size_t at = 28; at + 54 <= length; at += 54) {
        PartyMember member;
        member.account_id = u32(p, at);
        member.char_id = u32(p, at + 4);
        member.name = text(p, at + 8, 24);
        member.map = text(p, at + 32, 16);
        member.leader = p[at + 48] == 0;
        member.online = p[at + 49] == 0;
        member.job = u16(p, at + 50);
        member.level = u16(p, at + 52);
        list.members.push_back(std::move(member));
    }
    return list;
}

std::pair<PartyMember, std::string> decode_party_member(std::span<const std::uint8_t> p) {
    require_size(p, 89, "ZC_ADD_MEMBER_TO_GROUP");
    PartyMember member;
    member.account_id = u32(p, 2);
    member.char_id = u32(p, 6);
    member.leader = u32(p, 10) == 0;
    member.job = u16(p, 14);
    member.level = u16(p, 16);
    member.x = u16(p, 18);
    member.y = u16(p, 20);
    member.online = p[22] == 0;
    member.name = text(p, 47, 24);
    member.map = text(p, 71, 16);
    return {std::move(member), text(p, 23, 24)};
}

std::uint8_t decode_party_made(std::span<const std::uint8_t> p) {
    require_size(p, 3, "ZC_ACK_MAKE_GROUP");
    return p[2];
}

PartyInvite decode_party_invite(std::span<const std::uint8_t> p) {
    require_size(p, 30, "ZC_PARTY_JOIN_REQ");
    return {u32(p, 2), text(p, 6, 24)};
}

PartyInviteResult decode_party_invite_result(std::span<const std::uint8_t> p) {
    require_size(p, 30, "ZC_PARTY_JOIN_REQ_ACK");
    return {text(p, 2, 24), u32(p, 26)};
}

PartyLeft decode_party_left(std::span<const std::uint8_t> p) {
    require_size(p, 31, "ZC_DELETE_MEMBER_FROM_GROUP");
    return {u32(p, 2), text(p, 6, 24), p[30]};
}

PartyHp decode_party_hp(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_NOTIFY_HP_TO_GROUPM");
    return {u32(p, 2), std::int32_t(u32(p, 6)), std::int32_t(u32(p, 10))};
}

ChatLine decode_party_chat(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_NOTIFY_CHAT_PARTY");
    return {u32(p, 4), tail_text(p, 8), 0};
}

Bytes encode_party_create(std::string_view name, bool share_pickup, bool share_items) {
    return Writer(28)
        .u16(0, cz_make_group2)
        .text(2, 24, name)
        .u8(26, share_pickup ? 1 : 0)
        .u8(27, share_items ? 1 : 0)
        .take();
}
Bytes encode_party_invite(std::string_view name) { return Writer(26).u16(0, cz_party_join_req).text(2, 24, name).take(); }
Bytes encode_party_reply(std::uint32_t party_id, bool accept) {
    return Writer(7).u16(0, cz_party_join_req_ack).u32(2, party_id).u8(6, accept ? 1 : 0).take();
}
Bytes encode_party_leave() { return Writer(2).u16(0, cz_req_leave_group).take(); }
Bytes encode_party_expel(std::uint32_t account_id, std::string_view name) {
    return Writer(30).u16(0, cz_req_expel_group_member).u32(2, account_id).text(6, 24, name).take();
}
Bytes encode_party_chat(std::string_view name, std::string_view message) {
    auto bytes = encode_chat(name, message);
    bytes[0] = std::uint8_t(cz_request_chat_party & 0xff);
    bytes[1] = std::uint8_t(cz_request_chat_party >> 8);
    return bytes;
}

Bytes encode_trade_request(std::uint32_t account_id) {
    return Writer(6).u16(0, cz_req_exchange_item).u32(2, account_id).take();
}
Bytes encode_trade_answer(bool accept) { return Writer(3).u16(0, cz_ack_exchange_item).u8(2, accept ? 3 : 4).take(); }
Bytes encode_trade_add(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, cz_add_exchange_item).u16(2, index).u32(4, amount).take();
}
Bytes encode_trade_lock() { return Writer(2).u16(0, cz_conclude_exchange_item).take(); }
Bytes encode_trade_cancel() { return Writer(2).u16(0, cz_cancel_exchange_item).take(); }
Bytes encode_trade_commit() { return Writer(2).u16(0, cz_exec_exchange_item).take(); }

TradeRequest decode_trade_request(std::span<const std::uint8_t> p) {
    require_size(p, 32, "ZC_REQ_EXCHANGE_ITEM");
    return {text(p, 2, 24), u32(p, 26), u16(p, 30)};
}
std::uint8_t decode_trade_answer(std::span<const std::uint8_t> p) {
    require_size(p, 9, "ZC_ACK_EXCHANGE_ITEM");
    return p[2];
}
TradeItem decode_trade_item(std::span<const std::uint8_t> p) {
    require_size(p, 62, "ZC_ADD_EXCHANGE_ITEM");
    InventoryItem item;
    item.item_id = u32(p, 2);
    item.type = p[6];
    const auto amount = u32(p, 7);
    item.amount = std::uint16_t(std::min<std::uint32_t>(amount, 0xffff));
    item.identified = p[11] != 0;
    // PACKET_ZC_ADD_EXCHANGE_ITEM at 20260219: damaged 12, slot 13,
    // option_data 29, location 54, look 58, refine 60, grade 61.
    item.damaged = p[12] != 0;
    read_cards(p, 13, item);
    read_options(p, 29, item);
    item.location = u32(p, 54);
    item.look = u16(p, 58);
    item.refine = p[60];
    item.grade = p[61];
    return {item, item.item_id == 0 ? amount : 0};
}
TradeAdded decode_trade_added(std::span<const std::uint8_t> p) {
    require_size(p, 5, "ZC_ACK_ADD_EXCHANGE_ITEM");
    return {u16(p, 2), p[4]};
}
std::uint8_t decode_trade_byte(std::span<const std::uint8_t> p) {
    require_size(p, 3, "trade result");
    return p[2];
}

CutIn decode_cutin(std::span<const std::uint8_t> p) {
    require_size(p, 67, "ZC_SHOW_IMAGE");
    return {text(p, 2, 64), p[66]};
}

CompassMark decode_compass(std::span<const std::uint8_t> p) {
    require_size(p, 23, "ZC_COMPASS");
    return {u32(p, 2), u32(p, 6), u32(p, 10), u32(p, 14), p[18], u32(p, 19) & 0xffffff};
}
PartyPosition decode_party_position(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_NOTIFY_POSITION_TO_GROUPM");
    return {u32(p, 2), u16(p, 6), u16(p, 8)};
}

Bytes encode_chatroom_create(std::string_view title, std::uint16_t limit, bool open, std::string_view password) {
    const auto size = 15 + title.size();
    Writer writer(size);
    writer.u16(0, cz_create_chatroom).u16(2, std::uint16_t(size)).u16(4, limit).u8(6, open ? 1 : 0);
    if (!password.empty()) writer.text(7, 9, password.substr(0, 8));
    for (std::size_t i = 0; i < title.size(); ++i) writer.u8(15 + i, std::uint8_t(title[i]));
    return writer.take();
}
Bytes encode_chatroom_enter(std::uint32_t chat_id, std::string_view password) {
    Writer writer(14);
    writer.u16(0, cz_req_enter_room).u32(2, chat_id);
    for (std::size_t i = 0; i < password.size() && i < 8; ++i) writer.u8(6 + i, std::uint8_t(password[i]));
    return writer.take();
}
Bytes encode_chatroom_exit() { return Writer(2).u16(0, cz_exit_room).take(); }
Bytes encode_chatroom_settings(std::string_view title, std::uint16_t limit, std::string_view password) {
    auto packet = encode_chatroom_create(title, limit, password.empty(), password);
    packet[0] = std::uint8_t(cz_change_chatroom & 0xff);
    packet[1] = std::uint8_t(cz_change_chatroom >> 8);
    return packet;
}
Bytes encode_chatroom_give(std::string_view name) {
    Writer writer(30);
    writer.u16(0, cz_req_role_change).u32(2, 0).text(6, 24, name);
    return writer.take();
}
Bytes encode_chatroom_kick(std::string_view name) {
    Writer writer(26);
    writer.u16(0, cz_req_expel_member).text(2, 24, name);
    return writer.take();
}

ChatRoom decode_chatroom(std::span<const std::uint8_t> p) {
    require_size(p, 17, "chat room");
    return {u32(p, 4), u32(p, 8), u16(p, 12), u16(p, 14), p[16], tail_text(p, 17)};
}
ChatRoomEntered decode_chatroom_entered(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_ENTER_ROOM");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    ChatRoomEntered room{u32(p, 4), {}};
    for (std::size_t at = 8; at + 28 <= length; at += 28) room.members.push_back({text(p, at + 4, 24), u32(p, at) == 0});
    return room;
}
ChatRoomChange decode_chatroom_member(std::span<const std::uint8_t> p) {
    switch (packet_id(p)) {
    case zc_member_newentry: require_size(p, 28, "ZC_MEMBER_NEWENTRY"); return {u16(p, 2), text(p, 4, 24), false, false};
    case zc_member_exit: require_size(p, 29, "ZC_MEMBER_EXIT"); return {u16(p, 2), text(p, 4, 24), p[28] != 0, false};
    case zc_role_change: require_size(p, 30, "ZC_ROLE_CHANGE"); return {0, text(p, 6, 24), false, u32(p, 2) == 0};
    default: throw ProtocolError(std::format("0x{:04x} is not a chat room member packet", packet_id(p)));
    }
}
std::uint32_t decode_chatroom_value(std::span<const std::uint8_t> p) {
    if (packet_id(p) == zc_destroy_room) {
        require_size(p, 6, "ZC_DESTROY_ROOM");
        return u32(p, 2);
    }
    require_size(p, 3, "chat room result");
    return p[2];
}

Bytes encode_cart_put(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, cz_move_item_from_body_to_cart).u16(2, index).u32(4, amount).take();
}
Bytes encode_cart_take(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, cz_move_item_from_cart_to_body).u16(2, index).u32(4, amount).take();
}
Bytes encode_storage_to_cart(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, 0x0128).u16(2, index).u32(4, amount).take();
}
Bytes encode_cart_to_storage(std::uint16_t index, std::uint32_t amount) {
    return Writer(8).u16(0, 0x0129).u16(2, index).u32(4, amount).take();
}
CartCount decode_cart_count(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_NOTIFY_CARTITEM_COUNTINFO");
    return {u16(p, 2), u16(p, 4), u32(p, 6), u32(p, 10)};
}

Bytes encode_vend_open(std::string_view title, const std::vector<VendItem>& items) {
    require_fits(85, items.size(), 8, "CZ_REQ_OPENSTORE2");
    const auto size = 85 + 8 * items.size();
    Writer writer(size);
    writer.u16(0, cz_req_openstore2).u16(2, std::uint16_t(size)).text(4, 80, title.substr(0, 79)).u8(84, 1);
    for (std::size_t i = 0; i < items.size(); ++i) {
        writer.u16(85 + 8 * i, items[i].index).u16(87 + 8 * i, items[i].amount).u32(89 + 8 * i, items[i].price);
    }
    return writer.take();
}
Bytes encode_vend_cancel() {
    Writer writer(85);
    writer.u16(0, cz_req_openstore2).u16(2, 85).u8(84, 0);
    return writer.take();
}
Bytes encode_vend_close() { return Writer(2).u16(0, cz_req_closestore).take(); }
Bytes encode_vend_browse(std::uint32_t account_id) { return Writer(6).u16(0, cz_req_buy_frommc).u32(2, account_id).take(); }
Bytes encode_vend_buy(std::uint32_t account_id, std::uint32_t vend_id, const std::vector<VendItem>& items) {
    require_fits(12, items.size(), 4, "CZ_PC_PURCHASE_ITEMLIST_FROMMC2");
    const auto size = 12 + 4 * items.size();
    Writer writer(size);
    writer.u16(0, cz_pc_purchase_itemlist_frommc2).u16(2, std::uint16_t(size)).u32(4, account_id).u32(8, vend_id);
    for (std::size_t i = 0; i < items.size(); ++i) writer.u16(12 + 4 * i, items[i].amount).u16(14 + 4 * i, items[i].index);
    return writer.take();
}
VendSign decode_vend_sign(std::span<const std::uint8_t> p) {
    require_size(p, 86, "ZC_STORE_ENTRY");
    return {u32(p, 2), text(p, 6, 80)};
}
VendList decode_vend_list(std::span<const std::uint8_t> p) {
    require_size(p, 12, "ZC_PC_PURCHASE_ITEMLIST_FROMMC");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    VendList list{u32(p, 4), u32(p, 8), {}};
    for (std::size_t at = 12; at + 64 <= length; at += 64) {
        VendItem item{u16(p, at + 6), u16(p, at + 4), u32(p, at), u32(p, at + 9), p[at + 8], p[at + 62],
                      p[at + 13] != 0};
        for (std::size_t c = 0; c < 4; ++c) item.cards[c] = u32(p, at + 15 + 4 * c);
        for (std::size_t o = 0; o < item.options.size(); ++o) {
            item.options[o] = {std::int16_t(u16(p, at + 31 + 5 * o)), std::int16_t(u16(p, at + 33 + 5 * o)), p[at + 35 + 5 * o]};
        }
        item.grade = p[at + 63];
        list.items.push_back(item);
    }
    return list;
}
VendList decode_vend_own_list(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_PC_PURCHASE_MYITEMLIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    VendList list{u32(p, 4), 0, {}};
    for (std::size_t at = 8; at + 58 <= length; at += 58) {
        list.items.push_back({u16(p, at + 4), u16(p, at + 6), u32(p, at), u32(p, at + 9), p[at + 8], 0, true});
    }
    return list;
}
VendSold decode_vend_sold(std::span<const std::uint8_t> p) {
    require_size(p, 18, "ZC_DELETEITEM_FROM_MCSTORE2");
    return {u16(p, 2), u16(p, 4), u32(p, 6), u32(p, 14)};
}
std::uint8_t decode_vend_buy_result(std::span<const std::uint8_t> p) {
    require_size(p, 7, "ZC_PC_PURCHASE_RESULT_FROMMC");
    return p[6];
}

StatusIcon decode_status_icon(std::span<const std::uint8_t> p) {
    require_size(p, 2, "status icon");
    if (u16(p, 0) == zc_efst_set_enter) {
        require_size(p, 20, "ZC_EFST_SET_ENTER");
        return {u32(p, 2), u16(p, 6), true, std::int32_t(u32(p, 16)), u32(p, 8)};
    }
    require_size(p, 9, "ZC_MSG_STATE_CHANGE");
    return {u32(p, 4), u16(p, 2), p[8] != 0, p.size() >= 21 ? std::int32_t(u32(p, 17)) : 0,
            p.size() >= 13 ? u32(p, 9) : 0u};
}
Bytes encode_name_request(std::uint32_t id) { return Writer(6).u16(0, cz_reqname).u32(2, id).take(); }
NameAll decode_name_all(std::span<const std::uint8_t> p) {
    require_size(p, 102, "ZC_ACK_REQNAMEALL2");
    return {u32(p, 2), text(p, 6, 24), text(p, 30, 24), text(p, 54, 24), text(p, 78, 24)};
}
Bytes encode_guild_create(std::uint32_t char_id, std::string_view name) {
    Writer writer(30);
    writer.u16(0, cz_req_make_guild).u32(2, char_id).text(6, 24, name);
    return writer.take();
}
Bytes encode_guild_invite(std::string_view name) {
    Writer writer(26);
    writer.u16(0, cz_req_join_guild2).text(2, 24, name);
    return writer.take();
}
Bytes encode_guild_reply(std::uint32_t guild_id, bool accept) {
    return Writer(10).u16(0, cz_join_guild).u32(2, guild_id).u32(6, accept ? 1 : 0).take();
}
Bytes encode_guild_leave(std::uint32_t guild_id, std::uint32_t account_id, std::uint32_t char_id, std::string_view reason) {
    Writer writer(54);
    writer.u16(0, cz_req_leave_guild).u32(2, guild_id).u32(6, account_id).u32(10, char_id).text(14, 40, reason.substr(0, 39));
    return writer.take();
}
Bytes encode_guild_expel(std::uint32_t guild_id, std::uint32_t account_id, std::uint32_t char_id, std::string_view reason) {
    Writer writer(54);
    writer.u16(0, cz_req_ban_guild).u32(2, guild_id).u32(6, account_id).u32(10, char_id).text(14, 40, reason.substr(0, 39));
    return writer.take();
}
Bytes encode_guild_set_notice(std::uint32_t guild_id, std::string_view subject, std::string_view notice) {
    Writer writer(186);
    writer.u16(0, cz_guild_notice).u32(2, guild_id).text(6, 60, subject.substr(0, 59)).text(66, 120, notice.substr(0, 119));
    return writer.take();
}
Bytes encode_guild_break(std::string_view name) {
    Writer writer(42);
    writer.u16(0, cz_req_disorganize_guild).text(2, 40, name);
    return writer.take();
}
Bytes encode_guild_info_request(std::uint32_t type) { return Writer(6).u16(0, cz_req_guild_menu).u32(2, type).take(); }
Bytes encode_guild_chat(std::string_view name, std::string_view message) {
    auto bytes = encode_chat(name, message);
    bytes[0] = std::uint8_t(cz_guild_chat & 0xff);
    bytes[1] = std::uint8_t(cz_guild_chat >> 8);
    return bytes;
}
GuildBelong decode_guild_belong(std::span<const std::uint8_t> p) {
    require_size(p, 47, "ZC_UPDATE_GDID");
    return {u32(p, 2), u32(p, 6), p[14] != 0, text(p, 19, 24)};
}
GuildInfo decode_guild_info(std::span<const std::uint8_t> p) {
    require_size(p, 118, "ZC_GUILD_INFO");
    return {u32(p, 2), u32(p, 6), u32(p, 10), u32(p, 14), u32(p, 22), u32(p, 26), text(p, 46, 24), text(p, 94, 24)};
}
std::vector<GuildMember> decode_guild_members(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_MEMBERMGR_INFO");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<GuildMember> members;
    for (std::size_t at = 4; at + 58 <= length; at += 58) {
        members.push_back({u32(p, at), u32(p, at + 4), u16(p, at + 14), u16(p, at + 16), u32(p, at + 22) != 0,
                           text(p, at + 34, 24), u32(p, at + 26)});
    }
    return members;
}
std::vector<GuildPosition> decode_guild_position_names(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_POSITION_ID_NAME_INFO");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<GuildPosition> positions;
    for (std::size_t at = 4; at + 28 <= length; at += 28) {
        GuildPosition position;
        position.id = u32(p, at);
        position.name = text(p, at + 4, 24);
        positions.push_back(std::move(position));
    }
    return positions;
}
std::vector<GuildPosition> decode_guild_positions(std::span<const std::uint8_t> p) {
    require_size(p, 4, "guild positions");
    const bool named = u16(p, 0) == zc_ack_change_guild_positioninfo;
    const std::size_t step = named ? 40 : 16;
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<GuildPosition> positions;
    for (std::size_t at = 4; at + step <= length; at += step) {
        positions.push_back({u32(p, at), u32(p, at + 4), u32(p, at + 8), u32(p, at + 12),
                             named ? text(p, at + 16, 24) : std::string{}});
    }
    return positions;
}
Bytes encode_guild_change_positions(const std::vector<GuildPosition>& positions) {
    require_fits(4, positions.size(), 40, "CZ_REG_CHANGE_GUILD_POSITIONINFO");
    const auto size = 4 + 40 * positions.size();
    Writer writer(size);
    writer.u16(0, cz_reg_change_guild_positioninfo).u16(2, std::uint16_t(size));
    for (std::size_t i = 0; i < positions.size(); ++i) {
        const auto at = 4 + 40 * i;
        const auto& position = positions[i];
        writer.u32(at, position.id).u32(at + 4, position.mode).u32(at + 8, position.ranking).u32(at + 12, position.pay_rate);
        writer.text(at + 16, 24, std::string_view(position.name).substr(0, 23));
    }
    return writer.take();
}
Bytes encode_guild_change_member_positions(const std::vector<GuildMemberPosition>& members) {
    require_fits(4, members.size(), 12, "CZ_REQ_CHANGE_MEMBERPOS");
    const auto size = 4 + 12 * members.size();
    Writer writer(size);
    writer.u16(0, cz_req_change_memberpos).u16(2, std::uint16_t(size));
    for (std::size_t i = 0; i < members.size(); ++i) {
        writer.u32(4 + 12 * i, members[i].account_id).u32(8 + 12 * i, members[i].char_id).u32(12 + 12 * i, members[i].position);
    }
    return writer.take();
}
std::vector<GuildRelation> decode_guild_relations(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_MYGUILD_BASIC_INFO");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<GuildRelation> relations;
    for (std::size_t at = 4; at + 32 <= length; at += 32) relations.push_back({u32(p, at), u32(p, at + 4), text(p, at + 8, 24)});
    return relations;
}
Bytes encode_guild_ally_request(std::uint32_t target, std::uint32_t self, std::uint32_t char_id) {
    return Writer(14).u16(0, cz_req_ally_guild).u32(2, target).u32(6, self).u32(10, char_id).take();
}
Bytes encode_guild_hostile(std::uint32_t target) { return Writer(6).u16(0, cz_req_hostile_guild).u32(2, target).take(); }
AllyInvite decode_ally_invite(std::span<const std::uint8_t> p) {
    require_size(p, 30, "ZC_REQ_ALLY_GUILD");
    return {u32(p, 2), text(p, 6, 24)};
}
Bytes encode_guild_ally_answer(std::uint32_t inviter, bool accept) {
    return Writer(10).u16(0, cz_ally_guild).u32(2, inviter).u32(6, accept ? 1 : 0).take();
}
Bytes encode_guild_delete_relation(std::uint32_t guild_id, std::uint32_t relation) {
    return Writer(10).u16(0, cz_req_delete_related_guild).u32(2, guild_id).u32(6, relation).take();
}
Bytes encode_guild_emblem_request(std::uint32_t guild_id) {
    return Writer(6).u16(0, cz_req_guild_emblem_img).u32(2, guild_id).take();
}
GuildEmblem decode_guild_emblem(std::span<const std::uint8_t> p) {
    require_size(p, 12, "ZC_GUILD_EMBLEM_IMG");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    GuildEmblem emblem{u32(p, 4), u32(p, 8), {}};
    if (length > 12) emblem.data.assign(p.begin() + 12, p.begin() + std::ptrdiff_t(length));
    return emblem;
}
Bytes encode_guild_emblem_upload(std::span<const std::uint8_t> compressed) {
    if (compressed.size() + 4 > 0xffff) throw ProtocolError("emblem too large");
    Bytes out(4 + compressed.size());
    out[0] = std::uint8_t(cz_register_guild_emblem_img & 0xff);
    out[1] = std::uint8_t(cz_register_guild_emblem_img >> 8);
    out[2] = std::uint8_t(out.size() & 0xff);
    out[3] = std::uint8_t(out.size() >> 8);
    std::ranges::copy(compressed, out.begin() + 4);
    return out;
}
SkillUnit decode_skill_unit(std::span<const std::uint8_t> p) {
    require_size(p, 23, "ZC_SKILL_ENTRY5");
    return {u32(p, 4), u32(p, 8), u32(p, 16), Cell{u16(p, 12), u16(p, 14)}, p[20], p[22], p[21] != 0};
}
MapCellChange decode_map_cell(std::span<const std::uint8_t> p) {
    require_size(p, 24, "ZC_UPDATE_MAPINFO");
    return {Cell{u16(p, 2), u16(p, 4)}, u16(p, 6), text(p, 8, 16)};
}
std::uint32_t decode_skill_unit_gone(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_SKILL_DISAPPEAR");
    return u32(p, 2);
}
UnitEffect decode_unit_effect(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_NOTIFY_EFFECT2");
    return {u32(p, 2), u32(p, 6)};
}
Spirits decode_spirits(std::span<const std::uint8_t> p) {
    require_size(p, 8, "ZC_SPIRITS");
    return {u32(p, 2), u16(p, 6)};
}

SpiritCharms decode_spirit_charms(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_SPIRITS_ATTRIBUTE");
    const auto in = gen::decode_as<gen::ZcSpiritsAttribute>(p);
    return {in.aid, in.type, in.num};
}

GuildChange decode_guild_change(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_CHANGE_GUILD");
    return {u32(p, 2), u32(p, 6), u32(p, 10)};
}
std::vector<std::uint8_t> deflate_bytes(std::span<const std::uint8_t> data) {
    uLongf size = compressBound(uLong(data.size()));
    std::vector<std::uint8_t> out(size);
    if (compress2(out.data(), &size, data.data(), uLong(data.size()), Z_BEST_COMPRESSION) != Z_OK) return {};
    out.resize(size);
    return out;
}
std::vector<std::uint8_t> inflate_bytes(std::span<const std::uint8_t> data, std::size_t limit) {
    std::vector<std::uint8_t> out(limit);
    uLongf size = uLongf(limit);
    if (uncompress(out.data(), &size, data.data(), uLong(data.size())) != Z_OK) return {};
    out.resize(size);
    return out;
}
GuildSkills decode_guild_skills(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_GUILD_SKILLINFO");
    GuildSkills result;
    result.points = u16(p, 4);
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    for (std::size_t at = 6; at + 37 <= length; at += 37) {
        result.skills.push_back({u16(p, at), u16(p, at + 6), p[at + 36] != 0, text(p, at + 12, 24), u32(p, at + 2)});
    }
    return result;
}
std::vector<GuildMemberPosition> decode_guild_member_positions(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_ACK_REQ_CHANGE_MEMBERS");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<GuildMemberPosition> members;
    for (std::size_t at = 4; at + 12 <= length; at += 12) members.push_back({u32(p, at), u32(p, at + 4), u32(p, at + 8)});
    return members;
}
GuildInvite decode_guild_invite(std::span<const std::uint8_t> p) {
    require_size(p, 30, "ZC_REQ_JOIN_GUILD");
    return {u32(p, 2), text(p, 6, 24)};
}
std::pair<std::string, std::string> decode_guild_notice(std::span<const std::uint8_t> p) {
    require_size(p, 182, "ZC_GUILD_NOTICE");
    return {text(p, 2, 60), text(p, 62, 120)};
}
GuildMemberState decode_guild_member_state(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_UPDATE_CHARSTAT");
    return {u32(p, 2), u32(p, 6), u32(p, 10) != 0};
}

Bytes encode_friend_add(std::string_view name) {
    Writer writer(26);
    writer.u16(0, cz_add_friends).text(2, 24, name);
    return writer.take();
}
Bytes encode_friend_reply(std::uint32_t account_id, std::uint32_t char_id, bool accept) {
    Writer writer(14);
    writer.u16(0, cz_ack_req_add_friends).u32(2, account_id).u32(6, char_id).u32(10, accept ? 1 : 0);
    return writer.take();
}
Bytes encode_friend_remove(std::uint32_t account_id, std::uint32_t char_id) {
    Writer writer(10);
    writer.u16(0, cz_delete_friends).u32(2, account_id).u32(6, char_id);
    return writer.take();
}
std::vector<Friend> decode_friends(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_FRIENDS_LIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<Friend> friends;
    for (std::size_t at = 4; at + 32 <= length; at += 32) friends.push_back({u32(p, at), u32(p, at + 4), text(p, at + 8, 24)});
    return friends;
}
FriendState decode_friend_state(std::span<const std::uint8_t> p) {
    require_size(p, 35, "ZC_FRIENDS_STATE");
    return {{u32(p, 2), u32(p, 6), text(p, 11, 24)}, p[10] == 0};
}
Friend decode_friend_request(std::span<const std::uint8_t> p) {
    require_size(p, 34, "ZC_REQ_ADD_FRIENDS");
    return {u32(p, 2), u32(p, 6), text(p, 10, 24)};
}
FriendAdded decode_friend_added(std::span<const std::uint8_t> p) {
    require_size(p, 36, "ZC_ADD_FRIENDS_LIST");
    return {u16(p, 2), {u32(p, 4), u32(p, 8), text(p, 12, 24)}};
}
Friend decode_friend_removed(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_DELETE_FRIENDS");
    return {u32(p, 2), u32(p, 6), {}};
}

Bytes encode_emotion(std::uint8_t type) { return Writer(3).u16(0, cz_req_emotion).u8(2, type).take(); }

EmotionShown decode_emotion(std::span<const std::uint8_t> p) {
    require_size(p, 7, "ZC_EMOTION");
    return {u32(p, 2), p[6]};
}

std::uint32_t decode_deal_type(std::span<const std::uint8_t> p) {
    require_size(p, 6, "ZC_SELECT_DEALTYPE");
    return u32(p, 2);
}
Bytes encode_deal_type(std::uint32_t npc, bool sell) {
    return Writer(7).u16(0, cz_ack_select_dealtype).u32(2, npc).u8(6, sell ? 1 : 0).take();
}

std::vector<ShopItem> decode_buy_list(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_PC_PURCHASE_ITEMLIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<ShopItem> items;
    for (std::size_t at = 4; at + 19 <= length; at += 19) {
        items.push_back({u32(p, at), std::int32_t(u32(p, at + 4)), std::int32_t(u32(p, at + 8)), p[at + 12]});
    }
    return items;
}

std::vector<SellItem> decode_sell_list(std::span<const std::uint8_t> p) {
    require_size(p, 4, "ZC_PC_SELL_ITEMLIST");
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    std::vector<SellItem> items;
    for (std::size_t at = 4; at + 10 <= length; at += 10) {
        items.push_back({u16(p, at), std::int32_t(u32(p, at + 2)), std::int32_t(u32(p, at + 6))});
    }
    return items;
}

Bytes encode_buy(std::span<const BuyOrder> orders) {
    require_fits(4, orders.size(), 6, "CZ_PC_PURCHASE_ITEMLIST");
    const auto size = 4 + orders.size() * 6;
    Writer writer(size);
    writer.u16(0, cz_pc_purchase_itemlist).u16(2, std::uint16_t(size));
    for (std::size_t i = 0; i < orders.size(); ++i) {
        writer.u16(4 + i * 6, orders[i].amount).u32(4 + i * 6 + 2, orders[i].item_id);
    }
    return writer.take();
}

Bytes encode_sell(std::span<const SellOrder> orders) {
    require_fits(4, orders.size(), 4, "CZ_PC_SELL_ITEMLIST");
    const auto size = 4 + orders.size() * 4;
    Writer writer(size);
    writer.u16(0, cz_pc_sell_itemlist).u16(2, std::uint16_t(size));
    for (std::size_t i = 0; i < orders.size(); ++i) {
        writer.u16(4 + i * 4, orders[i].index).u16(4 + i * 4 + 2, orders[i].amount);
    }
    return writer.take();
}

std::uint8_t decode_shop_result(std::span<const std::uint8_t> p) {
    require_size(p, 3, "shop result");
    return p[2];
}

Bytes encode_contact_npc(std::uint32_t npc) {
    return Writer(7).u16(0, cz_contact_npc).u32(2, npc).u8(6, 1).take();
}
Bytes encode_next_dialog(std::uint32_t npc) { return Writer(6).u16(0, cz_req_next_script).u32(2, npc).take(); }
Bytes encode_choose_menu(std::uint32_t npc, std::uint8_t choice) {
    return Writer(7).u16(0, cz_choose_menu).u32(2, npc).u8(6, choice).take();
}
Bytes encode_input_number(std::uint32_t npc, std::int32_t value) {
    return Writer(10).u16(0, cz_input_editdlg).u32(2, npc).u32(6, std::uint32_t(value)).take();
}
Bytes encode_input_text(std::uint32_t npc, std::string_view value) {
    const auto body = value.substr(0, 255);
    const auto size = 8 + body.size() + 1;
    Writer writer(size);
    writer.u16(0, cz_input_editdlgstr).u16(2, std::uint16_t(size)).u32(4, npc);
    for (std::size_t i = 0; i < body.size(); ++i) writer.u8(8 + i, std::uint8_t(body[i]));
    return writer.take();
}
Bytes encode_close_dialog(std::uint32_t npc) { return Writer(6).u16(0, cz_close_dialog).u32(2, npc).take(); }

NpcDialog decode_npc_dialog(std::span<const std::uint8_t> p) {
    using Kind = NpcDialog::Kind;
    require_size(p, 6, "NPC dialog");
    switch (packet_id(p)) {
    case zc_say_dialog: require_size(p, 8, "ZC_SAY_DIALOG"); return {Kind::say, u32(p, 4), readable_text(tail_text(p, 8)), {}};
    case zc_wait_dialog: return {Kind::next, u32(p, 2), {}, {}};
    case zc_close_dialog: return {Kind::close, u32(p, 2), {}, {}};
    case zc_open_editdlg: return {Kind::number, u32(p, 2), {}, {}};
    case zc_open_editdlgstr: return {Kind::text, u32(p, 2), {}, {}};
    case zc_clear_dialog: return {Kind::clear, u32(p, 2), {}, {}};
    case zc_menu_list: {
        require_size(p, 8, "ZC_MENU_LIST");
        NpcDialog menu{Kind::menu, u32(p, 4), {}, {}};
        const auto all = tail_text(p, 8);
        std::size_t start = 0;
        while (true) {
            const auto colon = all.find(':', start);
            auto option = all.substr(start, colon == std::string::npos ? std::string::npos : colon - start);
            // Scripts leave out a choice by an empty text ("a::c"). Neither shown nor counted: the answer is the number
            // among those that are there (rathena src/map/script.cpp menu_countoptions).
            if (!option.empty()) menu.options.push_back(readable_text(std::move(option)));
            if (colon == std::string::npos) break;
            start = colon + 1;
        }
        return menu;
    }
    default: throw ProtocolError(std::format("0x{:04x} is not an NPC dialog packet", packet_id(p)));
    }
}

NotifyEffect decode_notify_effect(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_NOTIFY_EFFECT");
    return {u32(p, 2), u32(p, 6)};
}

Bytes encode_buystore_open(std::uint32_t zeny_limit, std::string_view title, const std::vector<BuyStoreItem>& items) {
    require_fits(89, items.size(), 10, "CZ_REQ_OPEN_BUYING_STORE");
    const auto size = 89 + 10 * items.size();
    Writer writer(size);
    writer.u16(0, cz_req_open_buying_store).u16(2, std::uint16_t(size)).u32(4, zeny_limit).u8(8, 1).text(9, 80,
                                                                                                         title.substr(0, 79));
    for (std::size_t i = 0; i < items.size(); ++i) {
        writer.u32(89 + 10 * i, items[i].item_id).u16(93 + 10 * i, items[i].amount).u32(95 + 10 * i, items[i].price);
    }
    return writer.take();
}
Bytes encode_buystore_close() { return Writer(2).u16(0, cz_req_close_buying_store).take(); }
Bytes encode_buystore_browse(std::uint32_t account_id) {
    return Writer(6).u16(0, cz_req_click_to_buying_store).u32(2, account_id).take();
}
Bytes encode_buystore_sell(std::uint32_t account_id, std::uint32_t store_id, const std::vector<BuyStoreSale>& items) {
    require_fits(12, items.size(), 8, "CZ_REQ_TRADE_BUYING_STORE");
    const auto size = 12 + 8 * items.size();
    Writer writer(size);
    writer.u16(0, cz_req_trade_buying_store).u16(2, std::uint16_t(size)).u32(4, account_id).u32(8, store_id);
    for (std::size_t i = 0; i < items.size(); ++i) {
        writer.u16(12 + 8 * i, items[i].index).u32(14 + 8 * i, items[i].item_id).u16(18 + 8 * i, items[i].amount);
    }
    return writer.take();
}
BuyStoreList decode_buystore_list(std::span<const std::uint8_t> p) {
    require_size(p, 12, "buying store list");
    const bool mine = u16(p, 0) == zc_myitemlist_buying_store;
    BuyStoreList list;
    list.account_id = u32(p, 4);
    list.store_id = mine ? 0 : u32(p, 8);
    list.zeny_limit = mine ? u32(p, 8) : (p.size() >= 16 ? u32(p, 12) : 0);
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    for (std::size_t at = mine ? 12 : 16; at + 11 <= length; at += 11) {
        list.items.push_back({u32(p, at + 7), u16(p, at + 4), u32(p, at)});
    }
    return list;
}
BuyStoreUpdate decode_buystore_update(std::span<const std::uint8_t> p) {
    require_size(p, 16, "ZC_UPDATE_ITEM_FROM_BUYING_STORE2");
    return {u32(p, 2), u16(p, 6), u32(p, 8), u32(p, 12)};
}
BuyStoreSold decode_buystore_sold(std::span<const std::uint8_t> p) {
    require_size(p, 10, "ZC_ITEM_DELETE_BUYING_STORE");
    return {u16(p, 2), u16(p, 4), u32(p, 6)};
}

Bytes encode_store_search(bool buying, std::uint32_t min_price, std::uint32_t max_price,
                          const std::vector<std::uint32_t>& items, const std::vector<std::uint32_t>& cards) {
    const auto count = std::min<std::size_t>(items.size(), 255);
    const auto card_count = std::min<std::size_t>(cards.size(), 255);
    const auto size = 15 + 4 * (count + card_count);
    Writer writer(size);
    writer.u16(0, cz_search_store_info).u16(2, std::uint16_t(size)).u8(4, buying ? 1 : 0).u32(5, max_price).u32(9, min_price);
    writer.u8(13, std::uint8_t(count)).u8(14, std::uint8_t(card_count));
    for (std::size_t i = 0; i < count; ++i) writer.u32(15 + 4 * i, items[i]);
    for (std::size_t i = 0; i < card_count; ++i) writer.u32(15 + 4 * (count + i), cards[i]);
    return writer.take();
}
Bytes encode_store_search_next() { return Writer(2).u16(0, cz_search_store_info_next_page).take(); }
Bytes encode_store_search_close() { return Writer(2).u16(0, cz_close_search_store_info).take(); }
Bytes encode_store_search_click(std::uint32_t account_id, std::uint32_t store_id, std::uint32_t item_id) {
    return Writer(14).u16(0, cz_ssilist_item_click).u32(2, account_id).u32(6, store_id).u32(10, item_id).take();
}
StoreSearchResult decode_store_search(std::span<const std::uint8_t> p) {
    require_size(p, 7, "ZC_SEARCH_STORE_INFO_ACK");
    StoreSearchResult result;
    result.first_page = p[4] != 0;
    result.more = p[5] != 0;
    result.uses = p[6];
    const std::size_t length = std::min<std::size_t>(u16(p, 2), p.size());
    for (std::size_t at = 7; at + 142 <= length; at += 142) {
        StoreSearchHit hit;
        hit.store_id = u32(p, at);
        hit.account_id = u32(p, at + 4);
        hit.shop = text(p, at + 8, 80);
        hit.item_id = u32(p, at + 88);
        hit.price = u32(p, at + 93);
        hit.amount = u16(p, at + 97);
        hit.refine = p[at + 140];
        result.hits.push_back(std::move(hit));
    }
    return result;
}

UnitState decode_unit_state(std::span<const std::uint8_t> p) {
    require_size(p, 14, "ZC_STATE_CHANGE");
    return {u32(p, 2), u16(p, 6), u16(p, 8), u32(p, 10)};
}

UnitEntry decode_unit_entry(std::span<const std::uint8_t> p) {
    // Offsets from rathena packet_idle_unit / packet_spawn_unit /
    // packet_unit_walking compiled at PACKETVER 20260219 (108, 107, 114 bytes).
    const auto id = packet_id(p);
    const bool walking = id == zc_unit_walking;
    if (!walking && id != zc_unit_idle && id != zc_unit_spawn) {
        throw ProtocolError(std::format("0x{:04x} is not a unit entry", id));
    }
    const std::size_t size = walking ? 114 : id == zc_unit_idle ? 108 : 107;
    require_size(p, size, "unit entry");
    // walking inserts moveStartTime after accessory and shifts the rest by 4.
    const std::size_t shift = walking ? 4 : 0;
    UnitEntry unit;
    unit.kind = p[4];
    unit.id = u32(p, 5);      // AID = bl->id (rathena clif_set_unit_idle)
    unit.char_id = u32(p, 9); // GID = char_id for players
    unit.speed = u16(p, 13);
    unit.body_state = u16(p, 15);
    unit.health_state = u16(p, 17);
    unit.option = u32(p, 19);
    unit.look.job = u16(p, 23);
    unit.look.hair = u16(p, 25);
    unit.look.weapon = u32(p, 27);
    unit.look.shield = u32(p, 31);
    unit.look.head_bottom = u16(p, 35);
    if (walking) unit.move_start_time = u32(p, 37);
    unit.look.head_top = u16(p, 37 + shift);
    unit.look.head_mid = u16(p, 39 + shift);
    unit.look.hair_palette = u16(p, 41 + shift);
    unit.look.body_palette = u16(p, 43 + shift);
    unit.head_direction = u16(p, 45 + shift);
    unit.look.robe = u16(p, 47 + shift);
    unit.look.sex = p[62 + shift];
    unit.guild_id = u32(p, 49 + shift);
    unit.emblem = u16(p, 53 + shift);
    if (walking) {
        const auto [from, to] = move_at(p, 67);
        unit.at = from;
        unit.walking_to = to;
        unit.level = u16(p, 75);
        unit.max_hp = std::int32_t(u32(p, 79));
        unit.hp = std::int32_t(u32(p, 83));
        unit.is_boss = p[87];
        unit.name = text(p, 90, 24);
    } else {
        unit.at = cell_at(p, 63);
        unit.direction = std::uint8_t(p[65] & 0x0f);
        // idle has a 1-byte state before clevel; spawn does not.
        const std::size_t level_at = id == zc_unit_idle ? 69 : 68;
        if (id == zc_unit_idle) unit.state = p[68];
        unit.level = u16(p, level_at);
        // clevel, font (2), maxHP, HP.
        unit.max_hp = std::int32_t(u32(p, level_at + 4));
        unit.hp = std::int32_t(u32(p, level_at + 8));
        unit.is_boss = p[level_at + 12]; // isBoss (packets_struct.hpp; packets.yaml is_boss at 81 / 80)
        unit.name = text(p, id == zc_unit_idle ? 84 : 83, 24);
    }
    return unit;
}

} // namespace ro::protocol
