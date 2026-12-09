#pragma once

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <utility>
#include <vector>

// memorial: Memorial Dungeon (instance) packets and the state its window shows.
//
// Layouts: rathena src/map/clif.cpp clif_instance_create (0x2cb),
// clif_instance_changewait (0x2cc), clif_instance_status (0x2cd),
// clif_instance_changestatus (0x2ce), clif_parse_MemorialDungeonCommand
// (0x2cf); src/map/packets_struct.hpp PACKET_CZ_MEMORIALDUNGEON_COMMAND.
// Final lengths at PACKETVER 20260219: clif_packetdb.hpp + clif_shuffle.hpp
// compiled in the rathena image (last registration wins): 65, 4, 71, 10, 6;
// the same as roBrowserLegacy packets2025_len_main.js. Names from
// roBrowserLegacy src/Network/PacketRegister.js 0x2cb..0x2ce (it has the
// structures only, no window). The behaviour follows rustnarok-client
// src/events.rs (MapEvent::Instance*) and src/ui/memorial.rs (MIT OR
// Apache-2.0); texts are twRO msgstringtable rows (MSI_MEMORIAL_DUN_*).
namespace memorial {
inline constexpr std::uint16_t
    zc_subscription_info = 0x02cb,   // 65: name.61B, standby position.W (clif_instance_create)
    zc_subscription_notify = 0x02cc, // 4: standby position.W (clif_instance_changewait)
    zc_info = 0x02cd,                // 71: name.61B, time limit.L, idle limit.L (Unix times; clif_instance_status)
    zc_notify = 0x02ce,              // 10: type.L, limit.L (clif_instance_changestatus)
    cz_command = 0x02cf;             // 6: command.L (clif_parse_MemorialDungeonCommand)

// rathena src/map/instance.hpp INSTANCE_NAME_LENGTH (60 + 1).
inline constexpr std::size_t name_size = 61;
// rathena src/map/clif.hpp COMMAND_MEMORIALDUNGEON_DESTROY_FORCE: the only
// command clif_parse_MemorialDungeonCommand acts on.
inline constexpr std::uint32_t command_destroy = 3;
// rathena instance.cpp instance_subscription_timer / instance_destroy send
// this standby position when no maps could be made / the reservation ended.
inline constexpr std::uint16_t place_none = 0xffff;

// rathena src/map/instance.hpp e_instance_notify.
enum Notify : std::uint32_t {
    in_notify = 0,               // the idle limit changed (0: someone is inside)
    in_destroy_live_timeout = 1, // the time limit ran out
    in_destroy_enter_timeout = 2, // nobody entered in time
    in_destroy_user_request = 3, // the leader pressed Destroy
    in_create_fail = 4,          // creating failed
};

// twRO msgstringtable rows (data.grf data/msgstringtable.csv, the MSI_ name
// in each row's first column).
inline constexpr std::size_t msg_title = 1336,   // MSI_MEMORIAL_DUN "記憶迷宮"
    msg_waiting = 1337,                          // MSI_MEMORIAL_DUN_WAITING "%s 等候中"
    msg_ready = 1338,                            // MSI_MEMORIAL_DUN_READY "%s 開放進場"
    msg_in = 1339,                               // MSI_MEMORIAL_DUN_IN "%s 進行中"
    msg_priority = 1342,                         // MSI_MEMORIAL_DUN_PRIORITY "等候順序 : ^ff0000%d^000000"
    msg_enter_notice = 1343,                     // MSI_MEMORIAL_DUN_NOTIFY "^ff0000%s^000000 時間內未進場時..."
    msg_time_limit = 1344,                       // MSI_MEMORIAL_DUN_NOTIFY2 "迷宮任務限制時間:"
    msg_live_timeout = 1346,                     // MSI_MEMORIAL_DUN_LIVE_TIME_OUT
    msg_enter_timeout = 1347,                    // MSI_MEMORIAL_DUN_ENTER_TIME_OUT
    msg_destroyed = 1348,                        // MSI_MEMORIAL_DUN_DESTROY_REQUEST "記憶迷宮已刪除"
    msg_create_fail = 1333,                      // MSI_MDUNGEON_CREATE_FAIL "記憶迷宮 '%s'創立失敗，請再試一次"
    msg_destroy = 3270,                          // MSI_MEMORIAL_DUN_DESTROY "副本關閉" (the button)
    msg_minute = 1807,                           // MSI_MINUTE "分"
    msg_second = 1808,                           // MSI_SECOND "秒"
    msg_hours = 2851;                            // MSI_RODEX_DELETE_TIME_HOUR "%d小時"

// Decoded packets (nullopt: wrong ID or too short).
struct SubscriptionInfo {
    std::string name;
    std::uint16_t place = 0;
};
struct Info {
    std::string name;
    std::uint32_t time_limit = 0, idle_limit = 0; // Unix seconds; 0 = none
};
struct NotifyPacket {
    std::uint32_t type = 0, limit = 0;
};
[[nodiscard]] std::optional<SubscriptionInfo> decode_subscription_info(std::span<const std::uint8_t> p);
[[nodiscard]] std::optional<std::uint16_t> decode_subscription_notify(std::span<const std::uint8_t> p);
[[nodiscard]] std::optional<Info> decode_info(std::span<const std::uint8_t> p);
[[nodiscard]] std::optional<NotifyPacket> decode_notify(std::span<const std::uint8_t> p);
// CZ_MEMORIALDUNGEON_COMMAND.
[[nodiscard]] ro::protocol::Bytes encode_command(std::uint32_t command);

// Seconds from now until a Unix deadline; 0 once passed (rustnarok-client
// src/ui/memorial.rs seconds_left).
[[nodiscard]] std::uint64_t seconds_left(std::uint32_t deadline, std::uint64_t now);
// "3小時 59分 5秒" / "4分 0秒" / "0秒": hours only when there are any, minutes
// once there are hours or minutes, seconds always (推論: the official window's
// digits are not in the message table; rustnarok-client countdown_text keeps
// the seconds at 0 the same way). Units from the rows above, with this
// project's fallbacks when the table is missing.
[[nodiscard]] std::string countdown_text(const std::vector<std::string>* messages, std::uint64_t seconds);
// The message without its ^RRGGBB colour codes.
[[nodiscard]] std::string plain(const std::string& text);
// The chat line for a closing notify (1..4), or nullopt for 0 / unknown.
[[nodiscard]] std::optional<std::size_t> notify_message(std::uint32_t type);
} // namespace memorial

