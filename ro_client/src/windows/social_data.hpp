#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <future>
#include <map>
#include <optional>
#include <set>
#include <span>
#include <string>
#include <utility>
#include <vector>

struct PartyState; // party_window.hpp
struct GuildState; // guild_window.hpp
struct PetState;   // window_data.hpp

// Party, guild and the smaller social packets of 421-client-coverage.md §8 items 2, 3
// and 7 (docs/9-archive/94-client-features/social.md). Layouts at PACKETVER 20260219
// (Main): rathena src/map/packets.hpp, packets_struct.hpp and clif.cpp, with
// the client -> server opcodes taken from the compiled packet table
// (clif_packetdb.hpp + clif_shuffle.hpp, the last definition wins). The JS
// handler each one follows is named beside it in social_data.cpp.
namespace social {
inline constexpr std::uint16_t
    // Party (roBrowserLegacy src/Engine/MapEngine/Group.js).
    cz_change_group_master = 0x07da,     // clif_parse_PartyChangeLeader, 6 bytes: AID
    cz_groupinfo_change_v2 = 0x07d7,     // clif_parse_PartyChangeOption, 8 bytes: exp.L pickup.B division.B
    zc_req_groupinfo_change_v2 = 0x07d8, // clif_party_option, 8 bytes
    zc_party_config = 0x02c9,            // PACKET_ZC_PARTY_CONFIG, 3 bytes: denyPartyInvites.B
    zc_group_isalive = 0x0ab2,           // PACKET_ZC_GROUP_ISALIVE, 7 bytes: AID.L isDead.B
    // Guild (Guild.js).
    cz_req_join_guild = 0x0168,           // PACKET_CZ_REQ_JOIN_GUILD, 14 bytes
    cz_req_guild_menuinterface = 0x014d,  // clif_parse_GuildCheckMaster, 2 bytes
    zc_ack_guild_menuinterface = 0x014e,  // PACKET_ZC_ACK_GUILD_MENUINTERFACE, 6 bytes
    cz_req_add_new_emblem = 0x0b46,       // PACKET_CZ_REQ_ADD_NEW_EMBLEM, 10 bytes
    zc_notify_position_to_guildm = 0x01eb, // PACKET_ZC_NOTIFY_POSITION_TO_GUILDM, 10 bytes
    zc_guild_agit_info = 0x0b27,          // PACKET_ZC_GUILD_AGIT_INFO, variable
    zc_ban_list3 = 0x0b7c,                // PACKET_ZC_BAN_LIST (PACKETVER >= 20200902), variable
    cz_req_guild_menu = 0x014f,           // clif_parse_GuildRequestInfo, 6 bytes: type.L
    zc_update_gdid = 0x02f7,              // main.cpp handles it; watched here for the menu flags
    // Titles (EquipmentCommon.js selectTitle, Entity.js onTitleChangeAck).
    cz_req_change_title = 0x0a2e, // clif_parse_change_title, 6 bytes: title_id.L
    zc_ack_change_title = 0x0a2f, // clif_change_title_ack, 7 bytes: result.B title_id.L
    zc_ack_reqnameall2 = 0x0a30,  // main.cpp handles it; the title_id at 102 is read here
    // Pets (Pet.js onPetAction, onFeedResult).
    cz_pet_act = 0x01a9, // clif_parse_SendEmotion, 6 bytes: data.L
    zc_pet_act = 0x01aa, // PACKET_ZC_PET_ACT, 10 bytes: GID.L data.L
    zc_feed_pet = 0x01a3, // window_data.cpp handles it; watched for the pet's emotion
    // Misc.
    cz_standing_resurrection = 0x0292, // clif_parse_AutoRevive, 2 bytes (MapEngine.js onResurectionRequest)
    cz_rodex_return = 0x0b98,          // PACKET_CZ_RODEX_RETURN, 6 bytes: msgId.L
    zc_ack_mail_return = 0x0274,       // clif_Mail_return, 8 bytes: mail_id.L result.W
    cz_reqname_bygid = 0x0369,         // clif_parse_SolveCharName (CZ_REQNAME_BYGID2), 6 bytes: CID.L
    zc_ack_reqname_bygid = 0x0af7,     // PACKET_ZC_ACK_REQNAME_BYGID (>= 20180221), 32 bytes
    zc_notify_mapproperty2 = 0x01d6,   // PACKET_ZC_NOTIFY_MAPPROPERTY2, 4 bytes: type.W
    cz_chopokgi = 0x01ed,              // clif_parse_NoviceExplosionSpirits, 2 bytes
    cz_blocking_play_cancel = 0x0447;  // clif_parse_blocking_playcancel, 2 bytes

// Encoders (exposed for the test).
[[nodiscard]] ro::protocol::Bytes encode_change_leader(std::uint32_t account_id);
[[nodiscard]] ro::protocol::Bytes encode_party_options(std::uint32_t exp, bool pickup, bool division);
[[nodiscard]] ro::protocol::Bytes encode_guild_invite_aid(std::uint32_t target, std::uint32_t self_aid,
                                                          std::uint32_t self_cid);
[[nodiscard]] ro::protocol::Bytes encode_add_new_emblem(std::uint32_t guild_id, std::uint32_t version);
[[nodiscard]] ro::protocol::Bytes encode_change_title(std::uint32_t title_id);
[[nodiscard]] ro::protocol::Bytes encode_pet_act(std::uint32_t data);
[[nodiscard]] ro::protocol::Bytes encode_rodex_return(std::uint32_t mail_id);
[[nodiscard]] ro::protocol::Bytes encode_reqname_bygid(std::uint32_t char_id);

// What ZC_DELETE_MEMBER_FROM_GROUP (0x0105) tells about somebody, by its result (rathena src/common/mmo.hpp
// e_party_member_withdraw): 0 left, 1 expelled; 2 may not leave and 3 may not be expelled, both of which change nothing.
struct PartyExit {
    bool gone = true;
    std::string line; // for the chat
};
[[nodiscard]] PartyExit party_exit(const std::string& name, std::uint8_t result);
[[nodiscard]] ro::protocol::Bytes encode_bare(std::uint16_t id); // 0x014d, 0x0292, 0x01ed, 0x0447

// DB/Pets/PetEmotionTable.js [hunger][friendly][act] (ET_* values, -1 none)
// and the states of PetDatabase.js getPetHungryState / getPetFriendlyState.
[[nodiscard]] int pet_hunger_state(int hunger);
[[nodiscard]] int pet_friendly_state(int intimacy);
[[nodiscard]] int pet_emotion(int hunger_state, int friendly_state, int act);

// DB/Jobs/JobGroups.js S_JOBS_SN (the mounted "poring" looks left out).
[[nodiscard]] bool is_super_novice(std::uint32_t job);

// The multipart body for the web server's /emblem/upload (Guild.js
// sendEmblem; rathena src/web/emblem_controller.cpp emblem_upload). Returns
// {content type, body}. "GIF" when the file starts with GIF, else "BMP".
[[nodiscard]] std::pair<std::string, std::string> emblem_form(std::uint32_t guild_id, const std::string& world,
                                                              const std::string& token, std::uint32_t aid,
                                                              const std::vector<std::uint8_t>& image);
// The version in the web server's answer {"Type":1,"version":N}.
[[nodiscard]] std::optional<std::uint32_t> emblem_version(const std::string& http_response);

} // namespace social

