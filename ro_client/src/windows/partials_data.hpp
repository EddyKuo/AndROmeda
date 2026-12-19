#pragma once

#include "ro/protocol.hpp"
#include "ro/sprite.hpp"

#include <cstdint>
#include <deque>
#include <functional>
#include <set>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// What the announce bar, the item obtain box, the whisper boxes and the
// Private Airship window (ui-partials) take from the server, and the requests
// they send. Packets at PACKETVER 20260219 (Main), checked against the
// compiled rathena packet table (clif_packetdb.hpp + clif_shuffle.hpp):
// CZ_PRIVATE_AIRSHIP_REQUEST 0x0a49 (22 bytes) and ZC_PRIVATE_AIRSHIP_RESPONSE
// 0x0a4a (6 bytes), rathena src/map/clif.cpp clif_parse_private_airship_request /
// clif_private_airship_response, src/map/packets_struct.hpp.
namespace partials {
inline constexpr std::uint16_t cz_private_airship_request = 0x0a49, zc_private_airship_response = 0x0a4a;
} // namespace partials

class PartialsData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);

    // Every map packet passes here first (main.cpp handle(), beside
    // shop_enchant.observe); nothing is consumed: the broadcasts, pickups and
    // whispers keep their chat box lines.
    void observe(std::span<const std::uint8_t> packet, double now_ms);
    // Packets only these windows use (ZC_PRIVATE_AIRSHIP_RESPONSE); true when used.
    bool handle(std::span<const std::uint8_t> packet);

    // --- whispers (roBrowserLegacy src/Engine/MapEngine/PrivateMessage.js) ---
    // WhisperBox.preferences open1to1Stranger / open1to1Friend (both true by
    // default): whispers go to a box per name instead of the chat box.
    bool whisper_boxes = true;
    [[nodiscard]] bool takes_whispers() const { return whisper_boxes; }
    // ui-polish: WhisperBox.preferences open1to1Stranger / open1to1Friend /
    // alarm1to1 (set from ClientSettings every frame by GameWindows), the
    // names with an open box (PartialsWindows) and a friend check (main.cpp).
    bool open_stranger = true, open_friend = true, alarm = true;
    std::set<std::string> open_boxes;
    std::function<bool(const std::string&)> is_friend;
    // getShouldOpenWhisperBox: whether a whisper with this name goes to its box.
    [[nodiscard]] bool takes_whisper_from(const std::string& name) const;
    // A whisper typed in a box: CZ_WHISPER, remembered for ZC_ACK_WHISPER.
    void whisper(const std::string& to, const std::string& text);
    // A whisper main.cpp sent ("/w name text"): remembered for the answer.
    void sent_whisper(const std::string& to, const std::string& text) { pending_.push_back({to, text}); }
    struct WhisperLine {
        std::string with;  // the box (the other side's name)
        std::string text;  // "name : message"
        ro::Rgba color;
        bool heard = false; // received (opens the box with the alarm)
    };
    std::vector<WhisperLine> take_whisper_lines() { return std::exchange(whisper_lines_, {}); }
    std::string self_name;

    // --- Announce (Main.js onGlobalAnnounce, ZC_BROADCAST / ZC_BROADCAST2) ---
    struct Announce {
        std::string text;
        ro::Rgba color;
        double at_ms = 0;
    };
    std::optional<Announce> announce;
    unsigned announce_version = 0;

    // --- ItemObtain (Item.js onItemPickAnswer, ZC_ITEM_PICKUP_ACK success) ---
    struct Obtained {
        ro::protocol::InventoryItem item;
        std::uint16_t amount = 0;
        double at_ms = 0;
    };
    std::optional<Obtained> obtained;
    unsigned obtained_version = 0;

    // --- Private Airship (PrivateAirship.js) ---
    // CZ_PRIVATE_AIRSHIP_REQUEST: map without extension (".gat" is added).
    void airship(const std::string& map, std::uint32_t item, double now_ms);
    // A request on its way (15 s, PENDING_TIMEOUT); cleared by the answer or a map load.
    [[nodiscard]] bool airship_pending(double now_ms) const {
        return airship_sent_ms_ >= 0 && now_ms - airship_sent_ms_ < 15000;
    }
    void map_loaded() { airship_sent_ms_ = -1; }
    int airship_result = -1; // ZC_PRIVATE_AIRSHIP_RESPONSE flag (rathena e_private_airship_response)
    unsigned airship_version = 0;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }

private:
    struct Pending {
        std::string to, text;
    };
    std::deque<Pending> pending_;
    std::vector<WhisperLine> whisper_lines_;
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    double airship_sent_ms_ = -1;
};
