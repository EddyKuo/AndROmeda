#pragma once

#include "ro/appearance.hpp"
#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <array>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// bg_queue: the battleground queue (the official client's "battle" button):
// apply alone / as a party / as a guild, the place in the queue, leaving it,
// and the "enter the battle?" question when a round is ready.
//
// Packets: protocol/packets.yaml (ro_core packets_gen.hpp), rathena
// src/map/clif.cpp clif_parse_bg_queue_apply_request .. clif_bg_queue_entry_init
// (lines 18578-18771) and battleground.cpp (bg_queue_join_*, bg_queue_on_ready,
// bg_queue_on_accept_invite, bg_on_ready_expire). roBrowserLegacy has no
// battleground UI; the behaviour follows rustnarok-client (MIT OR Apache-2.0)
// src/events.rs MapEvent::BattleQueue..QueueReset, src/game.rs
// Command::BattleQueue and src/ui/battle_queue.rs. Texts are twRO
// msgstringtable rows (MSI_BATTLEFIELD_*).
namespace bg_queue {

inline constexpr std::uint16_t cz_apply = 0x08d7, zc_ack_apply = 0x08d8, zc_notify_apply = 0x08d9,
                               cz_cancel = 0x08da, zc_ack_cancel = 0x08db, zc_notify_lobby = 0x08df,
                               cz_reply_lobby = 0x08e0, zc_ack_lobby = 0x08e1, cz_ranking = 0x090a,
                               zc_entry_init = 0x090e;
// ZC_BATTLEFIELD_NOTIFY_POINT: the two camps' points (rathena clif.cpp:18524-18554
// clif_bg_updatescore / _single: 0x2de, W camp A (bgscore_lion), W camp B (bgscore_eagle);
// sent to the map on a change and to each player as the map loads, clif.cpp:11074).
inline constexpr std::uint16_t zc_notify_point = 0x02de;

// CZ_REQ_ENTRY_QUEUE_APPLY types (clif_parse_bg_queue_apply_request:
// "1 solo queue, 2 party queue, 4 guild queue").
inline constexpr std::uint16_t kind_alone = 1, kind_party = 2, kind_guild = 4;
inline constexpr std::uint16_t kinds[3] = {kind_alone, kind_party, kind_guild};
// rathena e_bg_queue_apply_ack (battleground.hpp:92).
inline constexpr std::uint8_t apply_accept = 1;
// rathena bg_queue_on_ready: add_timer(gettick() + 20000, bg_on_ready_expire).
inline constexpr double lobby_ms = 20000;

// twRO msgstringtable rows (data/msgstringtable.csv, the MSI_ name in each row).
inline constexpr std::size_t msg_title = 2149, // MSI_BATTLEFIELD_LIST2 "戰場目錄"
    msg_name = 2139,                             // MSI_BATTLEFIELD_DP_TITLE "名稱 :" (then 2140..2145)
    msg_aim = 2140, msg_member = 2141, msg_required = 2142, msg_win = 2143, msg_draw = 2144, msg_loss = 2145,
    msg_vs = 2150,         // MSI_BATTLEFIELD_D_VS_D "%d VS %d"
    msg_queued_name = 2136, // MSI_BATTLEFIELD_NAME_S "戰場名稱: %s"
    msg_queued_rank = 2138, // MSI_BATTLEFIELD_MYRANK_D "我的等候順序: %d"
    msg_state = 2135,       // MSI_BATTLEFIELD_STATE_JOINWAIT "等候進入狀態"
    msg_ask_alone = 2146,   // MSI_BATTLEFIELD_DOYOU_SINGLE (2147 party, 2148 guild)
    msg_ask_cancel = 1544,  // MSI_REQ_CANCEL_JOINTO_BATTLEFIELD "確定取消%s 戰場申請嗎?"
    msg_lobby_ask = 2127,   // MSI_BATTLEFIELD_DOYOU_MOVE
    msg_lobby_note = 2128,  // MSI_BATTLEFIELD_WARNINGMSG1..4 (2128..2131)
    msg_lobby_time = 2134,  // MSI_BATTLEFIELD_WAITTIME_D "同意等候時間:%d 秒"
    msg_accepted = 1542,    // MSI_DIFFER_JOINTO_BATTLEFIELD
    msg_level_down = 2151, msg_level_up = 2152, msg_level_range = 2153, msg_no_limit = 2154;

// The chat line for an apply result (rustnarok-client battle_queue.rs
// apply_result: 1..8 -> 2099..2106 MSI_BATTLEFIELD_MSG_*, 9 leader 2108,
// 10 class 2107); 0 has rathena's own line.
[[nodiscard]] std::optional<std::size_t> apply_message(std::uint8_t result);
// Leaving the queue: 1 left (2110 MSI_BATTLEFIELD_MSG_CANCEL_JOINWAIT), else
// not in one (2112 MSI_BATTLEFIELD_MSG_NOTRANK) (battle_queue.rs cancel_result).
[[nodiscard]] std::size_t cancel_message(std::uint8_t result);
// The question before applying with this kind (2146 / 2147 / 2148).
[[nodiscard]] std::size_t ask_message(std::uint16_t kind);

// Encoders (exposed for the test). The names are NUL-padded to 24 bytes.
[[nodiscard]] ro::protocol::Bytes encode_apply(std::uint16_t kind, const std::string& name);
[[nodiscard]] ro::protocol::Bytes encode_cancel(const std::string& name);
// rustnarok-client net.rs encode_lobby_reply: 1 enters, 2 declines; both names
// are the battleground's (rathena reads only the answer).
[[nodiscard]] ro::protocol::Bytes encode_lobby_reply(bool accept, const std::string& name);
[[nodiscard]] ro::protocol::Bytes encode_ranking(const std::string& name);

} // namespace bg_queue