class SocialData {
public:
    // rathena struct sizes at PACKETVER 20260219; -1 = length at offset 2.
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Every map packet passes here before main.cpp's own handling; nothing
    // is consumed (ZC_UPDATE_GDID, ZC_FEED_PET, ZC_ACK_REQNAMEALL2).
    void observe(std::span<const std::uint8_t> packet);
    // The packets only this class handles; true when used.
    bool handle(std::span<const std::uint8_t> packet);
    // Each frame: the guild menu flags request and the emblem upload.
    void tick(double now_ms);
    // After CZ_NOTIFY_ACTORINIT (MapEngine.js onMapLoaded): CZ_BLOCKING_PLAY_CANCEL.
    void map_loaded();

    // Set by main.cpp every frame (window_context): what the windows act on.
    PartyState* party = nullptr;
    const GuildState* guild = nullptr;
    const PetState* pet = nullptr;
    std::uint32_t self_aid = 0, self_cid = 0, job = 0;
    std::string self_name, world_name, web_token;
    std::int64_t base_exp = 0, next_exp = 0;
    std::string web_host = "127.0.0.1";
    std::uint16_t web_port = 8888;
    const std::vector<std::string>* messages = nullptr;
    // Chat room creation (main.cpp Online::room_create_with).
    std::function<void(const std::string&, std::uint16_t, bool, const std::string&)> create_room;
    // fx-family (family_data.hpp): whether the player menu offers adopting
    // this unit (msgstringtable 887), and the request (CZ_REQ_JOIN_BABY).
    std::function<bool(std::uint32_t)> can_adopt;
    std::function<void(std::uint32_t, const std::string&)> adopt;

