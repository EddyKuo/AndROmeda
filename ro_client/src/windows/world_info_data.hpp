#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <deque>
#include <functional>
#include <map>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// What the server tells the client for the achievement list, the bank, the
// attendance check, the clan, reputation, the PvP ranking, Sense (monster
// information), the Gold PC timer, the macro detector (captcha) and
// navigation requests from NPC scripts, and the requests those windows send.
// Packets at PACKETVER 20260219 (Main): layouts from rathena
// src/map/clif.cpp, packets.hpp and packets_struct.hpp (cited per packet in
// world_info_data.cpp); client -> server opcodes checked against the
// compiled packet table (clif_packetdb.hpp + clif_shuffle.hpp, last
// definition wins). roBrowserLegacy counterparts: src/Engine/MapEngine/
// Achievement.js, Bank.js, Clan.js, Captcha.js, PCGoldTimer.js, MapState.js,
// UIOpen.js, Skill.js (onSense) and src/UI/Components/Reputation.
namespace world_info {

inline constexpr std::uint16_t
    // Achievements (clif_achievement_list_all / _update / _reward_ack).
    zc_all_ach_list = 0x0a23, zc_ach_update = 0x0a24, cz_req_ach_reward = 0x0a25, zc_req_ach_reward_ack = 0x0a26,
    // Bank (clif_parse_BankOpen ... clif_bank_withdraw).
    cz_req_open_banking = 0x09b6, zc_ack_open_banking = 0x09b7, cz_req_close_banking = 0x09b8,
    zc_ack_close_banking = 0x09b9, cz_req_banking_check = 0x09ab, zc_banking_check = 0x09a6,
    cz_req_banking_deposit = 0x09a7, zc_ack_banking_deposit = 0x09a8, cz_req_banking_withdraw = 0x09a9,
    zc_ack_banking_withdraw = 0x09aa,
    // UI open / attendance (clif_parse_open_ui, clif_ui_open, clif_attendence_response).
    cz_open_ui = 0x0a68, zc_ui_open = 0x0ae2, cz_req_check_attendance = 0x0aef, zc_ui_action = 0x0af0,
    // Clan (clif_clan_basicinfo / _onlinecount / _leave / _message, clif_parse_clan_chat).
    zc_claninfo = 0x098a, zc_notify_clan_connectinfo = 0x0988, zc_ack_clan_leave = 0x0989,
    zc_notify_clan_chat = 0x098e, cz_clan_chat = 0x098d,
    // Reputation (clif_reputation_list / _type / _open).
    zc_repute_info = 0x0b8d, zc_repute_open = 0x0b8e,
    // PvP (clif_pvpset ZC_NOTIFY_RANKING; clif_map_property ZC_MAPPROPERTY_R2).
    zc_notify_ranking = 0x019a, zc_mapproperty_r2 = 0x099b,
    // Sense (clif_skill_estimation).
    zc_monster_info = 0x018c,
    // Gold PC cafe timer (packets_struct.hpp; rathena has no sender).
    zc_goldpccafe_point = 0x0a15,
    // Navigation (clif_navigateTo).
    zc_navigation_active = 0x08e2,
    // Macro detector (clif_parse_captcha_register ... clif_macro_reporter_status).
    cz_req_upload_macro_detector = 0x0a52, zc_ack_upload_macro_detector = 0x0a53,
    cz_upload_macro_detector_captcha = 0x0a54, zc_complete_upload_macro_detector_captcha = 0x0a55,
    cz_req_apply_macro_detector = 0x0a56, zc_ack_apply_macro_detector = 0x0a57, zc_apply_macro_detector = 0x0a58,
    zc_apply_macro_detector_captcha = 0x0a59, cz_complete_apply_macro_detector_captcha = 0x0a5a,
    zc_req_answer_macro_detector = 0x0a5b, cz_ack_answer_macro_detector = 0x0a5c, zc_close_macro_detector = 0x0a5d,
    cz_req_preview_macro_detector = 0x0a69, zc_ack_preview_macro_detector = 0x0a6a,
    zc_preview_macro_detector_captcha = 0x0a6b, cz_req_player_aid_in_range = 0x0a6c,
    zc_ack_player_aid_in_range = 0x0a6d;

// rathena clif.hpp out_ui_type / in_ui_type.
inline constexpr std::uint8_t out_ui_bank = 0, out_ui_captcha = 2, out_ui_macro = 3, out_ui_attendance = 7;
inline constexpr std::uint8_t in_ui_macro_register = 2, in_ui_macro_detector = 3, in_ui_attendance = 5;

} // namespace world_info

struct AchievementState {
    std::uint32_t id = 0;
    bool completed = false;
    std::array<std::uint32_t, 10> counts{};
    std::uint32_t completed_at = 0; // unix seconds
    bool rewarded = false;
};

struct ClanInfo {
    bool known = false;
    std::uint32_t id = 0;
    std::string name, master, map;
    std::vector<std::string> allies, antagonists;
    int online = 0, total = 0;
};

// ZC_MONSTER_INFO (Sense / Monster Information).
struct MonsterInfo {
    std::uint16_t job = 0, level = 0, size = 0, race = 0, element = 0;
    std::uint32_t hp = 0;
    std::int16_t def = 0, mdef = 0;
    std::array<std::uint8_t, 9> elements{}; // water earth fire wind poison holy shadow ghost undead
    std::string name; // the packet has none: twro_text.tsv by `job` (net/online_localize.cpp)
};

// A navigation request from an NPC script (ZC_NAVIGATION_ACTIVE).
struct NaviRequest {
    std::uint8_t kind = 0;  // 0 with coordinates, 1 map only, 3 monster
    std::uint8_t services = 0;
    bool hide_window = false;
    std::string map;
    int x = 0, y = 0;
    std::uint16_t mob = 0;
};

