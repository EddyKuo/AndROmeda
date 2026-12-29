#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <deque>
#include <functional>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// Packets and chat commands that roBrowserLegacy handles and ro_client did
// not, found by the coverage inventory (docs/4-status/42-coverage/421-client-coverage.md).
// Each one is a small port of the JS handler named next to it in
// coverage_extras.cpp. Packet layouts at PACKETVER 20260219 (Main) from
// rathena src/map/packets.hpp, packets_struct.hpp and clif.cpp; client ->
// server opcodes and lengths from the compiled packet table
// (clif_packetdb.hpp + clif_shuffle.hpp, last definition wins).
namespace coverage {

inline constexpr std::uint16_t
    // Chat commands (roBrowserLegacy src/Controls/ProcessCommand.js).
    cz_req_user_count = 0x00c1, zc_user_count = 0x00c2,
    cz_setting_whisper_pc = 0x00cf, cz_setting_whisper_state = 0x00d0, zc_setting_whisper_pc = 0x00d1,
    zc_setting_whisper_state = 0x00d2, cz_req_whisper_list = 0x00d3, zc_whisper_list = 0x00d4,
    cz_req_ranking = 0x097c, zc_ack_ranking2 = 0x0af6,
    cz_remember_warppoint = 0x011d, zc_ack_remember_warppoint = 0x011e,
    cz_doridori = 0x01e7, cz_change_direction = 0x0361, // CZ_CHANGE_DIRECTION2 (clif_parse_ChangeDir, 5 bytes)
    // GM chat commands (ProcessCommand.js "GM COMMANDS").
    cz_broadcast = 0x0099, cz_localbroadcast = 0x019c, cz_moveto_map = 0x0140, cz_shift = 0x01bb,
    cz_remove_aid = 0x01ba, cz_recall = 0x01bc, cz_recall_gid = 0x01bd, cz_change_effectstate = 0x019d,
    cz_disconnect_character = 0x00cc, cz_disconnect_all_character = 0x00ce, cz_item_create = 0x013f,
    cz_reset = 0x0197, cz_req_status_gm = 0x0213, zc_ack_status_gm = 0x0214,
    // Teleport / warp portal destinations (Skill.js onTeleportList / onTeleportResult).
    zc_warplist = 0x0abe, cz_select_warppoint = 0x011b, zc_notify_mapinfo = 0x0189,
    // Auto Spell / Auto Shadow Spell lists (Skill.js onAutoSpellList / onSelectSkillList).
    zc_autospelllist = 0x0afb, cz_selectautospell = 0x01ce, zc_skill_select_request = 0x0442,
    cz_skill_select_response = 0x0443,
    // Messages (Main.js, Skill.js, Entity.js).
    zc_action_failure = 0x013b, zc_msg_skill = 0x07e6, zc_starskill = 0x020e, zc_notify_exp2 = 0x0acc,
    zc_mvp_getting_item = 0x010a, zc_boss_info = 0x0293, zc_recover_penalty_overweight = 0x0ade,
    // Star Gladiator's Feeling: the "register this map?" prompt and its answer
    // (rathena clif_feel_req clif.cpp:15678, clif_parse_FeelSaveOk 15651;
    // clif_packetdb.hpp:672-673: 0x0253 3 bytes, 0x0254 3 bytes).
    zc_starplace = 0x0253, cz_agree_starplace = 0x0254,
    // NPC progress bar (NPC.js onProgressBar / onProgressBarStop).
    zc_progress = 0x02f0, cz_progress = 0x02f1, zc_progress_cancel = 0x02f2,
    // Keep-alive (MapEngine.js onPingLive).
    zc_ping_live = 0x0b1d, cz_ping_live = 0x0b1c;

// Dialog IDs used for the menus shown through the NPC dialog window (no real
// NPC has these IDs: rathena unit IDs stay below 0xff000000).
inline constexpr std::uint32_t warp_menu_id = 0xffffff01u, autospell_menu_id = 0xffffff02u,
                               skill_select_menu_id = 0xffffff03u, starplace_menu_id = 0xffffff04u;

// ProcessCommand.js command parsing, kept separate for the test.
struct ChatCommand {
    enum class Kind {
        none, who, memo, ex, ex_list, in, in_usage, exall, inall, ranking, doridori, bangbang, bingbing, where,
        broadcast, localbroadcast, mapmove, shift, summon, recall, hide, kill, killall, item, resetstate,
        resetskill, remove, check
    } kind = Kind::none;
    std::string text;      // name, message or map
    std::uint16_t value = 0; // ranking type, x
    std::uint16_t value2 = 0; // y
    bool with_name = false;   // broadcast with the speaker's name
};
[[nodiscard]] ChatCommand parse_chat_command(const std::string& line);

// Encoders (exposed for the test).
[[nodiscard]] ro::protocol::Bytes encode_whisper_setting(const std::string& name, std::uint8_t type);
[[nodiscard]] ro::protocol::Bytes encode_select_warppoint(std::uint16_t skill, const std::string& map);
[[nodiscard]] ro::protocol::Bytes encode_moveto_map(const std::string& map, std::uint16_t x, std::uint16_t y);
[[nodiscard]] ro::protocol::Bytes encode_broadcast(std::uint16_t id, const std::string& text);

} // namespace coverage