    // --- party (Group.js) ---
    struct PartyOptions {
        bool known = false;
        std::uint32_t exp = 0;
        bool pickup = false, division = false;
    } party_options;
    std::optional<bool> refuse_invites; // ZC_PARTY_CONFIG
    unsigned party_version = 0;
    [[nodiscard]] bool party_leader() const;
    [[nodiscard]] bool member_dead(std::uint32_t aid) const { return dead_.contains(aid); }
    void change_leader(std::uint32_t aid);                         // onRequestChangeLeader
    void set_party_options(std::uint32_t exp, bool pickup, bool division); // onRequestInfoUpdate
    void create_party(const std::string& name, bool pickup, bool division); // onRequestCreation
    void send_party_expel(std::uint32_t aid, const std::string& name);     // onRequestExpel (CZ_REQ_EXPEL_GROUP_MEMBER)
    // CZ_REQNAME for the hero: the answer (ZC_ACK_REQNAMEALL2) carries the title in use.
    void ask_own_name();

    // --- guild (Guild.js) ---
    std::optional<std::int32_t> guild_menu; // ZC_ACK_GUILD_MENUINTERFACE menuFlag
    struct Banned {
        std::uint32_t char_id = 0;
        std::string reason, name;
    };
    std::vector<Banned> ban_list;     // ZC_BAN_LIST3
    std::vector<std::int8_t> castles; // ZC_GUILD_AGIT_INFO (client castle IDs)
    unsigned guild_version = 0;
    // Members on this map by account ID (ZC_NOTIFY_POSITION_TO_GUILDM), for the minimap.
    std::map<std::uint32_t, std::pair<int, int>> guild_spots;
    void invite_to_guild(std::uint32_t aid, const std::string& name); // requestPlayerInvitation
    void request_guild_info(std::uint32_t type);                      // CZ_REQ_GUILD_MENU
    // "/emblemweb FILE": POST to the web server, then CZ_REQ_ADD_NEW_EMBLEM.
    void upload_emblem(const std::string& path);

    // --- titles ---
    std::optional<std::uint32_t> title; // the title in use (ZC_ACK_REQNAMEALL2 / ZC_ACK_CHANGE_TITLE)
    unsigned title_version = 0;
    void change_title(std::uint32_t id);

    // --- pets ---
    void pet_act(std::uint32_t data);
    // Emotions to show over units (ZC_PET_ACT below 5000: data / 10 is the ET_ value).
    std::vector<std::pair<std::uint32_t, std::uint8_t>> take_emotes() { return std::exchange(emotes_, {}); }

    // --- misc ---
    void standing_resurrection();
    void return_mail(std::uint64_t mail_id);
    // Character names by char ID (OwnerNameResolver.js): empty until
    // ZC_ACK_REQNAME_BYGID arrives; the first call asks the server.
    std::string char_name(std::uint32_t char_id);
    unsigned names_version = 0;
    // An item's name with the one it carries (item_tooltip::named); the plain one while the server has not told whose.
    std::string name_on(std::uint32_t item_id, const std::array<std::uint32_t, 4>& cards, const std::string& name);
    std::optional<std::uint16_t> map_type; // ZC_NOTIFY_MAPPROPERTY2 (MapState.js onMapType)
    // A public chat line the hero sent (MapEngine.js onRequestTalk): the
    // Super Novice chant, which sends CZ_CHOPOKGI on the line after the third.
    void said(const std::string& text);

    // Typed commands for main.cpp's chat handling (context menu actions).
    std::vector<std::string> take_commands() { return std::exchange(commands_, {}); }
    void command(std::string line) { commands_.push_back(std::move(line)); }

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    void say(std::string text, ro::Rgba color) { notices_.push_back({std::move(text), color}); }
    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;

private:
    void send(ro::protocol::Bytes packet) { outbox_.push_back(std::move(packet)); }

    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::string> commands_;
    std::vector<std::pair<std::uint32_t, std::uint8_t>> emotes_;
    std::set<std::uint32_t> dead_;
    std::map<std::uint32_t, std::string> names_;
    std::set<std::uint32_t> answered_; // names the server has answered for, with a name or without
    std::uint32_t menu_guild_ = 0; // guild the menu flags belong to
    bool menu_asked_ = false;
    std::future<std::string> upload_;
    std::uint32_t upload_guild_ = 0;
    int public_lines_ = 0, chant_ = 0; // MapEngine.js chatLines, snCounter
};