class MemorialData {
public:
    static void add_lengths(ro::protocol::PacketLengths& lengths);
    // The packets only this class handles; true when used.
    bool handle(std::span<const std::uint8_t> packet);

    // Set by client_app.cpp (load_online_messages).
    const std::vector<std::string>* messages = nullptr;

    enum class Phase { none, waiting, made };
    struct Instance {
        Phase phase = Phase::none;
        std::string name;
        std::optional<std::uint16_t> place; // waiting: the standby position (nullopt: 0xffff)
        std::uint32_t time_limit = 0, idle_limit = 0; // made: Unix deadlines, 0 = none
    };
    Instance instance;
    [[nodiscard]] bool active() const { return instance.phase != Phase::none; }
    // Bumped on every change (the window redraws and opens on it).
    unsigned version = 0;

    // The window's Destroy, after its confirmation: CZ_MEMORIALDUNGEON_COMMAND 3.
    // rathena ignores it inside an instance map, from a non-leader, or when
    // the instance is not Destroyable (clif_parse_MemorialDungeonCommand,
    // instance_destroy_command).
    void request_destroy();

    // The lines the window shows at Unix time `now`: title line, then the rest.
    [[nodiscard]] std::vector<std::string> lines(std::uint64_t now) const;
    [[nodiscard]] std::string msg(std::size_t id, const char* fallback) const;

    std::vector<ro::protocol::Bytes> take_outbox() { return std::exchange(outbox_, {}); }
    struct Notice {
        std::string text;
        ro::Rgba color;
    };
    std::vector<Notice> take_notices() { return std::exchange(notices_, {}); }
    std::vector<std::string> take_traces() { return std::exchange(traces_, {}); }

private:
    std::vector<ro::protocol::Bytes> outbox_;
    std::vector<Notice> notices_;
    std::vector<std::string> traces_;
};