class BgQueueData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);
    // The packets only this class handles; true when used.
    bool handle(std::span<const std::uint8_t> packet, double now_ms);
    // Drops the lobby question once its time is up (the server's
    // bg_on_ready_expire answers with ZC_ACK_ENTRY_QUEUE_APPLY 2 and
    // ZC_ENTRY_QUEUE_INIT).
    void tick(double now_ms);

    // Set by client_app.cpp / client_actions.cpp.
    const std::vector<std::string>* messages = nullptr;
    const std::vector<ro::Battleground>* battlegrounds = nullptr;

    // The battleground queued for ("" none) and the number waiting, once told.
    std::string queued;
    std::optional<std::int32_t> waiting;
    // The lobby question: the battleground and when the time to answer ends.
    struct Lobby {
        std::string name, lobby;
        double until_ms = 0;
    };
    std::optional<Lobby> lobby;
    // Bumped on every change (the window redraws and opens on a lobby question).
    unsigned version = 0;
    // The battleground score, camp A then camp B (ZC_BATTLEFIELD_NOTIFY_POINT),
    // kept for the map it came on: rustnarok-client events.rs:2824 BattleScore
    // sets it and a map change clears it (events.rs:1526 Battle::default);
    // draw.rs:1528-1531 shows "A : B" under the minimap. roBrowserLegacy only
    // registers the packet (PacketRegister.js:425) and shows nothing.
    std::optional<std::array<int, 2>> score;
    // Counts ZC_ENTRY_QUEUE_INIT: the window closes on each (rathena clif.cpp:18760-18761:
    // it "silently removes all the battlegrounds stuff client side so that you will open the
    // first BG window when you press battle", sent "when a player joins a battleground so
    // that it will remove all the queue stuff upon warping in").
    unsigned inits = 0;
    // Online::map_moves when the score came; set_map_moves() drops a score
    // from another map (the module calls it before and after the packets).
    unsigned score_map = 0, map_moves = 0;
    void set_map_moves(unsigned moves) {
        map_moves = moves;
        if (score && score_map != moves) score.reset();
    }
    // The score line, "A : B" (rustnarok draw.rs:1529), "" with no score.
    [[nodiscard]] std::string score_text() const {
        return score ? std::to_string((*score)[0]) + " : " + std::to_string((*score)[1]) : std::string();
    }

    void apply(std::uint16_t kind, const std::string& name);
    void cancel();
    void answer_lobby(bool accept);
    // CZ_REQ_ENTRY_QUEUE_RANKING while queued (game.rs Command::BattleQueue:
    // asked again each time the window opens).
    void ask_number();

    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;
    [[nodiscard]] const ro::Battleground* find(const std::string& name) const;
    // The level line of a battleground (battle_queue.rs level_line).
    [[nodiscard]] std::string level_line(const ro::Battleground& bg) const;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    std::vector<std::string> take_traces() { return std::exchange(traces_, {}); }

private:
    void say(std::string text, ro::Rgba color) {
        if (!text.empty()) notices_.push_back({std::move(text), color});
    }
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::string> traces_;
};