class WorldInfoData {
public:
    // Sets the lengths these packets need (the same as roBrowserLegacy's
    // packets2025_len_main.js; set here so the windows do not depend on it).
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Returns false when the packet is not one of the above.
    bool handle(std::span<const std::uint8_t> packet);

    // Requests (queued; Online sends them).
    void request_reward(std::uint32_t achievement);
    void bank_open();
    void bank_close();
    void bank_look(); // the balance only: no window opens for the answer
    void bank_deposit(std::int32_t zeny);
    void bank_withdraw(std::int32_t zeny);
    void open_ui(std::uint8_t in_ui_type);
    void claim_attendance();
    void clan_chat(const std::string& self_name, const std::string& text);
    void captcha_register(const std::string& answer, std::vector<std::uint8_t> deflated_bmp);
    void captcha_preview(std::int32_t id);
    void captcha_players_in_range(int x, int y, int radius);
    void captcha_apply(std::uint32_t account);
    void captcha_answer(const std::string& answer);
    // Also releases at most one captcha upload chunk per call (see
    // upload_chunks_).
    std::vector<ro::protocol::Bytes> take_outbox();
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    void say(std::string text, ro::Rgba color = {255, 220, 120, 255}) { notices_.push_back({std::move(text), color}); }

    std::uint32_t self = 0; // the hero's account ID (ZC_NOTIFY_RANKING carries the unit ID)
    std::int64_t zeny = 0;  // from the status sheet, for the bank window
    int base_level = 0;     // from the status sheet, for the world map (map_monsters::fit)

    // --- achievements ---
    std::map<std::uint32_t, AchievementState> achievements;
    std::uint32_t ach_points = 0, ach_level = 0, ach_exp = 0, ach_next = 0;
    bool ach_known = false;
    unsigned ach_version = 0;
    // Newly completed, for the announcement (Achievement.js onAchievementUpdate).
    std::vector<std::uint32_t> ach_completed_now;

    // --- bank ---
    bool bank_shown = false; // ZC_BANKING_CHECK arrived: show the window
    std::int64_t bank_money = 0;
    std::string bank_error;
    unsigned bank_version = 0;
    bool bank_known = false;   // bank_money has been told since the login
    unsigned bank_looked = 0;  // answers to a look
    unsigned bank_answers = 0; // answers to a deposit or a withdrawal
    int bank_reason = 0;       // of the last one (rathena e_BANKING_DEPOSIT_ACK, e_BANKING_WITHDRAW_ACK); 0: done
    int bank_looks = 0;        // asked by bank_look() and not answered yet

    // --- attendance / UI open ---
    std::optional<std::int32_t> attendance; // ZC_UI_OPEN 7 data: days * 10 + claimed today
    unsigned attendance_version = 0;
    bool attendance_close = false; // ZC_UI_ACTION asked to close the window
    unsigned ui_open_version = 0;
    std::uint8_t ui_open_type = 0;

    // --- clan ---
    ClanInfo clan;
    unsigned clan_version = 0;

    // --- reputation ---
    std::map<std::uint64_t, std::int64_t> reputation;
    unsigned reputation_version = 0;
    std::optional<std::pair<std::uint64_t, std::uint32_t>> repute_open; // table, type

    // --- PvP ---
    std::uint32_t map_flags = 0; // ZC_MAPPROPERTY_R2 flag bits (MapState.js MapFlag)
    std::uint16_t map_property = 0;
    std::uint32_t pvp_rank = 0, pvp_total = 0;
    double pvp_since_ms = -1; // PvPTimer: when the timer started (ranking 1 of > 0)
    unsigned pvp_version = 0;

    // --- Sense ---
    std::optional<MonsterInfo> sense;
    // twRO's title of a map code (WorldInfoDb::map_name); empty before the tables are read.
    std::function<std::string(const std::string&)> map_title;
    unsigned sense_version = 0;

    // --- Gold PC ---
    bool goldpc_active = false;
    std::uint8_t goldpc_mode = 0;
    std::int32_t goldpc_point = 0, goldpc_played = 0;
    unsigned goldpc_version = 0;

    // --- navigation ---
    std::optional<NaviRequest> navi;
    unsigned navi_version = 0;

    // --- macro detector ---
    struct Captcha {
        std::vector<std::uint8_t> image; // deflated BMP as received
        std::size_t expected = 0;
        bool complete = false;
    };
    Captcha answer_image, preview_image;
    int captcha_retry = 0, captcha_timeout_ms = 0;
    double captcha_asked_ms = -1;
    int captcha_status = -1; // ZC_CLOSE_MACRO_DETECTOR (0 timeout, 1 incorrect, 2 good)
    std::vector<std::uint32_t> players_in_range;
    unsigned captcha_version = 0;
    // The upload waiting for ZC_ACK_UPLOAD_MACRO_DETECTOR.
    std::vector<std::uint8_t> upload_;

    double now_ms = 0; // set each frame by the caller

private:
    void send(ro::protocol::Bytes b) { outbox_.push_back(std::move(b)); }
    void read_achievement(std::span<const std::uint8_t> p, std::size_t at, bool announce);

    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    // Captcha upload packets, sent one per frame: rathena reads a client
    // into a 2 KB buffer (common/socket.cpp RFIFO_SIZE) and drops the
    // session when a packet is cut at its end (map/clif.cpp clif_parse
    // "expected packet length ... disconnecting"), which two 1 KB chunks
    // sent together did.
    std::deque<ro::protocol::Bytes> upload_chunks_;
};