class CoverageExtras {
public:
    // rathena struct sizes at PACKETVER 20260219; -1 = length at offset 2.
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Returns false when the packet is not one of the above.
    bool handle(std::span<const std::uint8_t> packet, double now_ms);
    // What a typed command needs to know about the hero.
    struct Hero {
        std::string name; // prefixes /b and /lb
        std::string map;  // /where
        int x = 0, y = 0;
        unsigned direction = 0; // sprite direction (0 south, clockwise), for /bangbang
        bool sitting = false;   // /doridori's sitting bonus
        double now_ms = 0;
    };
    // A typed chat line; true when it was one of the commands above.
    bool command(const std::string& line, const Hero& hero);
    // The hero's new sprite direction after /bangbang or /bingbing (rathena
    // does not echo ZC_CHANGE_DIRECTION to the sender: clif_changed_dir AREA_WOS).
    std::optional<unsigned> take_turn() { return std::exchange(turn_, std::nullopt); }
    // Sends CZ_PROGRESS when the progress bar has run out.
    void tick(double now_ms);

    // The menus shown in the NPC dialog window.
    // The maps of the open warp list as the server named them; the menu shows their titles.
    [[nodiscard]] const std::vector<std::string>& warp_maps() const { return warp_maps_; }
    [[nodiscard]] static bool owns_dialog(std::uint32_t id) { return id >= coverage::warp_menu_id && id <= coverage::starplace_menu_id; }
    // 1-based choice; 0xff cancels.
    void choose(std::uint32_t id, std::uint8_t choice);
    std::vector<ro::protocol::NpcDialog> take_dialogs() { return std::exchange(dialogs_, {}); }

    // The NPC progress bar over the hero (fraction 0..1 and colour).
    struct Progress {
        float fraction = 0;
        ro::Rgba color;
    };
    [[nodiscard]] std::optional<Progress> progress(double now_ms) const;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    // Effect IDs to play on the hero.
    // ZC_ACTION_FAILURE 0: the attack or skill needs ammunition that is not worn.
    bool take_no_ammunition() { return std::exchange(no_ammunition_, false); }
    std::vector<std::string> take_self_effects() { return std::exchange(self_effects_, {}); }

    // msgstringtable rows (main.cpp's Online::messages).
    const std::vector<std::string>* messages = nullptr;
    // Skill names for the Auto Spell / skill select menus (ItemSelection
    // lists SkillInfo names; entity-fx). Empty or unset: "技能 N".
    std::function<std::string(std::uint32_t)> skill_name;
    // The hero's name, for the Star Gladiator's place / monster notices.
    std::function<std::string()> hero_name;
    // minimap-markers: the Convex Mirror boss name for the 1224 / 1225 lines
    // (ZC_BOSS_INFO carries rathena's English mob_db name; ClientApp gives
    // twRO's Chinese name, minimap_npcs::boss_display). Unset: as sent.
    std::function<std::string(const std::string&)> boss_name;

private:
    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;
    [[nodiscard]] std::string skill_label(std::uint32_t id) const;
    void say(std::string text, ro::Rgba color) { notices_.push_back({std::move(text), color}); }
    void menu(std::uint32_t id, std::string title, const std::vector<std::string>& options);

    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::string> self_effects_;
    bool no_ammunition_ = false;
    std::vector<ro::protocol::NpcDialog> dialogs_;
    std::deque<std::string> whisper_names_; // ProcessCommand.js blockNicks
    std::uint16_t warp_skill_ = 0;
    std::vector<std::string> warp_maps_;
    std::vector<std::uint32_t> autospell_skills_;
    std::vector<std::uint16_t> select_skills_;
    std::optional<std::uint8_t> starplace_; // ZC_STARPLACE's which (0 sun, 1 moon, 2 star) while asked
    std::int32_t select_flag_ = 0;
    std::optional<unsigned> turn_;
    int head_dir_ = 0;                    // ProcessCommand.js Session.Entity.headDir
    std::deque<double> dori_times_;       // the last five /doridori while sitting
    bool progress_on_ = false;
    double progress_start_ = 0, progress_total_ = 0;
    ro::Rgba progress_color_{90, 200, 255, 255};
};
