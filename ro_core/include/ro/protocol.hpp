#pragma once

// Login, character-select and map-entry packets for rathena built with
// PACKETVER 20260219 (Main). Layouts, lengths and sources are listed in
// docs/5-research/53-server/535-m1b-packets-20260219.md; this file only encodes and
// decodes bytes and does no I/O.

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <stdexcept>
#include <string>
#include <string_view>
#include <unordered_map>
#include <vector>

namespace ro::protocol {

using Bytes = std::vector<std::uint8_t>;

inline constexpr std::uint32_t packet_version = 20260219;

// Packet IDs used by the M1B flow.
enum Packet : std::uint16_t {
    ca_login = 0x0064,
    ac_accept_login = 0x0ac4,
    ac_refuse_login = 0x083e,
    sc_notify_ban = 0x0081,
    ch_enter = 0x0065,
    hc_accept_enter2 = 0x082d,
    hc_accept_enter = 0x006b,
    hc_refuse_enter = 0x006c,
    hc_charlist_notify = 0x09a0,
    hc_block_character = 0x020d,
    hc_second_passwd_login = 0x08b9,
    ch_select_char = 0x0066,
    hc_notify_zonesvr = 0x0ac5,
    hc_notify_accessible_mapname = 0x0840,
    ch_ping = 0x0187,
    cz_enter = 0x0436,
    zc_aid = 0x0283,
    zc_refuse_enter = 0x006a,
    zc_accept_enter = 0x02eb,
    zc_npcack_mapmove = 0x0091,
    cz_notify_actorinit = 0x007d,
    cz_request_time = 0x0360,
    zc_notify_time = 0x007f,
    // Movement and units in sight (rathena/src/map/clif_shuffle.hpp,
    // map/packets.hpp, map/packets_struct.hpp; offsets compiled at 20260219).
    cz_request_move = 0x035f,
    zc_notify_playermove = 0x0087,
    zc_stopmove = 0x0088,
    zc_notify_vanish = 0x0080,
    zc_change_direction = 0x009c,
    zc_par_change = 0x00b0,
    zc_unit_idle = 0x09ff,
    zc_unit_spawn = 0x09fe,
    zc_unit_walking = 0x09fd,
    zc_hp_info = 0x0977,
    // Combat (rathena/src/map/clif_shuffle.hpp PACKETVER > 20180307,
    // map/packets_struct.hpp packet_damage compiled at 20260219: 34 bytes).
    cz_request_act = 0x0437,
    cz_cancel_lockon = 0x0118,
    zc_notify_act = 0x08c8,
    zc_attack_failure_for_distance = 0x0139,
    zc_attack_range = 0x013a,
    cz_restart = 0x00b2,
    zc_restart_ack = 0x00b3,
    zc_ack_touseskill = 0x0110, // a skill (or sitting) was refused
    // Items on the ground (rathena/src/map/packets_struct.hpp
    // PACKET_ZC_ITEM_ENTRY, packet_dropflooritem, PACKET_ZC_ITEM_PICKUP_ACK
    // compiled at 20260219: 19, 24 and 70 bytes; CZ_ITEM_PICKUP from
    // clif_shuffle.hpp PACKETVER > 20180307).
    zc_item_entry = 0x009d,
    zc_item_fall_entry = 0x0add,
    zc_item_disappear = 0x00a1,
    cz_item_pickup = 0x0362,
    zc_item_pickup_ack = 0x0b41,
    // Inventory (rathena clif_inventorylist and friends; NORMALITEM_INFO 34
    // and EQUIPITEM_INFO 68 bytes, compiled at 20260219).
    zc_inventory_start = 0x0b08,
    zc_inventory_itemlist_normal = 0x0b09,
    zc_inventory_itemlist_equip = 0x0b39,
    zc_inventory_end = 0x0b0b,
    zc_item_throw_ack = 0x00af,
    zc_delete_item_from_body = 0x07fa,
    cz_use_item = 0x0439,
    zc_use_item_ack = 0x01c8,
    // Character status (rathena clif_initialstatus, clif_updatestatus,
    // clif_statusupack, clif_misceffect; structs compiled at 20260219).
    zc_longpar_change = 0x00b1,
    zc_longlongpar_change = 0x0acb,
    zc_status = 0x00bd,
    zc_status_change = 0x00be,
    zc_couplestatus = 0x0141,
    cz_status_change = 0x00bb,
    zc_status_change_ack = 0x00bc,
    zc_notify_effect = 0x019b,
    // Skills. A Main client at 20260219 is below PACKETVER_RE_NUM 20190807,
    // so rathena uses the SKILLDATA with a 24-byte name (37 bytes) and the
    // older headers (packets_struct.hpp; offsets compiled at 20260219).
    // Use requests from clif_shuffle.hpp PACKETVER > 20180307.
    zc_skillinfo_list = 0x010f,
    zc_add_skill = 0x0111,
    zc_skillinfo_update = 0x010e,
    zc_skillinfo_update2 = 0x07e1,
    zc_skillinfo_delete = 0x0441,
    cz_upgrade_skill = 0x0112,
    cz_use_skill = 0x0438,
    cz_use_skill_ground = 0x0366,
    zc_useskill_ack = 0x0b1a,
    zc_notify_skill = 0x01de,
    zc_use_skill = 0x09cb,
    zc_notify_groundskill = 0x0117,
    zc_skill_postdelay = 0x043d,
    zc_dispel = 0x01b9,
    // ZC_COMBODELAY (rathena clif.cpp clif_combo_delay; 10 bytes, rathena
    // packets.hpp PACKET_ZC_COMBODELAY, roBrowserLegacy PacketStructure.js).
    zc_combodelay = 0x01d2,
    zc_recovery = 0x0a27,
    // Chat (rathena clif_packetdb.hpp: CZ_REQUEST_CHAT 0x00f3, CZ_WHISPER
    // 0x0096; packets.hpp / packets_struct.hpp compiled at 20260219).
    cz_request_chat = 0x00f3,
    zc_notify_chat = 0x008d,
    zc_notify_playerchat = 0x008e,
    cz_whisper = 0x0096,
    zc_whisper = 0x09de,
    zc_ack_whisper = 0x09df,
    zc_broadcast = 0x009a,
    zc_broadcast2 = 0x01c3,
    zc_npc_chat = 0x02c1,
    zc_msg = 0x0291,
    zc_msg_color = 0x09cd,
    // NPC dialogs (rathena clif_scriptmes and friends, clif_packetdb.hpp;
    // structs compiled at 20260219).
    cz_contact_npc = 0x0090,
    zc_say_dialog = 0x00b4,
    zc_wait_dialog = 0x00b5,
    zc_close_dialog = 0x00b6,
    zc_menu_list = 0x00b7,
    cz_choose_menu = 0x00b8,
    cz_req_next_script = 0x00b9,
    zc_open_editdlg = 0x0142,
    cz_input_editdlg = 0x0143,
    cz_close_dialog = 0x0146,
    zc_open_editdlgstr = 0x01d4,
    cz_input_editdlgstr = 0x01d5,
    zc_clear_dialog = 0x08d6,
    // Equipment (rathena clif_equipitemack, clif_unequipitemack,
    // clif_sprite_change; structs compiled at 20260219). Drop from
    // clif_shuffle.hpp PACKETVER > 20180307.
    cz_req_wear_equip = 0x0998,
    zc_req_wear_equip_ack = 0x0999,
    cz_req_takeoff_equip = 0x00ab,
    zc_req_takeoff_equip_ack = 0x099a,
    zc_equip_arrow = 0x013c,
    zc_sprite_change = 0x01d7,
    cz_item_throw = 0x0363,
    // ZC_RESURRECTION (rathena packets.hpp: gid 2, type 6; 8 bytes).
    zc_resurrection = 0x0148,
    // Hotkeys (rathena clif_hotkeys_send, clif_parse_Hotkey,
    // clif_parse_HotkeyRowShift; HOTKEY_SAVING structs compiled at 20260219).
    zc_shortcut_key_list = 0x0b20,
    cz_shortcut_key_change = 0x0b21,
    cz_shortcutkeybar_rotate = 0x0b22,
    // NPC shops (rathena clif_npcbuysell, clif_buylist, clif_selllist,
    // clif_npc_buy_result, clif_npc_sell_result; structs compiled at 20260219).
    zc_select_dealtype = 0x00c4,
    cz_ack_select_dealtype = 0x00c5,
    zc_pc_purchase_itemlist = 0x0b77,
    zc_pc_sell_itemlist = 0x00c7,
    cz_pc_purchase_itemlist = 0x00c8,
    cz_pc_sell_itemlist = 0x00c9,
    zc_pc_purchase_result = 0x00ca,
    zc_pc_sell_result = 0x00cb,
    // Emotions (rathena packets.hpp PACKET_CZ_REQ_EMOTION, PACKET_ZC_EMOTION).
    cz_req_emotion = 0x00bf,
    zc_emotion = 0x00c0,
    // Storage (rathena clif_storagelist, clif_storageitemadded,
    // clif_storageitemremoved, clif_updatestorageamount, clif_storageclose;
    // structs compiled at 20260219; client opcodes are what clif_packetdb.hpp
    // then clif_shuffle.hpp leave at 20260219). The list itself is
    // ZC_INVENTORY_START / ITEMLIST / END with inventory type 2.
    cz_move_item_to_store = 0x0364,
    cz_move_item_from_store = 0x0365,
    cz_close_store = 0x0193, // 0x00f7 is MoveFromKafra (17 bytes) at 20260219
    zc_add_item_to_store = 0x0b44,
    zc_delete_item_from_store = 0x00f6,
    zc_notify_storeitem_countinfo = 0x00f2,
    zc_close_store = 0x00f8,
    // Parties (rathena clif_party_* in map/clif.cpp; structs compiled at
    // 20260219, client opcodes from the resolved packet table).
    cz_make_group2 = 0x01e8,
    cz_party_join_req = 0x02c4,
    cz_party_join_req_ack = 0x02c7,
    cz_req_leave_group = 0x0100,
    cz_req_expel_group_member = 0x0103,
    cz_request_chat_party = 0x0108,
    zc_ack_make_group = 0x00fa,
    zc_party_join_req = 0x02c6,
    zc_party_join_req_ack = 0x02c5,
    zc_add_member_to_group = 0x0ae4,
    zc_group_list = 0x0ae5,
    zc_delete_member_from_group = 0x0105,
    zc_notify_hp_to_groupm = 0x080e,
    zc_notify_position_to_groupm = 0x0107,
    zc_notify_chat_party = 0x0109,
    zc_party_option = 0x07d8,
    // Trading (rathena clif_trade* in map/clif.cpp, trade.cpp).
    cz_req_exchange_item = 0x00e4,
    cz_ack_exchange_item = 0x00e6,
    cz_add_exchange_item = 0x00e8,
    cz_conclude_exchange_item = 0x00eb,
    cz_cancel_exchange_item = 0x00ed,
    cz_exec_exchange_item = 0x00ef,
    zc_req_exchange_item = 0x01f4,
    zc_ack_exchange_item = 0x01f5,
    zc_add_exchange_item = 0x0b42,
    zc_ack_add_exchange_item = 0x00ea,
    zc_conclude_exchange_item = 0x00ec,
    zc_cancel_exchange_item = 0x00ee,
    zc_exec_exchange_item = 0x00f0,
    // NPC illustration (rathena clif_cutin, PACKET_ZC_SHOW_IMAGE).
    zc_show_image = 0x01b3,
    // Minimap marks (rathena clif_viewpoint, PACKET_ZC_COMPASS).
    zc_compass = 0x0144,
    // Chat rooms (rathena clif_createchat, clif_dispchat, clif_joinchatok, ...;
    // structs in map/packets.hpp).
    cz_create_chatroom = 0x00d5,
    cz_req_enter_room = 0x00d9,
    cz_exit_room = 0x00e3,
    cz_change_chatroom = 0x00de,
    cz_req_role_change = 0x00e0,
    cz_req_expel_member = 0x00e2,
    zc_ack_create_chatroom = 0x00d6,
    zc_room_newentry = 0x00d7,
    zc_destroy_room = 0x00d8,
    zc_refuse_enter_room = 0x00da,
    zc_enter_room = 0x00db,
    zc_member_newentry = 0x00dc,
    zc_member_exit = 0x00dd,
    zc_change_chatroom = 0x00df,
    zc_role_change = 0x00e1,
    // Friends (rathena clif_friendslist_*, clif_parse_FriendsList*).
    cz_add_friends = 0x0202,
    cz_delete_friends = 0x0203,
    cz_ack_req_add_friends = 0x0208,
    zc_friends_list = 0x0201,
    zc_friends_state = 0x0206,
    zc_req_add_friends = 0x0207,
    zc_add_friends_list = 0x0209,
    zc_delete_friends = 0x020a,
    // Cart (rathena clif_cartlist, clif_cart_additem, clif_cartcount, ...).
    cz_move_item_from_body_to_cart = 0x0126,
    cz_move_item_from_cart_to_body = 0x0127,
    zc_notify_cartitem_countinfo = 0x0121,
    zc_delete_item_from_cart = 0x0125,
    zc_cartoff = 0x012b,
    zc_ack_additem_to_cart = 0x012c,
    zc_add_item_to_cart = 0x0b45,
    // Vending (rathena clif_openvendingreq, clif_vendinglist, vending.cpp).
    cz_req_openstore2 = 0x01b2,
    cz_req_closestore = 0x012e,
    cz_req_buy_frommc = 0x0130,
    cz_pc_purchase_itemlist_frommc2 = 0x0801,
    zc_openstore = 0x012d,
    zc_store_entry = 0x0131,
    zc_disappear_entry = 0x0132,
    zc_pc_purchase_result_frommc = 0x0135,
    zc_deleteitem_from_mcstore2 = 0x09e5,
    zc_ack_openstore2 = 0x0a28,
    zc_pc_purchase_itemlist_frommc = 0x0b3d,
    zc_pc_purchase_myitemlist = 0x0b40,
    // Guilds (rathena clif_guild_*, clif_parse_Guild*, clif_parse_CreateGuild).
    cz_req_guild_menu = 0x014f,
    cz_req_leave_guild = 0x0159,
    cz_req_make_guild = 0x0165,
    cz_join_guild = 0x016b,
    cz_guild_chat = 0x017e,
    cz_req_join_guild2 = 0x0916,
    cz_req_disorganize_guild = 0x015d,
    cz_req_ban_guild = 0x015b,
    cz_guild_notice = 0x016e,
    zc_ack_ban_guild = 0x0a82,
    cz_reqname = 0x0368,
    // Buying stores (rathena buyingstore.cpp, clif_buyingstore_*).
    zc_open_buying_store = 0x0810,
    cz_req_open_buying_store = 0x0811,
    zc_failed_open_buying_store = 0x0812,
    zc_myitemlist_buying_store = 0x0813,
    zc_buying_store_entry = 0x0814,
    cz_req_close_buying_store = 0x0815,
    zc_disappear_buying_store_entry = 0x0816,
    cz_req_click_to_buying_store = 0x0817,
    zc_ack_itemlist_buying_store = 0x0818,
    cz_req_trade_buying_store = 0x0819,
    zc_failed_trade_buying_store_to_buyer = 0x081a,
    zc_item_delete_buying_store = 0x081c,
    zc_failed_trade_buying_store_to_seller = 0x0824,
    zc_update_item_from_buying_store2 = 0x09e6,
    // Store search (rathena searchstore.cpp, clif_search_store_info_*).
    cz_search_store_info = 0x0835,
    zc_search_store_info_failed = 0x0837,
    cz_search_store_info_next_page = 0x0838,
    zc_open_search_store_info = 0x083a,
    cz_close_search_store_info = 0x083b,
    cz_ssilist_item_click = 0x083c,
    zc_ssilist_item_click_ack = 0x083d,
    zc_search_store_info_ack = 0x0b64,
    zc_msg_state_change = 0x0196,
    zc_msg_state_change2 = 0x0983,
    zc_efst_set_enter = 0x0984,
    zc_ack_reqnameall2 = 0x0a30,
    zc_ack_disorganize_guild_result = 0x015e,
    zc_result_make_guild = 0x0167,
    zc_ack_req_join_guild = 0x0169,
    zc_req_join_guild = 0x016a,
    zc_guild_notice = 0x016f,
    zc_guild_chat = 0x017f,
    zc_update_charstat = 0x01f2,
    zc_update_gdid = 0x02f7,
    zc_ack_leave_guild = 0x0a83,
    zc_guild_info = 0x0b7b,
    // Guild positions (rathena clif_guild_position*, clif_parse_GuildChange*).
    cz_req_change_memberpos = 0x0155,
    zc_ack_req_change_members = 0x0156,
    zc_position_info = 0x0160,
    cz_reg_change_guild_positioninfo = 0x0161,
    zc_position_id_name_info = 0x0166,
    zc_ack_change_guild_positioninfo = 0x0174,
    zc_guild_skillinfo = 0x0162,
    // Alliances and enemies (rathena clif_guild_*alliance*, *opposition*).
    zc_myguild_basic_info = 0x014c,
    // Emblems (rathena clif_guild_emblem, clif_parse_GuildRequestEmblem,
    // clif_parse_GuildChangeEmblem, clif_guild_emblem_area).
    cz_req_guild_emblem_img = 0x0151,
    zc_guild_emblem_img = 0x0152,
    cz_register_guild_emblem_img = 0x0153,
    zc_change_guild = 0x0b47,
    // A numbered effect on a unit (rathena clif_specialeffect,
    // clif_specialeffect_value; IDs as in doc/effect_list.txt).
    zc_notify_effect2 = 0x01f3,
    // Ground skill units (rathena clif_getareachar_skillunit, clif_skill_delunit).
    zc_skill_entry5 = 0x09ca,
    zc_skill_disappear = 0x0120,
    // A map cell changed type (rathena clif_changemapcell).
    zc_update_mapinfo = 0x0192,
    zc_notify_effect3 = 0x0b69,
    // Spirit spheres / coins around a unit (rathena clif_spiritball).
    zc_spirits = 0x01d0,
    zc_spirits2 = 0x01e1,
    zc_spirits_attribute = 0x08cf, // Kagerou / Oboro charms (packets.yaml)
    cz_req_ally_guild = 0x0170,
    zc_req_ally_guild = 0x0171,
    cz_ally_guild = 0x0172,
    zc_ack_req_ally_guild = 0x0173,
    cz_req_hostile_guild = 0x0180,
    zc_ack_req_hostile_guild = 0x0181,
    cz_req_delete_related_guild = 0x0183,
    zc_delete_related_guild = 0x0184,
    zc_membermgr_info = 0x0b7d,
};

class ProtocolError : public std::runtime_error {
public:
    using std::runtime_error::runtime_error;
};

// Packet ID -> total length; -1 marks a variable-length packet, whose total
// length is the uint16 at offset 2.
class PacketLengths {
public:
    // Reads every "0xXXXX ... N" pair from roBrowserLegacy's
    // packets*_len_*.js ("length_list[0x0064] = 55;"), Hercules'
    // packets*_len_*.h ("packetLen(0x0064, 55)") or the generated
    // protocol/packet_lengths_*.txt ("0x0064 55"). Later entries win.
    // Returns how many entries were read.
    std::size_t load_text(std::string_view text);
    void set(std::uint16_t id, int length) { lengths_[id] = length; }
    [[nodiscard]] std::optional<int> length(std::uint16_t id) const;
    [[nodiscard]] std::size_t size() const { return lengths_.size(); }

private:
    std::unordered_map<std::uint16_t, int> lengths_;
};

// Lengths of the packets this module decodes, from rathena's structs
// (compiled at PACKETVER 20260219, see the packet document §3). Applied on
// top of a loaded table so the flow does not depend on it for these.
void add_known_lengths(PacketLengths& lengths);

// Splits a TCP byte stream into whole packets.
class PacketReader {
public:
    explicit PacketReader(const PacketLengths& lengths) : lengths_(&lengths) {}
    void feed(std::span<const std::uint8_t> bytes);
    // The next complete packet, or nothing until more bytes arrive. Throws
    // ProtocolError for an ID missing from the length table: guessing would
    // misalign the rest of the stream.
    [[nodiscard]] std::optional<Bytes> next();
    // The next n raw bytes (the char server's 4-byte account ID that has no
    // packet ID), or nothing until they arrive.
    [[nodiscard]] std::optional<Bytes> take(std::size_t n);
    [[nodiscard]] std::size_t buffered() const { return buffer_.size() - offset_; }

private:
    const PacketLengths* lengths_;
    Bytes buffer_;
    std::size_t offset_ = 0;
};

[[nodiscard]] std::uint16_t packet_id(std::span<const std::uint8_t> packet);

// --- login ---------------------------------------------------------------

[[nodiscard]] Bytes encode_login(std::string_view user, std::string_view password,
                                 std::uint32_t version = packet_version, std::uint8_t client_type = 0);

struct CharServer {
    std::string ip; // dotted quad
    std::uint16_t port = 0;
    std::string name;
    std::uint16_t users = 0;
};

struct LoginAccepted {
    std::uint32_t login_id1 = 0, account_id = 0, login_id2 = 0;
    std::uint8_t sex = 0;
    std::vector<CharServer> servers;
    // AC_ACCEPT_LOGIN token at 47 (WEB_AUTH_TOKEN_LENGTH 17, rathena
    // src/common/packets.hpp PACKET_AC_ACCEPT_LOGIN): the web server's
    // AuthToken (emblem upload, social.md).
    std::string web_token;
};

[[nodiscard]] LoginAccepted decode_login_accepted(std::span<const std::uint8_t> packet);
// AC_REFUSE_LOGIN error code.
[[nodiscard]] std::uint32_t decode_login_refused(std::span<const std::uint8_t> packet);
// SC_NOTIFY_BAN / HC_REFUSE_ENTER / ZC_REFUSE_ENTER: the byte at offset 2.
[[nodiscard]] std::uint8_t decode_result_byte(std::span<const std::uint8_t> packet);

// --- char server ---------------------------------------------------------

[[nodiscard]] Bytes encode_char_enter(const LoginAccepted& login);

// Appearance IDs as rathena sends them (view IDs, 0 = nothing equipped).
struct Look {
    std::uint16_t job = 0, hair = 0;
    std::uint32_t weapon = 0, shield = 0;
    std::uint16_t head_top = 0, head_mid = 0, head_bottom = 0, robe = 0;
    std::uint16_t hair_palette = 0, body_palette = 0;
    std::uint8_t sex = 0;
    bool operator==(const Look&) const = default;
};

struct CharacterInfo {
    std::uint32_t char_id = 0;
    std::string name;
    std::uint8_t slot = 0;
    std::uint16_t job = 0, base_level = 0;
    std::int64_t hp = 0, max_hp = 0;
    std::string map; // e.g. "prontera.gat"
    std::uint8_t sex = 0;
    std::uint16_t speed = 0;
    Look look;
    // CHARACTER_INFO compiled at 20260219: exp 4 (int64), money 12, jobexp 16
    // (int64), joblevel 24, jobpoint (status points) 48, sp 66, maxsp 74,
    // sppoint (skill points) 94, Str..Luk 132..137.
    std::int64_t base_exp = 0, job_exp = 0, sp = 0, max_sp = 0;
    std::int32_t zeny = 0, job_level = 0;
    std::int16_t status_point = 0, skill_point = 0;
    std::array<std::uint8_t, 6> stats{};
    // effectstate: mounts, madogear, cart. The map server does not repeat it when the character enters.
    std::uint32_t option = 0;
};

inline constexpr std::size_t character_info_size = 175;
[[nodiscard]] std::vector<CharacterInfo> decode_character_list(std::span<const std::uint8_t> packet);

struct PincodeState {
    std::uint32_t seed = 0, account_id = 0;
    std::uint16_t result = 0; // 0 passed (or pincode disabled)
};
[[nodiscard]] PincodeState decode_pincode_state(std::span<const std::uint8_t> packet);

[[nodiscard]] Bytes encode_select_char(std::uint8_t slot);
[[nodiscard]] Bytes encode_char_ping(std::uint32_t account_id);

struct ZoneServer {
    std::uint32_t char_id = 0;
    std::string map;
    std::string ip;
    std::uint16_t port = 0;
};
[[nodiscard]] ZoneServer decode_zone_server(std::span<const std::uint8_t> packet);

// --- map server ----------------------------------------------------------

// CZ_ENTER2. rathena reads the client time at offset 14 and Hercules at 18
// (packet document §3.4); both get the tick.
[[nodiscard]] Bytes encode_map_enter(std::uint32_t account_id, std::uint32_t char_id, std::uint32_t login_id1,
                                     std::uint32_t client_tick, std::uint8_t sex);
// The sex is the account's: the char server checks CZ_ENTER2 against it (char_clif.cpp node->sex), not the character's.
[[nodiscard]] Bytes encode_map_enter(const LoginAccepted& login, std::uint32_t char_id, std::uint32_t client_tick);

struct MapAccepted {
    std::uint32_t server_tick = 0;
    std::uint16_t x = 0, y = 0;
    std::uint8_t direction = 0;
};
[[nodiscard]] MapAccepted decode_map_accepted(std::span<const std::uint8_t> packet);

struct MapMove {
    std::string map;
    std::uint16_t x = 0, y = 0;
};
[[nodiscard]] MapMove decode_map_move(std::span<const std::uint8_t> packet);

[[nodiscard]] std::uint32_t decode_account_id(std::span<const std::uint8_t> packet); // ZC_AID
[[nodiscard]] Bytes encode_actor_init();
[[nodiscard]] Bytes encode_request_time(std::uint32_t client_tick);
[[nodiscard]] std::uint32_t decode_server_time(std::span<const std::uint8_t> packet); // ZC_NOTIFY_TIME

// --- movement and units in sight ------------------------------------------

struct Cell {
    std::uint16_t x = 0, y = 0;
    bool operator==(const Cell&) const = default;
};

// CZ_REQUEST_MOVE2: walk to a cell; rathena answers with ZC_NOTIFY_PLAYERMOVE.
[[nodiscard]] Bytes encode_request_move(Cell target);

struct Move {
    std::uint32_t start_time = 0;
    Cell from, to;
};
[[nodiscard]] Move decode_player_move(std::span<const std::uint8_t> packet); // ZC_NOTIFY_PLAYERMOVE (self)

struct Stop {
    std::uint32_t id = 0;
    Cell at;
};
[[nodiscard]] Stop decode_stop_move(std::span<const std::uint8_t> packet); // ZC_STOPMOVE

struct Vanish {
    std::uint32_t id = 0;
    std::uint8_t type = 0; // 0 out of sight, 1 died, 2 logged out, 3 teleported
};
[[nodiscard]] Vanish decode_vanish(std::span<const std::uint8_t> packet); // ZC_NOTIFY_VANISH

struct DirectionChange {
    std::uint32_t id = 0;
    std::uint16_t head_direction = 0;
    std::uint8_t direction = 0;
};
[[nodiscard]] DirectionChange decode_change_direction(std::span<const std::uint8_t> packet);

// Parameter variable IDs (rathena/src/map/map.hpp enum _sp).
enum Parameter : std::uint16_t {
    sp_speed = 0, sp_base_exp = 1, sp_job_exp = 2, sp_hp = 5, sp_max_hp = 6, sp_sp = 7, sp_max_sp = 8,
    sp_status_point = 9, sp_base_level = 11, sp_skill_point = 12,
    sp_str = 13, sp_agi = 14, sp_vit = 15, sp_int = 16, sp_dex = 17, sp_luk = 18,
    sp_zeny = 20, sp_next_base_exp = 22, sp_next_job_exp = 23, sp_weight = 24, sp_max_weight = 25,
    sp_ustr = 32, sp_uagi = 33, sp_uvit = 34, sp_uint = 35, sp_udex = 36, sp_uluk = 37,
    sp_atk1 = 41, sp_atk2 = 42, sp_matk1 = 43, sp_matk2 = 44, sp_def1 = 45, sp_def2 = 46, sp_mdef1 = 47,
    sp_mdef2 = 48, sp_hit = 49, sp_flee1 = 50, sp_flee2 = 51, sp_critical = 52, sp_aspd = 53, sp_job_level = 55,
};

struct ParameterChange {
    std::uint16_t id = 0; // Parameter
    std::int64_t value = 0;
};
// ZC_PAR_CHANGE (0x00b0, int32), ZC_LONGPAR_CHANGE (0x00b1, int32),
// ZC_LONGLONGPAR_CHANGE (0x0acb, int64: experience) and ZC_STATUS_CHANGE
// (0x00be, uint8: the cost of the next point in a stat).
[[nodiscard]] ParameterChange decode_parameter(std::span<const std::uint8_t> packet);

// ZC_STATUS (0x00bd, 44 bytes): the whole status window at once.
struct StatusSummary {
    std::int16_t points = 0;                // unspent status points
    std::array<std::uint8_t, 6> stats{};    // STR AGI VIT INT DEX LUK (capped at 255)
    std::array<std::uint8_t, 6> costs{};    // status points the next +1 costs
    std::int16_t atk = 0, atk_bonus = 0, matk_max = 0, matk_min = 0, def = 0, def_bonus = 0, mdef = 0,
                 mdef_bonus = 0, hit = 0, flee = 0, flee_bonus = 0, critical = 0, aspd = 0, aspd_bonus = 0;
};
[[nodiscard]] StatusSummary decode_status(std::span<const std::uint8_t> packet);

// ZC_COUPLESTATUS (0x0141): a stat (sp_str..sp_luk) and its bonus.
struct CoupleStatus {
    std::uint32_t id = 0;
    std::int32_t base = 0, bonus = 0;
};
[[nodiscard]] CoupleStatus decode_couple_status(std::span<const std::uint8_t> packet);

// CZ_STATUS_CHANGE (0x00bb): spend points on stat id (sp_str..sp_luk).
[[nodiscard]] Bytes encode_status_up(std::uint16_t id, std::uint8_t amount);
// ZC_STATUS_CHANGE_ACK (0x00bc): the stat's new value (capped at 255) on success.
struct StatusUpResult {
    std::uint16_t id = 0;
    bool ok = false;
    std::uint8_t value = 0;
};
[[nodiscard]] StatusUpResult decode_status_up_result(std::span<const std::uint8_t> packet);

// ZC_NOTIFY_EFFECT (0x019b): rathena e_notify_effect (0 base level up,
// 1 job level up, 2/3 refine fail/success, ...).
struct NotifyEffect {
    std::uint32_t id = 0;
    std::uint32_t effect = 0;
};
[[nodiscard]] NotifyEffect decode_notify_effect(std::span<const std::uint8_t> packet);

// Unit object types (rathena/src/map/clif.cpp clif_bl_type).
// npc2 (0xC): an NPC drawn with a monster sprite (rathena clif_bl_type,
// PACKETVER >= 20170726); roBrowserLegacy Entity.TYPE_NPC2 talks like an NPC
// (src/Controls/EntityControl.js).
enum class UnitKind : std::uint8_t { player = 0x0, npc = 0x6, monster = 0x5, item = 0x2, skill = 0x3, pet = 0x7, homunculus = 0x8, mercenary = 0x9, elemental = 0xA, npc2 = 0xC };

// ZC_NOTIFY_STANDENTRY / NEWENTRY / MOVEENTRY (0x09ff, 0x09fe, 0x09fd).
struct UnitEntry {
    std::uint8_t kind = 0;
    // id is the unit's block ID that every later packet (move, stop, vanish)
    // refers to; for players it is the account ID. char_id is 0 for non-players.
    std::uint32_t id = 0, char_id = 0;
    std::uint16_t speed = 0;
    Look look;
    std::uint16_t head_direction = 0;
    Cell at;                 // standing cell, or the start of the walk
    std::uint8_t direction = 0; // server direction (0 north, counter-clockwise)
    std::optional<Cell> walking_to;
    std::uint32_t move_start_time = 0;
    std::uint16_t level = 0;
    // Monsters only, and only once damaged (rathena monster_hp_bars_info);
    // -1 otherwise.
    std::int32_t hp = -1, max_hp = -1;
    // isBoss right after HP: rathena e_mob_bosstype (0 none, 1 mini-boss,
    // 2 MVP; mob.cpp get_bosstype) for monsters and pets, 0 otherwise.
    std::uint8_t is_boss = 0;
    // rathena view_data dead_sit (clif_set_unit_idle): 0 standing, 1 dead,
    // 2 sitting. Only the idle entry carries it; the others are always 0.
    std::uint8_t state = 0;
    std::string name;
    // rathena sc.opt1 (body: 1 stone, 2 freeze, 3 stun, 4 sleep, 6 stone
    // wait), sc.opt2 (health bits: 1 poison, 2 curse, 4 silence, 0x10 blind)
    // and sc.option (effect bits: 2 hide, 4 cloak, 0x40 invisible, 0x4000
    // chase walk), at 15, 17 and 19 in all three entries.
    std::uint16_t body_state = 0, health_state = 0;
    std::uint32_t option = 0;
    // GUID at 49 and GEmblemVer (u16) at 53, 4 later in the walking entry.
    std::uint32_t guild_id = 0;
    std::uint16_t emblem = 0;
};
inline constexpr std::uint8_t unit_dead = 1, unit_sitting = 2;
// ZC_STATE_CHANGE (0x0229, 15 bytes): AID 2, body 6, health 8, option 10,
// PK mode 14 (rathena clif_changeoption_target).
struct UnitState {
    std::uint32_t id = 0;
    std::uint16_t body_state = 0, health_state = 0;
    std::uint32_t option = 0;
};
[[nodiscard]] UnitState decode_unit_state(std::span<const std::uint8_t> packet);
[[nodiscard]] UnitEntry decode_unit_entry(std::span<const std::uint8_t> packet);

// ZC_HP_INFO (0x0977): a monster's HP after it takes damage
// (rathena/src/map/clif.cpp clif_monster_hp_bar).
struct HpInfo {
    std::uint32_t id = 0;
    std::int32_t hp = 0, max_hp = 0;
};
[[nodiscard]] HpInfo decode_hp_info(std::span<const std::uint8_t> packet);

// --- combat ----------------------------------------------------------------

// rathena e_damage_type (rathena/src/map/clif.hpp).
enum DamageType : std::uint8_t {
    dmg_normal = 0, dmg_pickup_item = 1, dmg_sit_down = 2, dmg_stand_up = 3, dmg_endure = 4, dmg_splash = 5,
    dmg_single = 6, dmg_repeat = 7, dmg_multi_hit = 8, dmg_multi_hit_endure = 9, dmg_critical = 10,
    dmg_lucky_dodge = 11, dmg_touch = 12, dmg_multi_hit_critical = 13, dmg_splash_endure = 14,
};

// CZ_REQUEST_ACT2: attack once (dmg_normal) or keep attacking (dmg_repeat).
[[nodiscard]] Bytes encode_attack(std::uint32_t target, bool continuous = true);
// CZ_REQUEST_ACT2 with target 0: sit down (dmg_sit_down) or stand up
// (dmg_stand_up). rathena needs Basic Skill level 3 to sit
// (clif_parse_ActionRequest_sub, battle_config basic_skill_check).
[[nodiscard]] Bytes encode_sit(bool sit);
// CZ_CHANGE_DIRECTION2 (0x0361, 5 bytes at PACKETVER 20260219: rathena
// clif_shuffle.hpp:4731, the last definition, protocol/packets.yaml): turn
// the own character. head_dir is rathena's head_dir (0 straight, 1 / 2 head
// turned), server_direction is a rathena direction (0 north ...
// counter-clockwise). clif_parse_ChangeDir reads a byte at 2 and at 4 and
// calls pc_setdir with no sit check (rathena clif.cpp:11608-11619).
[[nodiscard]] Bytes encode_change_direction(std::uint8_t head_dir, unsigned server_direction);
// CZ_CANCEL_LOCKON: stop a continuous attack.
[[nodiscard]] Bytes encode_stop_attack();
// CZ_RESTART: 0 respawns at the save point after death, 1 returns to
// character select.
[[nodiscard]] Bytes encode_restart(std::uint8_t type);

// ZC_NOTIFY_ACT3 (0x08c8): an attack, sitting or standing.
struct Damage {
    std::uint32_t source = 0, target = 0, start_time = 0;
    std::int32_t attack_motion_ms = 0, damage_motion_ms = 0, damage = 0, left_damage = 0;
    bool sp_damage = false;
    std::int16_t hits = 0;
    std::uint8_t type = 0; // DamageType
};
[[nodiscard]] Damage decode_damage(std::span<const std::uint8_t> packet);

// ZC_ATTACK_FAILURE_FOR_DISTANCE: the target is out of reach; the client is
// expected to walk closer and ask again.
struct AttackOutOfRange {
    std::uint32_t target = 0;
    Cell target_at, from;
    std::int16_t range = 0;
};
[[nodiscard]] AttackOutOfRange decode_attack_out_of_range(std::span<const std::uint8_t> packet);
// ZC_ACK_TOUSESKILL (0x0110, 14 bytes): a refused skill. Sitting without
// Basic Skill 3 answers skill 1 (NV_BASIC), cause 0 (level), btype 2.
struct SkillFailure {
    std::uint16_t skill = 0;
    std::int32_t btype = 0;
    std::uint32_t item = 0;
    std::uint8_t cause = 0;
};
[[nodiscard]] SkillFailure decode_skill_failure(std::span<const std::uint8_t> packet);

// --- chat ------------------------------------------------------------------

// CZ_REQUEST_CHAT: rathena only accepts "<own name> : <text>"
// (clif_process_message, rathena/src/map/clif.cpp).
[[nodiscard]] Bytes encode_chat(std::string_view name, std::string_view text);
// CZ_WHISPER: name 4 (24 bytes), message 28.
[[nodiscard]] Bytes encode_whisper(std::string_view to, std::string_view text);

struct ChatLine {
    std::uint32_t id = 0;  // speaker (0 when the packet has none)
    std::string text;      // as sent, e.g. "Name : hello"
    std::uint32_t color = 0; // 0xRRGGBB where the packet has one, else 0
};
// ZC_NOTIFY_CHAT (0x008d), ZC_NOTIFY_PLAYERCHAT (0x008e), ZC_BROADCAST
// (0x009a), ZC_BROADCAST2 (0x01c3) and ZC_NPC_CHAT (0x02c1, BGR colour
// turned into RGB). Text stops at the first NUL.
[[nodiscard]] ChatLine decode_chat(std::span<const std::uint8_t> packet);

// ZC_WHISPER (0x09de): senderGID 4, sender 8 (24 bytes), isAdmin 32, message 33.
struct Whisper {
    std::uint32_t from_id = 0;
    std::string from, text;
    bool admin = false;
};
[[nodiscard]] Whisper decode_whisper(std::span<const std::uint8_t> packet);
// ZC_ACK_WHISPER (0x09df): 0 sent, 1 not online, 2 ignored, 3 everyone ignored.
[[nodiscard]] std::uint8_t decode_whisper_result(std::span<const std::uint8_t> packet);

// ZC_MSG (0x0291) and ZC_MSG_COLOR (0x09cd): a line of the client's
// msgstringtable by its zero-based index.
struct TableMessage {
    std::uint16_t id = 0;
    std::uint32_t color = 0; // 0xRRGGBB for ZC_MSG_COLOR, else 0
};
[[nodiscard]] TableMessage decode_table_message(std::span<const std::uint8_t> packet);

// --- equipment -------------------------------------------------------------

// rathena equip_pos (common/mmo.hpp): bits of InventoryItem::location and
// wear_state.
namespace equip {
inline constexpr std::uint32_t head_low = 0x1, hand_r = 0x2, garment = 0x4, acc_l = 0x80, armor = 0x10,
                               hand_l = 0x20, shoes = 0x40, acc_r = 0x8, head_top = 0x100, head_mid = 0x200,
                               costume_head_top = 0x400, costume_head_mid = 0x800, costume_head_low = 0x1000,
                               costume_garment = 0x2000, ammo = 0x8000;
}

// CZ_REQ_WEAR_EQUIP (0x0998): index 2, position 4 (the slots to wear it in).
[[nodiscard]] Bytes encode_wear_equip(std::uint16_t index, std::uint32_t location);
// CZ_REQ_TAKEOFF_EQUIP (0x00ab): index 2.
[[nodiscard]] Bytes encode_takeoff_equip(std::uint16_t index);
// CZ_ITEM_THROW (0x0363 at 20260219): index 2, amount 4.
[[nodiscard]] Bytes encode_drop_item(std::uint16_t index, std::uint16_t amount);

// ZC_REQ_WEAR_EQUIP_ACK (0x0999): index 2, wearLocation 4, sprite 8,
// result 10 (rathena ITEM_EQUIP_ACK_OK 0, FAILLEVEL 1, FAIL 2).
struct WearResult {
    std::uint16_t index = 0;
    std::uint32_t location = 0;
    std::uint16_t sprite = 0;
    std::uint8_t result = 0;
};
[[nodiscard]] WearResult decode_wear_result(std::span<const std::uint8_t> packet);
// ZC_REQ_TAKEOFF_EQUIP_ACK (0x099a): index 2, wearLocation 4, flag 8 (0 is
// success at this version: rathena clif_unequipitemack inverts it).
struct TakeoffResult {
    std::uint16_t index = 0;
    std::uint32_t location = 0;
    bool ok = false;
};
[[nodiscard]] TakeoffResult decode_takeoff_result(std::span<const std::uint8_t> packet);
// ZC_EQUIP_ARROW (0x013c): index 2.
[[nodiscard]] std::uint16_t decode_equip_arrow(std::span<const std::uint8_t> packet);

// ZC_SPRITE_CHANGE (0x01d7, 15 bytes): AID 2, type 6 (rathena enum _look,
// map/map.hpp), val 7, val2 11. For LOOK_WEAPON (2) val is the weapon and
// val2 the shield.
struct SpriteChange {
    std::uint32_t id = 0;
    std::uint8_t type = 0;
    std::uint32_t value = 0, value2 = 0;
};
[[nodiscard]] SpriteChange decode_sprite_change(std::span<const std::uint8_t> packet);
// Applies a sprite change to a look; false when the type is not one a look keeps.
bool apply_sprite_change(Look& look, const SpriteChange& change);

// ZC_RESURRECTION (0x0148): the unit with this ID stood up alive again.
[[nodiscard]] std::uint32_t decode_resurrection(std::span<const std::uint8_t> packet);

// --- hotkeys ---------------------------------------------------------------

// One hotkey slot (rathena hotkey_data): an item by item ID (count unused) or
// a skill by skill ID and level. id 0 is an empty slot.
struct Hotkey {
    bool skill = false;
    std::uint32_t id = 0;
    std::uint16_t count = 0;
    bool operator==(const Hotkey&) const = default;
};
inline constexpr std::size_t hotkeys_per_tab = 38; // rathena MAX_HOTKEYS at this version
// ZC_SHORTCUT_KEY_LIST (0x0b20, 271 bytes): rotate 2 (the row shown), tab 3,
// then 38 slots of 7 bytes from 5.
struct HotkeyList {
    std::uint8_t row = 0;
    std::uint16_t tab = 0;
    std::vector<Hotkey> keys;
};
[[nodiscard]] HotkeyList decode_hotkey_list(std::span<const std::uint8_t> packet);
// CZ_SHORTCUT_KEY_CHANGE2 (0x0b21, 13 bytes): tab 2, index 4, slot 6.
[[nodiscard]] Bytes encode_hotkey_change(std::uint16_t tab, std::uint16_t index, const Hotkey& key);
// CZ_SHORTCUTKEYBAR_ROTATE2 (0x0b22, 5 bytes): tab 2, rowshift 4.
[[nodiscard]] Bytes encode_hotkey_row(std::uint16_t tab, std::uint8_t row);

// --- parties ---------------------------------------------------------------

struct PartyMember {
    std::uint32_t account_id = 0, char_id = 0;
    std::string name, map;
    bool leader = false, online = false;
    std::uint16_t job = 0, level = 0;
    std::uint16_t x = 0, y = 0; // ZC_ADD_MEMBER_TO_GROUP only
};
// ZC_GROUP_LIST (0x0ae5, variable): partyName 4 (24 bytes), then 54-byte
// members: AID 0, GID 4, playerName 8, mapName 32 (16 bytes), leader 48
// (0 = leader), offline 49, class 50, baseLevel 52.
struct PartyList {
    std::string name;
    std::vector<PartyMember> members;
};
[[nodiscard]] PartyList decode_party_list(std::span<const std::uint8_t> packet);
// ZC_ADD_MEMBER_TO_GROUP (0x0ae4, 89 bytes): AID 2, GID 6, leader 10, class
// 14, baseLevel 16, x 18, y 20, offline 22, partyName 23, playerName 47,
// mapName 71. Returns the member and the party name.
[[nodiscard]] std::pair<PartyMember, std::string> decode_party_member(std::span<const std::uint8_t> packet);
// ZC_ACK_MAKE_GROUP (0x00fa, 3 bytes): 0 made, 1 name taken, 2 already in a
// party, 3 not on this map.
[[nodiscard]] std::uint8_t decode_party_made(std::span<const std::uint8_t> packet);
// ZC_PARTY_JOIN_REQ (0x02c6, 30 bytes): GRID 2, groupName 6.
struct PartyInvite {
    std::uint32_t party_id = 0;
    std::string party_name;
};
[[nodiscard]] PartyInvite decode_party_invite(std::span<const std::uint8_t> packet);
// ZC_PARTY_JOIN_REQ_ACK (0x02c5, 30 bytes): characterName 2, result 26
// (rathena e_party_invite_reply: 0 in another party, 1 refused, 2 accepted,
// 3 full, 4 same account, 5 blocks invites, 7 offline, ...).
struct PartyInviteResult {
    std::string name;
    std::uint32_t result = 0;
};
[[nodiscard]] PartyInviteResult decode_party_invite_result(std::span<const std::uint8_t> packet);
// ZC_DELETE_MEMBER_FROM_GROUP (0x0105, 31 bytes): AID 2, characterName 6,
// result 30 (0 left, 1 expelled, ...).
struct PartyLeft {
    std::uint32_t account_id = 0;
    std::string name;
    std::uint8_t result = 0;
};
[[nodiscard]] PartyLeft decode_party_left(std::span<const std::uint8_t> packet);
// ZC_NOTIFY_HP_TO_GROUPM (0x080e, 14 bytes): AID 2, hp 6, maxhp 10.
struct PartyHp {
    std::uint32_t account_id = 0;
    std::int32_t hp = 0, max_hp = 0;
};
[[nodiscard]] PartyHp decode_party_hp(std::span<const std::uint8_t> packet);
// ZC_NOTIFY_CHAT_PARTY (0x0109, variable): AID 4, "name : text" from 8.
[[nodiscard]] ChatLine decode_party_chat(std::span<const std::uint8_t> packet);

// CZ_MAKE_GROUP2 (0x01e8, 28 bytes): name 2, item_pickup 26, item_share 27.
[[nodiscard]] Bytes encode_party_create(std::string_view name, bool share_pickup = false, bool share_items = false);
// CZ_PARTY_JOIN_REQ (0x02c4, 26 bytes): character name 2.
[[nodiscard]] Bytes encode_party_invite(std::string_view name);
// CZ_PARTY_JOIN_REQ_ACK (0x02c7, 7 bytes): party_id 2, flag 6 (1 = join).
[[nodiscard]] Bytes encode_party_reply(std::uint32_t party_id, bool accept);
// CZ_REQ_LEAVE_GROUP (0x0100, 2 bytes).
[[nodiscard]] Bytes encode_party_leave();
// CZ_REQ_EXPEL_GROUP_MEMBER (0x0103, 30 bytes): AID 2, name 6.
[[nodiscard]] Bytes encode_party_expel(std::uint32_t account_id, std::string_view name);
// CZ_REQUEST_CHAT_PARTY (0x0108, variable): "name : text" from 4, like
// CZ_REQUEST_CHAT (rathena clif_process_message).
[[nodiscard]] Bytes encode_party_chat(std::string_view name, std::string_view message);

// --- NPC illustrations -----------------------------------------------------

// ZC_SHOW_IMAGE (0x01b3, 67 bytes): image 2 (64 bytes), type 66 (0 bottom
// left, 1 bottom middle, 2 bottom right, 3 and 4 centre, 255 clear).
struct CutIn {
    std::string image;
    std::uint8_t type = 0;
};
[[nodiscard]] CutIn decode_cutin(std::span<const std::uint8_t> packet);

// ZC_COMPASS (0x0144, 23 bytes): npcId 2, type 6 (0 for 15 seconds, 1 until
// the map changes, 2 remove), xPos 10, yPos 14, id 18, color 19 (0x00RRGGBB).
struct CompassMark {
    std::uint32_t npc = 0, type = 0, x = 0, y = 0;
    std::uint8_t id = 0;
    std::uint32_t color = 0;
};
[[nodiscard]] CompassMark decode_compass(std::span<const std::uint8_t> packet);
// ZC_NOTIFY_POSITION_TO_GROUPM (0x0107, 10 bytes): AID 2, xPos 6, yPos 8.
struct PartyPosition {
    std::uint32_t account_id = 0;
    std::uint16_t x = 0, y = 0;
};
[[nodiscard]] PartyPosition decode_party_position(std::span<const std::uint8_t> packet);

// --- chat rooms ------------------------------------------------------------

// CZ_CREATE_CHATROOM (0x00d5, variable): limit 4, type 6 (1 public),
// password 7 (8 bytes), title from 15.
[[nodiscard]] Bytes encode_chatroom_create(std::string_view title, std::uint16_t limit, bool open = true,
                                           std::string_view password = {});
// CZ_REQ_ENTER_ROOM (0x00d9, 14 bytes): chat_id 2, password 6 (8 bytes).
[[nodiscard]] Bytes encode_chatroom_enter(std::uint32_t chat_id, std::string_view password = {});
// CZ_EXIT_ROOM (0x00e3, 2 bytes).
[[nodiscard]] Bytes encode_chatroom_exit();
// CZ_CHANGE_CHATROOM (0x00de): the owner's new settings, laid out as
// CZ_CREATE_CHATROOM. An empty password makes the room public.
[[nodiscard]] Bytes encode_chatroom_settings(std::string_view title, std::uint16_t limit, std::string_view password);
// CZ_REQ_ROLE_CHANGE (0x00e0, 30 bytes): role 2 (unused), name 6.
[[nodiscard]] Bytes encode_chatroom_give(std::string_view name);
// CZ_REQ_EXPEL_MEMBER (0x00e2, 26 bytes): name 2.
[[nodiscard]] Bytes encode_chatroom_kick(std::string_view name);
// ZC_ROOM_NEWENTRY (0x00d7) and ZC_CHANGE_CHATROOM (0x00df), variable:
// owner 4, id 8, limit 12, users 14, type 16 (0 password, 1 public,
// 2 NPC waiting room, 3 not clickable), title from 17.
struct ChatRoom {
    std::uint32_t owner = 0, id = 0;
    std::uint16_t limit = 0, users = 0;
    std::uint8_t type = 0;
    std::string title;
};
[[nodiscard]] ChatRoom decode_chatroom(std::span<const std::uint8_t> packet);
// ZC_ENTER_ROOM (0x00db, variable): chatId 4, then 28-byte members: flag 0
// (0 owner), name 4.
struct ChatRoomMember {
    std::string name;
    bool owner = false;
};
struct ChatRoomEntered {
    std::uint32_t id = 0;
    std::vector<ChatRoomMember> members;
};
[[nodiscard]] ChatRoomEntered decode_chatroom_entered(std::span<const std::uint8_t> packet);
// ZC_MEMBER_NEWENTRY (0x00dc, 28 bytes): count 2, name 4.
// ZC_MEMBER_EXIT (0x00dd, 29 bytes): count 2, name 4, kicked 28.
// ZC_ROLE_CHANGE (0x00e1, 30 bytes): flag 2 (0 owner), name 6.
struct ChatRoomChange {
    std::uint16_t count = 0;
    std::string name;
    bool kicked = false, owner = false;
};
[[nodiscard]] ChatRoomChange decode_chatroom_member(std::span<const std::uint8_t> packet);
// ZC_ACK_CREATE_CHATROOM (0x00d6), ZC_REFUSE_ENTER_ROOM (0x00da): one byte
// at 2. ZC_DESTROY_ROOM (0x00d8, 6 bytes): chatId 2.
[[nodiscard]] std::uint32_t decode_chatroom_value(std::span<const std::uint8_t> packet);

// --- cart ------------------------------------------------------------------

// CZ_MOVE_ITEM_FROM_BODY_TO_CART (0x0126) and CZ_MOVE_ITEM_FROM_CART_TO_BODY
// (0x0127), 8 bytes: index 2, amount 4. The cart list comes as inventory
// packets with type 1 (inventory_cart); ZC_ADD_ITEM_TO_CART (0x0b45) and
// ZC_DELETE_ITEM_FROM_CART (0x0125) have the storage packets' layouts, so
// decode_storage_added and decode_storage_removed read them.
[[nodiscard]] Bytes encode_cart_put(std::uint16_t index, std::uint32_t amount);
[[nodiscard]] Bytes encode_cart_take(std::uint16_t index, std::uint32_t amount);
// CZ_MOVE_ITEM_FROM_STORE_TO_CART (0x0128) and CZ_MOVE_ITEM_FROM_CART_TO_STORE
// (0x0129), 8 bytes: index 2 (storage or cart index), amount 4. Both need the
// storage open and a cart (rathena clif_parse_MoveFromKafraToCart).
[[nodiscard]] Bytes encode_storage_to_cart(std::uint16_t index, std::uint32_t amount);
[[nodiscard]] Bytes encode_cart_to_storage(std::uint16_t index, std::uint32_t amount);
// ZC_NOTIFY_CARTITEM_COUNTINFO (0x0121, 14 bytes): count 2, max count 4,
// weight 6, max weight 10.
struct CartCount {
    std::uint16_t count = 0, max_count = 0;
    std::uint32_t weight = 0, max_weight = 0;
};
[[nodiscard]] CartCount decode_cart_count(std::span<const std::uint8_t> packet);

// One random option of an item (rathena ItemOptions; index 0: an empty place).
// The names are twRO's addrandomoptionnametable.lub, by index.
struct ItemOption {
    std::int16_t index = 0, value = 0;
    std::uint8_t param = 0;
};
using ItemOptions = std::array<ItemOption, 5>; // MAX_ITEM_OPTIONS

// --- vending ---------------------------------------------------------------

// What a vendor sells: index is the cart index (seller) or the shop's index
// (buyer, which is the vendor's cart index too).
struct VendItem {
    std::uint16_t index = 0, amount = 0;
    std::uint32_t price = 0, item_id = 0;
    std::uint8_t type = 0, refine = 0;
    bool identified = true;
    // shoptip56: the cards, the random options and the enchant grade, for
    // the item tooltip (ZC_PC_PURCHASE_ITEMLIST_FROMMC only).
    std::array<std::uint32_t, 4> cards{};
    ItemOptions options{};
    std::uint8_t grade = 0;
};
// CZ_REQ_OPENSTORE2 (0x01b2, variable): title 4 (80 bytes), result 84 (1
// open), then 8-byte entries from 85: index, amount (u16), price (u32).
[[nodiscard]] Bytes encode_vend_open(std::string_view title, const std::vector<VendItem>& items);
// The same packet with result 0 and no items: the vending setup was closed
// without opening a shop (Vending.js cancel button). rathena then clears
// state.prevend and the work-in-progress lock (clif_parse_OpenVending);
// without it every later skill request is dropped.
[[nodiscard]] Bytes encode_vend_cancel();
// CZ_REQ_CLOSESTORE (0x012e, 2 bytes).
[[nodiscard]] Bytes encode_vend_close();
// CZ_REQ_BUY_FROMMC (0x0130, 6 bytes): AID 2.
[[nodiscard]] Bytes encode_vend_browse(std::uint32_t account_id);
// CZ_PC_PURCHASE_ITEMLIST_FROMMC2 (0x0801, variable): AID 4, UniqueID 8,
// then 4-byte entries from 12: amount, index.
[[nodiscard]] Bytes encode_vend_buy(std::uint32_t account_id, std::uint32_t vend_id,
                                    const std::vector<VendItem>& items);
// ZC_STORE_ENTRY (0x0131, 86 bytes): AID 2, title 6 (80 bytes).
struct VendSign {
    std::uint32_t account_id = 0;
    std::string title;
};
[[nodiscard]] VendSign decode_vend_sign(std::span<const std::uint8_t> packet);
// ZC_PC_PURCHASE_ITEMLIST_FROMMC (0x0b3d, variable): AID 4, venderId 8, then
// 64-byte entries from 12: price 0, amount 4, index 6, type 8, itemId 9,
// identified 13, cards 15 (4 x u32), options 31 (5 x {index i16, value i16,
// param u8}), refine 62, grade 63 (offsets from compiling rathena at 20260219;
// packets_struct.hpp PACKET_ZC_PC_PURCHASE_ITEMLIST_FROMMC_sub).
struct VendList {
    std::uint32_t account_id = 0, vend_id = 0;
    std::vector<VendItem> items;
};
[[nodiscard]] VendList decode_vend_list(std::span<const std::uint8_t> packet);
// ZC_PC_PURCHASE_MYITEMLIST (0x0b40, variable): AID 4, then 58-byte entries
// from 8: price 0, index 4, amount 6, type 8, itemId 9.
[[nodiscard]] VendList decode_vend_own_list(std::span<const std::uint8_t> packet);
// ZC_DELETEITEM_FROM_MCSTORE2 (0x09e5, 18 bytes): index 2, amount 4,
// buyer CID 6, date 10, zeny 14.
struct VendSold {
    std::uint16_t index = 0, amount = 0;
    std::uint32_t buyer = 0, zeny = 0;
};
[[nodiscard]] VendSold decode_vend_sold(std::span<const std::uint8_t> packet);
// ZC_PC_PURCHASE_RESULT_FROMMC (0x0135, 7 bytes): index 2, amount 4, result 6.
[[nodiscard]] std::uint8_t decode_vend_buy_result(std::span<const std::uint8_t> packet);

// --- buying stores ---------------------------------------------------------
// Layouts compiled from rathena packets_struct.hpp at PACKETVER 20260219.

// What a buying store wants: item, how many more, and the unit price.
struct BuyStoreItem {
    std::uint32_t item_id = 0;
    std::uint16_t amount = 0;
    std::uint32_t price = 0;
};
// CZ_REQ_OPEN_BUYING_STORE (0x0811, variable): length 2, Zeny limit 4, result
// 8 (1 open), name 9 (80 bytes), then 10-byte entries from 89: item ID (u32),
// amount (u16), price (u32).
[[nodiscard]] Bytes encode_buystore_open(std::uint32_t zeny_limit, std::string_view title,
                                         const std::vector<BuyStoreItem>& items);
// CZ_REQ_CLOSE_BUYING_STORE (0x0815, 2 bytes).
[[nodiscard]] Bytes encode_buystore_close();
// CZ_REQ_CLICK_TO_BUYING_STORE (0x0817, 6 bytes): AID 2.
[[nodiscard]] Bytes encode_buystore_browse(std::uint32_t account_id);
// CZ_REQ_TRADE_BUYING_STORE (0x0819, variable): AID 4, store ID 8, then
// 8-byte entries from 12: inventory index (u16), item ID (u32), amount (u16).
struct BuyStoreSale {
    std::uint16_t index = 0;
    std::uint32_t item_id = 0;
    std::uint16_t amount = 0;
};
[[nodiscard]] Bytes encode_buystore_sell(std::uint32_t account_id, std::uint32_t store_id,
                                         const std::vector<BuyStoreSale>& items);
// ZC_MYITEMLIST_BUYING_STORE (0x0813): AID 4, Zeny limit 8, entries from 12.
// ZC_ACK_ITEMLIST_BUYING_STORE (0x0818): AID 4, store ID 8, Zeny limit 12,
// entries from 16. Entries are 11 bytes: price (u32), amount (u16), type,
// item ID (u32).
struct BuyStoreList {
    std::uint32_t account_id = 0, store_id = 0, zeny_limit = 0;
    std::vector<BuyStoreItem> items;
};
[[nodiscard]] BuyStoreList decode_buystore_list(std::span<const std::uint8_t> packet);
// ZC_UPDATE_ITEM_FROM_BUYING_STORE2 (0x09e6, 24 bytes): item 2, amount sold in
// this trade 6, Zeny paid 8, Zeny limit left 12, seller CID 16, time 20.
struct BuyStoreUpdate {
    std::uint32_t item_id = 0;
    std::uint16_t amount = 0;
    std::uint32_t zeny = 0, zeny_limit = 0;
};
[[nodiscard]] BuyStoreUpdate decode_buystore_update(std::span<const std::uint8_t> packet);
// ZC_ITEM_DELETE_BUYING_STORE (0x081c, 10 bytes): inventory index 2, amount
// 4, unit price 6 (the seller's side of a sale).
struct BuyStoreSold {
    std::uint16_t index = 0, amount = 0;
    std::uint32_t price = 0;
};
[[nodiscard]] BuyStoreSold decode_buystore_sold(std::span<const std::uint8_t> packet);

// --- store search ----------------------------------------------------------
// Layouts compiled from rathena packets_struct.hpp at PACKETVER 20260219.

// CZ_SEARCH_STORE_INFO (0x0835, variable): length 2, type 4 (0 vending, 1
// buying stores), max price 5, min price 9 (0: no limit), item count 13, card
// count 14, then item IDs and card IDs (u32 each) from 15.
// Vending results must carry one of the cards; buying stores ignore cards
// (rathena buyingstore_searchall).
[[nodiscard]] Bytes encode_store_search(bool buying, std::uint32_t min_price, std::uint32_t max_price,
                                        const std::vector<std::uint32_t>& items,
                                        const std::vector<std::uint32_t>& cards = {});
// CZ_SEARCH_STORE_INFO_NEXT_PAGE (0x0838) and CZ_CLOSE_SEARCH_STORE_INFO
// (0x083b), 2 bytes each.
[[nodiscard]] Bytes encode_store_search_next();
[[nodiscard]] Bytes encode_store_search_close();
// CZ_SSILIST_ITEM_CLICK (0x083c, 14 bytes): AID 2, store ID 6, item ID 10.
[[nodiscard]] Bytes encode_store_search_click(std::uint32_t account_id, std::uint32_t store_id, std::uint32_t item_id);
// ZC_SEARCH_STORE_INFO_ACK (0x0b64, variable): first page 4, next page 5,
// uses left 6, then 142-byte entries from 7: store ID 0, AID 4, shop name 8
// (80 bytes), item ID 88, type 92, price 93, amount 97, cards 99, refine
// 140, grade 141.
struct StoreSearchHit {
    std::uint32_t store_id = 0, account_id = 0, item_id = 0, price = 0;
    std::uint16_t amount = 0;
    std::uint8_t refine = 0;
    std::string shop;
};
struct StoreSearchResult {
    bool first_page = true, more = false;
    std::uint8_t uses = 0;
    std::vector<StoreSearchHit> hits;
};
[[nodiscard]] StoreSearchResult decode_store_search(std::span<const std::uint8_t> packet);

// --- guilds ----------------------------------------------------------------

// Status icons (rathena clif_status_change_sub, clif_efst_status_change):
// ZC_MSG_STATE_CHANGE (0x0196, 9 bytes) and ZC_MSG_STATE_CHANGE2 (0x0983, 29
// bytes): type 2, unit ID 4, on 8 (0x0983 adds ticks 9 and 13, val1 17).
// ZC_EFST_SET_ENTER (0x0984, 28 bytes), for units coming into sight: unit ID
// 2, type 6, ticks 8 and 12, val1 16.
struct StatusIcon {
    std::uint32_t id = 0;
    std::uint16_t type = 0;
    bool on = false;
    std::int32_t val1 = 0;
    std::uint32_t remaining_ms = 0; // 0 when the packet has no time (0x0196)
};
[[nodiscard]] StatusIcon decode_status_icon(std::span<const std::uint8_t> packet);
// EFST_ON_PUSH_CART (rathena status.hpp, compiled at PACKETVER 20260219);
// val1 is the cart type.
inline constexpr std::uint16_t efst_on_push_cart = 673;
// CZ_REQNAME (0x0368, 6 bytes): unit ID 2 (clif_parse_GetCharNameRequest).
[[nodiscard]] Bytes encode_name_request(std::uint32_t id);
// ZC_ACK_REQNAMEALL2 (0x0a30, 106 bytes): ID 2, name 6, party 30, guild 54,
// position 78, title ID 102. rathena clif_name sends it for players.
struct NameAll {
    std::uint32_t id = 0;
    std::string name, party, guild, position;
};
[[nodiscard]] NameAll decode_name_all(std::span<const std::uint8_t> packet);

// CZ_REQ_MAKE_GUILD (0x0165, 30 bytes): char ID 2, name 6.
[[nodiscard]] Bytes encode_guild_create(std::uint32_t char_id, std::string_view name);
// CZ_REQ_JOIN_GUILD2 (0x0916, 26 bytes): name 2.
[[nodiscard]] Bytes encode_guild_invite(std::string_view name);
// CZ_JOIN_GUILD (0x016b, 10 bytes): guild ID 2, answer 6 (u32, 1 join).
[[nodiscard]] Bytes encode_guild_reply(std::uint32_t guild_id, bool accept);
// CZ_REQ_LEAVE_GUILD (0x0159, 54 bytes): guild ID 2, AID 6, CID 10,
// reason 14 (40 bytes).
[[nodiscard]] Bytes encode_guild_leave(std::uint32_t guild_id, std::uint32_t account_id, std::uint32_t char_id,
                                       std::string_view reason);
// CZ_REQ_DISORGANIZE_GUILD (0x015d, 42 bytes): key 2 (40 bytes, the guild's
// name). The answer ZC_ACK_DISORGANIZE_GUILD_RESULT (0x015e, 6 bytes) has the
// result at 2 (0 done, 1 wrong name, 2 members left).
[[nodiscard]] Bytes encode_guild_break(std::string_view name);
// CZ_REQ_BAN_GUILD (0x015b, 54 bytes): guild ID 2, AID 6, CID 10, reason 14
// (40 bytes). The guild hears ZC_ACK_BAN_GUILD3 (0x0a82, 46 bytes): reason 2,
// CID 42 (CID is last here, first in ZC_ACK_LEAVE_GUILD2).
[[nodiscard]] Bytes encode_guild_expel(std::uint32_t guild_id, std::uint32_t account_id, std::uint32_t char_id,
                                       std::string_view reason);
// CZ_GUILD_NOTICE (0x016e, 186 bytes): guild ID 2, subject 6 (60), notice 66
// (120). The guild hears ZC_GUILD_NOTICE.
[[nodiscard]] Bytes encode_guild_set_notice(std::uint32_t guild_id, std::string_view subject, std::string_view notice);
// CZ_REQ_GUILD_MENU (0x014f, 6 bytes): type 2 (u32: 0 basic info, 1 members).
[[nodiscard]] Bytes encode_guild_info_request(std::uint32_t type);
// CZ_GUILD_CHAT (0x017e): laid out as CZ_REQUEST_CHAT ("name : text").
[[nodiscard]] Bytes encode_guild_chat(std::string_view name, std::string_view message);
// ZC_UPDATE_GDID (0x02f7, 47 bytes): guild ID 2, emblem 6, mode 10, master
// 14, inter SID 15, name 19, master CID 43.
struct GuildBelong {
    std::uint32_t guild_id = 0, emblem = 0;
    bool is_master = false;
    std::string name;
};
[[nodiscard]] GuildBelong decode_guild_belong(std::span<const std::uint8_t> packet);
// ZC_GUILD_INFO (0x0b7b, 118 bytes): GDID 2, level 6, members 10, max 14,
// average level 18, exp 22, max exp 26, ..., name 46, land 70, zeny 86,
// master CID 90, master name 94.
struct GuildInfo {
    std::uint32_t guild_id = 0, level = 0, members = 0, max_members = 0, exp = 0, max_exp = 0;
    std::string name, master;
};
[[nodiscard]] GuildInfo decode_guild_info(std::span<const std::uint8_t> packet);
// ZC_MEMBERMGR_INFO (0x0b7d, variable): 58-byte members from 4: AID 0,
// CID 4, job 14, level 16, state 22 (1 online), position 26, name 34.
struct GuildMember {
    std::uint32_t account_id = 0, char_id = 0;
    std::uint16_t job = 0, level = 0;
    bool online = false;
    std::string name;
    std::uint32_t position = 0; // positionID at 26
};
// A guild position: rights (GUILD_PERM_INVITE 0x01, EXPEL 0x10, STORAGE
// 0x100, rathena mmo.hpp), the share of members' experience paid to the
// guild, and the title. Position 0 is the master's.
inline constexpr std::uint32_t guild_perm_invite = 0x01, guild_perm_expel = 0x10, guild_perm_storage = 0x100;
struct GuildPosition {
    std::uint32_t id = 0, mode = 0, ranking = 0, pay_rate = 0;
    std::string name;
};
// ZC_POSITION_ID_NAME_INFO (0x0166): 28-byte entries from 4: id, name (24).
[[nodiscard]] std::vector<GuildPosition> decode_guild_position_names(std::span<const std::uint8_t> packet);
// ZC_POSITION_INFO (0x0160): 16-byte entries from 4: id, mode, ranking, pay
// rate. ZC_ACK_CHANGE_GUILD_POSITIONINFO (0x0174): 40-byte entries, the same
// plus name (24) at 16.
[[nodiscard]] std::vector<GuildPosition> decode_guild_positions(std::span<const std::uint8_t> packet);
// CZ_REG_CHANGE_GUILD_POSITIONINFO (0x0161): 40-byte entries from 4 as in
// 0x0174 (rathena clif_parse_GuildChangePositionInfo; only the master).
[[nodiscard]] Bytes encode_guild_change_positions(const std::vector<GuildPosition>& positions);
// CZ_REQ_CHANGE_MEMBERPOS (0x0155) and ZC_ACK_REQ_CHANGE_MEMBERS (0x0156):
// 12-byte entries from 4: AID, CID, position. Position 0 hands the
// guild over (guild_gm_change).
struct GuildMemberPosition {
    std::uint32_t account_id = 0, char_id = 0, position = 0;
};
// ZC_GUILD_SKILLINFO (0x0162): skill points 4, then 37-byte entries from 6:
// id (u16), inf (u32), level 6, sp 8, range 10, name 12 (24), up flag 36
// (rathena clif_guild_skillinfo; only the master gets up flags). Guild skill
// IDs start at 10000 (GD_SKILLBASE) and go up with CZ_UPGRADE_SKLVL.
struct GuildSkill {
    std::uint16_t id = 0, level = 0;
    bool upgradable = false;
    std::string name;
    std::uint32_t inf = 0; // target type (inf_passive 0, inf_self, ...)
};
struct GuildSkills {
    std::uint16_t points = 0;
    std::vector<GuildSkill> skills;
};
[[nodiscard]] GuildSkills decode_guild_skills(std::span<const std::uint8_t> packet);
inline constexpr std::uint16_t guild_skill_base = 10000;
// ZC_MYGUILD_BASIC_INFO (0x014c): 32-byte entries from 4: relation (0 ally,
// 1 enemy), guild ID, guild name (24).
struct GuildRelation {
    std::uint32_t relation = 0, guild_id = 0;
    std::string name;
};
[[nodiscard]] std::vector<GuildRelation> decode_guild_relations(std::span<const std::uint8_t> packet);
// CZ_REQ_ALLY_GUILD (0x0170, 14 bytes): the other master's AID 2, own AID 6,
// own CID 10. CZ_REQ_HOSTILE_GUILD (0x0180, 6 bytes): the other's AID 2. Both
// only from a master, to a player in sight (rathena map_id2sd).
[[nodiscard]] Bytes encode_guild_ally_request(std::uint32_t target, std::uint32_t self, std::uint32_t char_id);
[[nodiscard]] Bytes encode_guild_hostile(std::uint32_t target);
// ZC_REQ_ALLY_GUILD (0x0171, 30 bytes): inviter AID 2, inviter's guild 6.
struct AllyInvite {
    std::uint32_t account_id = 0;
    std::string guild;
};
[[nodiscard]] AllyInvite decode_ally_invite(std::span<const std::uint8_t> packet);
// CZ_ALLY_GUILD (0x0172, 10 bytes): inviter AID 2, answer 6 (1 accept).
[[nodiscard]] Bytes encode_guild_ally_answer(std::uint32_t inviter, bool accept);
// CZ_REQ_DELETE_RELATED_GUILD (0x0183, 10 bytes): guild ID 2, relation 6.
// ZC_DELETE_RELATED_GUILD (0x0184, 10 bytes): the same fields.
[[nodiscard]] Bytes encode_guild_delete_relation(std::uint32_t guild_id, std::uint32_t relation);
// CZ_REQ_GUILD_EMBLEM_IMG (0x0151, 6 bytes): guild ID 2. The map server
// answers with ZC_GUILD_EMBLEM_IMG (0x0152): guild ID 4, emblem version 8,
// then the zlib-compressed BMP from 12; nothing when the guild has none.
[[nodiscard]] Bytes encode_guild_emblem_request(std::uint32_t guild_id);
struct GuildEmblem {
    std::uint32_t guild_id = 0, emblem = 0;
    std::vector<std::uint8_t> data; // compressed
};
[[nodiscard]] GuildEmblem decode_guild_emblem(std::span<const std::uint8_t> packet);
// CZ_REGISTER_GUILD_EMBLEM_IMG (0x0153): length 2, compressed BMP from 4.
// rathena clif_validate_emblem inflates it into at most 1800 bytes and wants
// a BMP header whose size field matches; only the master may send it.
[[nodiscard]] Bytes encode_guild_emblem_upload(std::span<const std::uint8_t> compressed);
// ZC_CHANGE_GUILD (0x0b47, 14 bytes): guild ID 2, emblem version 6, AID 10;
// sent to the area round a unit whose guild or emblem changed.
struct GuildChange {
    std::uint32_t guild_id = 0, emblem = 0, account_id = 0;
};
[[nodiscard]] GuildChange decode_guild_change(std::span<const std::uint8_t> packet);
// ZC_NOTIFY_EFFECT2 (0x01f3, 10 bytes): AID 2, effect 6. ZC_NOTIFY_EFFECT3
// (0x0b69, 18 bytes): the same plus a value (u64) at 10.
struct UnitEffect {
    std::uint32_t id = 0, effect = 0;
};
[[nodiscard]] UnitEffect decode_unit_effect(std::span<const std::uint8_t> packet);
// ZC_SPIRITS (0x01d0) / ZC_SPIRITS2 (0x01e1), 8 bytes: AID 2, count (u16) 6.
struct Spirits {
    std::uint32_t id = 0;
    std::uint16_t count = 0;
};
[[nodiscard]] Spirits decode_spirits(std::span<const std::uint8_t> packet);
// ZC_SPIRITS_ATTRIBUTE (0x08cf), 10 bytes: AID 2, type (i16) 6, count (i16) 8
// (rathena packets.hpp:625-631). type: 0 none, 1 water, 2 earth, 3 fire,
// 4 wind (e_spirit_charm_type, map.hpp:429-433). Decoded by packets.yaml.
struct SpiritCharms {
    std::uint32_t id = 0;
    std::int16_t type = 0;
    std::int16_t count = 0;
};
[[nodiscard]] SpiritCharms decode_spirit_charms(std::span<const std::uint8_t> packet);
// ZC_SKILL_ENTRY5 (0x09ca, 23 bytes): length 2, unit ID 4, creator 8, x 12,
// y 14, unit type (UNT_*) 16, range 20, visible 21, skill level 22.
// ZC_SKILL_DISAPPEAR (0x0120, 6 bytes): unit ID 2.
struct SkillUnit {
    std::uint32_t id = 0, creator = 0, type = 0;
    Cell at;
    std::uint8_t range = 0, level = 0;
    bool visible = false;
};
[[nodiscard]] SkillUnit decode_skill_unit(std::span<const std::uint8_t> packet);
[[nodiscard]] std::uint32_t decode_skill_unit_gone(std::span<const std::uint8_t> packet);
// ZC_UPDATE_MAPINFO (0x0192, 24 bytes): x 2, y 4, type 6 (GAT cell type),
// map name 8 (16 bytes, with ".gat").
struct MapCellChange {
    Cell at;
    std::uint16_t type = 0;
    std::string map;
};
[[nodiscard]] MapCellChange decode_map_cell(std::span<const std::uint8_t> packet);
// zlib streams for emblems; inflate stops at limit bytes (empty on error).
[[nodiscard]] std::vector<std::uint8_t> deflate_bytes(std::span<const std::uint8_t> data);
[[nodiscard]] std::vector<std::uint8_t> inflate_bytes(std::span<const std::uint8_t> data, std::size_t limit);
[[nodiscard]] Bytes encode_guild_change_member_positions(const std::vector<GuildMemberPosition>& members);
[[nodiscard]] std::vector<GuildMemberPosition> decode_guild_member_positions(std::span<const std::uint8_t> packet);
[[nodiscard]] std::vector<GuildMember> decode_guild_members(std::span<const std::uint8_t> packet);
// ZC_REQ_JOIN_GUILD (0x016a, 30 bytes): guild ID 2, name 6.
struct GuildInvite {
    std::uint32_t guild_id = 0;
    std::string name;
};
[[nodiscard]] GuildInvite decode_guild_invite(std::span<const std::uint8_t> packet);
// ZC_GUILD_NOTICE (0x016f, 182 bytes): subject 2 (60), notice 62 (120).
[[nodiscard]] std::pair<std::string, std::string> decode_guild_notice(std::span<const std::uint8_t> packet);
// ZC_ACK_LEAVE_GUILD2 (0x0a83, 46 bytes): CID 2, reason 6.
// ZC_UPDATE_CHARSTAT2 (0x01f2, 20 bytes): AID 2, CID 6, state 10 (u32).
struct GuildMemberState {
    std::uint32_t account_id = 0, char_id = 0;
    bool online = false;
};
[[nodiscard]] GuildMemberState decode_guild_member_state(std::span<const std::uint8_t> packet);

// --- friends ---------------------------------------------------------------

struct Friend {
    std::uint32_t account_id = 0, char_id = 0;
    std::string name;
};
// CZ_ADD_FRIENDS (0x0202, 26 bytes): name 2.
[[nodiscard]] Bytes encode_friend_add(std::string_view name);
// CZ_ACK_REQ_ADD_FRIENDS (0x0208, 14 bytes): AID 2, CID 6, reply 10 (u32,
// 1 accept, 0 refuse).
[[nodiscard]] Bytes encode_friend_reply(std::uint32_t account_id, std::uint32_t char_id, bool accept);
// CZ_DELETE_FRIENDS (0x0203, 10 bytes): AID 2, CID 6.
[[nodiscard]] Bytes encode_friend_remove(std::uint32_t account_id, std::uint32_t char_id);
// ZC_FRIENDS_LIST (0x0201, variable): 32-byte entries from 4: AID, CID,
// name (24; the name is there again from PACKETVER 20200902).
[[nodiscard]] std::vector<Friend> decode_friends(std::span<const std::uint8_t> packet);
// ZC_FRIENDS_STATE (0x0206, 35 bytes): AID 2, CID 6, offline 10, name 11.
struct FriendState {
    Friend who;
    bool online = false;
};
[[nodiscard]] FriendState decode_friend_state(std::span<const std::uint8_t> packet);
// ZC_REQ_ADD_FRIENDS (0x0207, 34 bytes): AID 2, CID 6, name 10.
[[nodiscard]] Friend decode_friend_request(std::span<const std::uint8_t> packet);
// ZC_ADD_FRIENDS_LIST (0x0209, 36 bytes): result 2 (u16: 0 added, 1 refused,
// 2 own list full, 3 their list full), AID 4, CID 8, name 12.
struct FriendAdded {
    std::uint16_t result = 0;
    Friend who;
};
[[nodiscard]] FriendAdded decode_friend_added(std::span<const std::uint8_t> packet);
// ZC_DELETE_FRIENDS (0x020a, 10 bytes): AID 2, CID 6.
[[nodiscard]] Friend decode_friend_removed(std::span<const std::uint8_t> packet);

// --- emotions --------------------------------------------------------------

// CZ_REQ_EMOTION (0x00bf, 3 bytes): emotion_type 2 (rathena emotion_type).
[[nodiscard]] Bytes encode_emotion(std::uint8_t type);
// ZC_EMOTION (0x00c0, 7 bytes): GID 2, type 6.
struct EmotionShown {
    std::uint32_t id = 0;
    std::uint8_t type = 0;
};
[[nodiscard]] EmotionShown decode_emotion(std::span<const std::uint8_t> packet);

// --- NPC shops -------------------------------------------------------------

// ZC_SELECT_DEALTYPE (0x00c4): npcId 2. Answer CZ_ACK_SELECT_DEALTYPE
// (0x00c5): GID 2, type 6 (0 buy, 1 sell).
[[nodiscard]] std::uint32_t decode_deal_type(std::span<const std::uint8_t> packet);
[[nodiscard]] Bytes encode_deal_type(std::uint32_t npc, bool sell);

// ZC_PC_PURCHASE_ITEMLIST (0x0b77): 19-byte entries from 4: itemId 0,
// price 4, discountPrice 8, itemType 12 (then view sprite and location).
struct ShopItem {
    std::uint32_t item_id = 0;
    std::int32_t price = 0, discount_price = 0;
    std::uint8_t type = 0;
};
[[nodiscard]] std::vector<ShopItem> decode_buy_list(std::span<const std::uint8_t> packet);
// ZC_PC_SELL_ITEMLIST (0x00c7): 10-byte entries from 4: index 0, price 2,
// overcharge 6 (the price after the Overcharge skill).
struct SellItem {
    std::uint16_t index = 0;
    std::int32_t price = 0, overcharge = 0;
};
[[nodiscard]] std::vector<SellItem> decode_sell_list(std::span<const std::uint8_t> packet);

// CZ_PC_PURCHASE_ITEMLIST (0x00c8): 6-byte entries from 4: amount 0, itemId 2.
struct BuyOrder {
    std::uint16_t amount = 0;
    std::uint32_t item_id = 0;
};
[[nodiscard]] Bytes encode_buy(std::span<const BuyOrder> orders);
// CZ_PC_SELL_ITEMLIST (0x00c9): 4-byte entries from 4: index 0, amount 2.
struct SellOrder {
    std::uint16_t index = 0, amount = 0;
};
[[nodiscard]] Bytes encode_sell(std::span<const SellOrder> orders);
// ZC_PC_PURCHASE_RESULT (0x00ca) and ZC_PC_SELL_RESULT (0x00cb): result 2
// (0 success; for buying rathena e_purchase_result: 1 money, 2 weight,
// 3 count, 4 stock, ...).
[[nodiscard]] std::uint8_t decode_shop_result(std::span<const std::uint8_t> packet);

// --- NPC dialogs -----------------------------------------------------------

[[nodiscard]] Bytes encode_contact_npc(std::uint32_t npc);             // CZ_CONTACTNPC, type 1
[[nodiscard]] Bytes encode_next_dialog(std::uint32_t npc);             // CZ_REQ_NEXT_SCRIPT
// CZ_CHOOSE_MENU: choice is 1-based; 0xff cancels the conversation.
[[nodiscard]] Bytes encode_choose_menu(std::uint32_t npc, std::uint8_t choice);
[[nodiscard]] Bytes encode_input_number(std::uint32_t npc, std::int32_t value); // CZ_INPUT_EDITDLG
[[nodiscard]] Bytes encode_input_text(std::uint32_t npc, std::string_view value); // CZ_INPUT_EDITDLGSTR
[[nodiscard]] Bytes encode_close_dialog(std::uint32_t npc);            // CZ_CLOSE_DIALOG

// Every NPC dialog packet from the server, flattened.
struct NpcDialog {
    enum class Kind { say, next, close, menu, number, text, clear } kind = Kind::say;
    std::uint32_t npc = 0;
    std::string message;              // say: one line, with ^RRGGBB codes
    std::vector<std::string> options; // menu: split at ':'
};
[[nodiscard]] NpcDialog decode_npc_dialog(std::span<const std::uint8_t> packet);

// rathena e_skill_inf (map/skill.hpp): how a skill picks its target.
enum SkillTarget : std::uint32_t {
    inf_passive = 0x00, inf_attack = 0x01, inf_ground = 0x02, inf_self = 0x04, inf_support = 0x10, inf_trap = 0x20,
};

// One SKILLDATA entry (ZC_SKILLINFO_LIST, ZC_ADD_SKILL, ZC_SKILLINFO_UPDATE2).
struct SkillEntry {
    std::uint16_t id = 0;
    std::uint32_t target = 0; // SkillTarget bits
    std::uint16_t level = 0, sp = 0, range = 0;
    std::string name; // rathena's skill name, e.g. NV_BASIC
    bool upgradable = false;
};
[[nodiscard]] std::vector<SkillEntry> decode_skill_list(std::span<const std::uint8_t> packet);
// ZC_ADD_SKILL, ZC_SKILLINFO_UPDATE2 and ZC_SKILLINFO_UPDATE; the last has
// no target type or name (target is left 0).
[[nodiscard]] SkillEntry decode_skill_entry(std::span<const std::uint8_t> packet);
[[nodiscard]] std::uint16_t decode_skill_delete(std::span<const std::uint8_t> packet); // ZC_SKILLINFO_DELETE

[[nodiscard]] Bytes encode_upgrade_skill(std::uint16_t skill);
[[nodiscard]] Bytes encode_use_skill(std::uint16_t level, std::uint16_t skill, std::uint32_t target);
[[nodiscard]] Bytes encode_use_skill_ground(std::uint16_t level, std::uint16_t skill, Cell at);

// ZC_USESKILL_ACK (0x0b1a): a unit starts casting; delay is the cast time in ms.
struct SkillCast {
    std::uint32_t source = 0, target = 0;
    Cell at;
    std::uint16_t skill = 0;
    std::uint32_t element = 0, delay = 0;
};
[[nodiscard]] SkillCast decode_skill_cast(std::span<const std::uint8_t> packet);

// ZC_NOTIFY_SKILL (0x01de): a skill hit; damage < 0 or action 9 for no
// damage shown (rathena clif_skill_damage).
struct SkillHit {
    std::uint16_t skill = 0;
    std::uint32_t source = 0, target = 0, start = 0;
    std::int32_t attack_motion = 0, attacked_motion = 0, damage = 0;
    std::int16_t level = 0, count = 0;
    std::uint8_t action = 0;
};
[[nodiscard]] SkillHit decode_skill_hit(std::span<const std::uint8_t> packet);

// ZC_USE_SKILL (0x09cb): a skill without damage (heals, buffs).
struct SkillUsed {
    std::uint16_t skill = 0;
    std::int32_t level = 0;
    std::uint32_t target = 0, source = 0;
    bool ok = false;
};
[[nodiscard]] SkillUsed decode_skill_used(std::span<const std::uint8_t> packet);

// ZC_NOTIFY_GROUNDSKILL (0x0117).
struct GroundSkill {
    std::uint16_t skill = 0;
    std::uint32_t source = 0;
    std::int16_t level = 0;
    Cell at;
};
[[nodiscard]] GroundSkill decode_ground_skill(std::span<const std::uint8_t> packet);

// ZC_SKILL_POSTDELAY (0x043d): the skill cannot be used again for delay ms.
struct SkillDelay {
    std::uint16_t skill = 0;
    std::uint32_t delay = 0;
};
[[nodiscard]] SkillDelay decode_skill_delay(std::span<const std::uint8_t> packet);
[[nodiscard]] std::uint32_t decode_dispel(std::span<const std::uint8_t> packet); // ZC_DISPEL: cast cancelled

// ZC_COMBODELAY (0x01d2): unit 2, delay 6 (ms). rathena skill.cpp skill_combo
// sends it to the area when a combo opens: the next combo skill may be used
// after delay ms (the canact delay), while SC_COMBO lasts (delay + 300 ms,
// status.cpp SC_COMBO with combo_delay_rate 100).
struct ComboDelay {
    std::uint32_t unit = 0;
    std::uint32_t delay = 0;
};
[[nodiscard]] ComboDelay decode_combo_delay(std::span<const std::uint8_t> packet);

// ZC_RECOVERY (0x0a27): HP (sp_hp) or SP (sp_sp) restored by amount.
struct Recovery {
    std::uint16_t id = 0;
    std::int32_t amount = 0;
};
[[nodiscard]] Recovery decode_recovery(std::span<const std::uint8_t> packet);
[[nodiscard]] std::int16_t decode_attack_range(std::span<const std::uint8_t> packet); // ZC_ATTACK_RANGE

// --- inventory -------------------------------------------------------------

// rathena item_types (rathena/src/common/mmo.hpp).
enum ItemType : std::uint8_t {
    it_healing = 0, it_usable = 2, it_etc = 3, it_armor = 4, it_weapon = 5, it_card = 6, it_petegg = 7,
    it_petarmor = 8, it_ammo = 10, it_delayconsume = 11, it_shadowgear = 12, it_cash = 18,
};

// One inventory slot. index is the client index (server index + 2,
// rathena clif.cpp client_index) that every later packet refers to.
struct InventoryItem {
    std::uint16_t index = 0;
    std::uint32_t item_id = 0;
    std::uint8_t type = 0;   // ItemType
    std::uint16_t amount = 0;
    std::uint32_t location = 0;   // slots it can be worn in (equipment only)
    std::uint32_t wear_state = 0; // slots it is worn in now; 0 when not worn
    std::uint8_t refine = 0;
    bool identified = true, equipment = false;
    // The rest of rathena's item fields (skill-hit-items): EQUIPSLOTINFO
    // cards (also a forged or named item's maker data, rathena clif_addcards),
    // the random options (ItemOptions, clif_add_random_options), grade
    // (enchantgrade), HireExpireDate, bindOnEquipType, the view
    // (wItemSpriteNumber / look), and the Flag bits.
    std::array<std::uint32_t, 4> cards{};
    using Option = ItemOption;
    ItemOptions options{};
    std::uint8_t option_count = 0, grade = 0;
    std::int32_t expire_time = 0;
    std::uint16_t bind_on_equip = 0, look = 0;
    bool damaged = false, favorite = false, place_etc_tab = false;
};
// ZC_INVENTORY_ITEMLIST_NORMAL (0x0b09) or _EQUIP (0x0b39); inventory type
// 0 is the character's own bag (rathena e_inventory_type INVTYPE_INVENTORY).
struct InventoryList {
    std::uint8_t inventory_type = 0;
    std::vector<InventoryItem> items;
};
[[nodiscard]] InventoryList decode_inventory_list(std::span<const std::uint8_t> packet);

// ZC_ITEM_THROW_ACK (0x00af) and ZC_DELETE_ITEM_FROM_BODY (0x07fa): amount
// items left the slot.
struct ItemRemoved {
    std::uint16_t index = 0, amount = 0;
};
[[nodiscard]] ItemRemoved decode_item_removed(std::span<const std::uint8_t> packet);

// --- storage ---------------------------------------------------------------

// rathena e_inventory_type (map/clif.cpp): the type byte of ZC_INVENTORY_START
// and the item lists.
inline constexpr std::uint8_t inventory_bag = 0, inventory_cart = 1, inventory_storage = 2, inventory_guild_storage = 3;
// CZ_MOVE_ITEM_FROM_BODY_TO_STORE (0x0364) and _FROM_STORE_TO_BODY (0x0365),
// 8 bytes: index 2, amount 4. CZ_CLOSE_STORE (0x00f7, 2 bytes).
[[nodiscard]] Bytes encode_storage_put(std::uint16_t index, std::uint32_t amount);
[[nodiscard]] Bytes encode_storage_take(std::uint16_t index, std::uint32_t amount);
[[nodiscard]] Bytes encode_storage_close();
// ZC_ADD_ITEM_TO_STORE (0x0b44, 58 bytes): index 2, amount 4, itemId 8,
// itemType 12, identified 13, refine 56.
[[nodiscard]] InventoryItem decode_storage_added(std::span<const std::uint8_t> packet);
// ZC_DELETE_ITEM_FROM_STORE (0x00f6, 8 bytes): index 2, amount 4.
[[nodiscard]] ItemRemoved decode_storage_removed(std::span<const std::uint8_t> packet);
// ZC_NOTIFY_STOREITEM_COUNTINFO (0x00f2, 6 bytes): amount 2, max_amount 4.
struct StorageCount {
    std::uint16_t amount = 0, max = 0;
};
[[nodiscard]] StorageCount decode_storage_count(std::span<const std::uint8_t> packet);

// --- trading ---------------------------------------------------------------

// CZ_REQ_EXCHANGE_ITEM (0x00e4, 6 bytes): AID 2.
[[nodiscard]] Bytes encode_trade_request(std::uint32_t account_id);
// CZ_ACK_EXCHANGE_ITEM (0x00e6, 3 bytes): result 2 (3 accept, 4 decline).
[[nodiscard]] Bytes encode_trade_answer(bool accept);
// CZ_ADD_EXCHANGE_ITEM (0x00e8, 8 bytes): index 2 (0 = zeny), amount 4.
[[nodiscard]] Bytes encode_trade_add(std::uint16_t index, std::uint32_t amount);
// CZ_CONCLUDE_EXCHANGE_ITEM (0x00eb), CZ_CANCEL_EXCHANGE_ITEM (0x00ed),
// CZ_EXEC_EXCHANGE_ITEM (0x00ef): 2 bytes each.
[[nodiscard]] Bytes encode_trade_lock();
[[nodiscard]] Bytes encode_trade_cancel();
[[nodiscard]] Bytes encode_trade_commit();
// ZC_REQ_EXCHANGE_ITEM (0x01f4, 32 bytes): requesterName 2, targetId 26,
// targetLv 30.
struct TradeRequest {
    std::string name;
    std::uint32_t id = 0;
    std::uint16_t level = 0;
};
[[nodiscard]] TradeRequest decode_trade_request(std::span<const std::uint8_t> packet);
// ZC_ACK_EXCHANGE_ITEM (0x01f5, 9 bytes): result 2 (0 too far, 1 no such
// character, 2 failed, 3 accepted, 4 declined, 5 busy), targetId 3, targetLv 7.
[[nodiscard]] std::uint8_t decode_trade_answer(std::span<const std::uint8_t> packet);
// ZC_ADD_EXCHANGE_ITEM (0x0b42, 62 bytes): itemId 2, itemType 6, amount 7,
// identified 11, damaged 12, cards 13, refine 60. itemId 0 = zeny (amount).
struct TradeItem {
    InventoryItem item;
    std::uint32_t zeny = 0; // when item.item_id is 0
};
[[nodiscard]] TradeItem decode_trade_item(std::span<const std::uint8_t> packet);
// ZC_ACK_ADD_EXCHANGE_ITEM (0x00ea, 5 bytes): index 2, result 4 (0 ok,
// 1 overweight, 2 cancelled, 3 inventory full, 4 too many in a stack).
struct TradeAdded {
    std::uint16_t index = 0;
    std::uint8_t result = 0;
};
[[nodiscard]] TradeAdded decode_trade_added(std::span<const std::uint8_t> packet);
// ZC_CONCLUDE_EXCHANGE_ITEM (0x00ec, 3 bytes): who 2 (0 self, 1 partner).
// ZC_EXEC_EXCHANGE_ITEM (0x00f0, 3 bytes): result 2 (0 done, 1 failed).
[[nodiscard]] std::uint8_t decode_trade_byte(std::span<const std::uint8_t> packet);



// CZ_USE_ITEM2 (0x0439): use the item in a slot on a unit (the character itself).
[[nodiscard]] Bytes encode_use_item(std::uint16_t index, std::uint32_t target);
// ZC_USE_ITEM_ACK2 (0x01c8). amount is what is left in the slot
// (rathena pc_useitem calls clif_useitemack with amount - 1).
struct UseItemResult {
    std::uint16_t index = 0;
    std::uint32_t item_id = 0, user = 0;
    std::uint16_t amount = 0;
    bool ok = false;
};
[[nodiscard]] UseItemResult decode_use_item_result(std::span<const std::uint8_t> packet);

// --- items on the ground ----------------------------------------------------

// ZC_ITEM_ENTRY (already there when it comes into sight) or
// ZC_ITEM_FALL_ENTRY5 (just dropped). sub_x / sub_y place it inside the
// cell in twelfths (rathena map_addflooritem: 3, 6, 9 or 12).
struct GroundItem {
    std::uint32_t id = 0, item_id = 0;
    bool identified = false, dropped = false;
    Cell at;
    std::uint8_t sub_x = 0, sub_y = 0;
    std::uint16_t amount = 0;
};
[[nodiscard]] GroundItem decode_ground_item(std::span<const std::uint8_t> packet);
[[nodiscard]] std::uint32_t decode_item_disappear(std::span<const std::uint8_t> packet); // ZC_ITEM_DISAPPEAR
// CZ_ITEM_PICKUP: rathena takes it within 2 cells (pc_takeitem).
[[nodiscard]] Bytes encode_pickup(std::uint32_t ground_id);

// ZC_ITEM_PICKUP_ACK7 (0x0b41). result is rathena e_additem_result
// (rathena/src/map/pc.hpp), passed through by clif_additem: 0 success,
// 1 invalid, 2 overweight, 3 item, 4 over item, 5 over amount, 6 refused,
// 7 stack limit. clif_parse_TakeItem answers 6 for every failed pickup
// (too far, someone else's loot, dead).
struct PickupResult {
    std::uint16_t inventory_index = 0, amount = 0;
    std::uint32_t item_id = 0;
    bool identified = false;
    std::uint32_t location = 0;
    std::uint8_t type = 0; // ItemType
    std::uint8_t result = 0;
    // Everything else clif_additem fills in (skill-hit-items), laid out as
    // PACKET_ZC_ITEM_PICKUP_ACK at PACKETVER 20260219 (70 bytes): IsDamaged 11,
    // slot 12 (4 cards, 4 bytes each), HireExpireDate 34, bindOnEquipType 38,
    // option_data 40 (5 x 5 bytes), favorite 65, look 66, refiningLevel 68,
    // grade 69 (rathena/src/map/packets_struct.hpp).
    InventoryItem item;
    // The bag slot this pickup makes: item with index, amount, item_id,
    // identified, location and type filled in.
    [[nodiscard]] InventoryItem as_item() const;
};
[[nodiscard]] PickupResult decode_pickup_result(std::span<const std::uint8_t> packet);

// What a script says, as UTF-8. rathena sends the bytes of the script: UTF-8 (or
// ASCII), but some scripts from Korea keep signs and words in EUC-KR ("Mansion
// Manager α", "▶ Storage 1", the talk of the Sapha). A text that is not UTF-8 is
// read as CP949, else as Latin-1 ("Señorita"), as tools/twro_text/script_text.py
// reads the scripts for the tables. A text that only ends in the middle of a
// letter (cut to its field) stays as it is.
[[nodiscard]] std::string readable_text(std::string raw);

// A unit or character name for display: the part before '#' (rathena hides
// the rest, e.g. "Guard#prt1"). Names that are not valid UTF-8 (a client
// codepage such as Big5) get '?' for every non-ASCII byte.
[[nodiscard]] std::string display_name(std::string_view raw);

// rathena directions (0 north, 1 north-west ... counter-clockwise,
// rathena/src/map/path.hpp) to the sprite direction (0 south, 1 south-west ...
// clockwise), as roBrowserLegacy src/Renderer/Entity/Entity.js does.
[[nodiscard]] constexpr unsigned sprite_direction(unsigned server_direction) {
    constexpr unsigned table[]{4, 3, 2, 1, 0, 7, 6, 5};
    return table[server_direction % 8];
}

} // namespace ro::protocol
