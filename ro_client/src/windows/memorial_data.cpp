#include "windows/memorial_data.hpp"

#include <cctype>

namespace {

using ro::protocol::Bytes;

std::uint32_t le32(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint32_t(p[at]) | std::uint32_t(p[at + 1]) << 8 | std::uint32_t(p[at + 2]) << 16 |
           std::uint32_t(p[at + 3]) << 24;
}
std::uint16_t le16(std::span<const std::uint8_t> p, std::size_t at) {
    return std::uint16_t(p[at] | p[at + 1] << 8);
}
// A NUL-padded name of up to n bytes (rathena safestrncpy).
std::string name_at(std::span<const std::uint8_t> p, std::size_t at, std::size_t n) {
    std::string out;
    for (std::size_t i = at; i < at + n && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}
void put16(Bytes& b, std::uint16_t v) {
    b.push_back(std::uint8_t(v));
    b.push_back(std::uint8_t(v >> 8));
}
void put32(Bytes& b, std::uint32_t v) {
    put16(b, std::uint16_t(v));
    put16(b, std::uint16_t(v >> 16));
}
// Replaces the first %s or %d.
std::string fill(std::string text, const std::string& value) {
    for (const char* code : {"%s", "%d"}) {
        if (const auto at = text.find(code); at != std::string::npos) return text.replace(at, 2, value);
    }
    return text;
}

} // namespace

namespace memorial {

std::optional<SubscriptionInfo> decode_subscription_info(std::span<const std::uint8_t> p) {
    // clif_instance_create: WBUFW(0)=0x2cb, name at 2 (61), WBUFW(63)=position.
    if (p.size() < 65 || le16(p, 0) != zc_subscription_info) return std::nullopt;
    return SubscriptionInfo{name_at(p, 2, name_size), le16(p, 63)};
}

std::optional<std::uint16_t> decode_subscription_notify(std::span<const std::uint8_t> p) {
    // clif_instance_changewait: WBUFW(2)=position.
    if (p.size() < 4 || le16(p, 0) != zc_subscription_notify) return std::nullopt;
    return le16(p, 2);
}

std::optional<Info> decode_info(std::span<const std::uint8_t> p) {
    // clif_instance_status: name at 2 (61), WBUFL(63)=keep_limit, WBUFL(67)=idle_limit.
    if (p.size() < 71 || le16(p, 0) != zc_info) return std::nullopt;
    return Info{name_at(p, 2, name_size), le32(p, 63), le32(p, 67)};
}

std::optional<NotifyPacket> decode_notify(std::span<const std::uint8_t> p) {
    // clif_instance_changestatus: WBUFL(2)=type, WBUFL(6)=limit.
    if (p.size() < 10 || le16(p, 0) != zc_notify) return std::nullopt;
    return NotifyPacket{le32(p, 2), le32(p, 6)};
}

Bytes encode_command(std::uint32_t command) {
    // PACKET_CZ_MEMORIALDUNGEON_COMMAND: packetType.W command.L.
    Bytes b;
    put16(b, cz_command);
    put32(b, command);
    return b;
}

std::uint64_t seconds_left(std::uint32_t deadline, std::uint64_t now) {
    return deadline > now ? std::uint64_t(deadline) - now : 0;
}

std::string countdown_text(const std::vector<std::string>* messages, std::uint64_t seconds) {
    const auto row = [&](std::size_t id, const char* fallback) {
        return messages && id < messages->size() && !(*messages)[id].empty() ? (*messages)[id] : std::string(fallback);
    };
    const auto hours = seconds / 3600, minutes = seconds / 60 % 60, rest = seconds % 60;
    std::string out;
    if (hours) out += fill(row(msg_hours, "%d小時"), std::to_string(hours)) + " ";
    if (hours || minutes) out += std::to_string(minutes) + row(msg_minute, "分") + " ";
    out += std::to_string(rest) + row(msg_second, "秒");
    return out;
}

std::string plain(const std::string& text) {
    // rustnarok-client src/ui/memorial.rs plain: ^ and six hex digits go.
    std::string out;
    for (std::size_t i = 0; i < text.size();) {
        if (text[i] == '^' && i + 7 <= text.size()) {
            bool hex = true;
            for (std::size_t k = 1; k <= 6; ++k) hex = hex && std::isxdigit(static_cast<unsigned char>(text[i + k]));
            if (hex) {
                i += 7;
                continue;
            }
        }
        out += text[i++];
    }
    return out;
}

std::optional<std::size_t> notify_message(std::uint32_t type) {
    // rustnarok-client src/ui/memorial.rs notify_message (with twRO's
    // MSI_MDUNGEON_CREATE_FAIL for 4: "記憶迷宮 '%s'創立失敗").
    switch (type) {
    case in_destroy_live_timeout: return msg_live_timeout;
    case in_destroy_enter_timeout: return msg_enter_timeout;
    case in_destroy_user_request: return msg_destroyed;
    case in_create_fail: return msg_create_fail;
    default: return std::nullopt;
    }
}

} // namespace memorial

void MemorialData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // rathena clif_packetdb.hpp + clif_shuffle.hpp at PACKETVER 20260219
    // (compiled; see memorial_data.hpp).
    lengths.set(memorial::zc_subscription_info, 65);
    lengths.set(memorial::zc_subscription_notify, 4);
    lengths.set(memorial::zc_info, 71);
    lengths.set(memorial::zc_notify, 10);
    lengths.set(memorial::cz_command, 6);
}

std::string MemorialData::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

bool MemorialData::handle(std::span<const std::uint8_t> p) {
    using namespace memorial;
    if (p.size() < 2) return false;
    switch (le16(p, 0)) {
    case zc_subscription_info: {
        // rustnarok-client events.rs InstanceCreate: a new reservation, waiting.
        const auto info = decode_subscription_info(p);
        if (!info) return true;
        instance = Instance{Phase::waiting, info->name,
                            info->place == place_none ? std::nullopt : std::optional<std::uint16_t>(info->place), 0, 0};
        ++version;
        traces_.push_back("memorial: reserved " + info->name + " place " + std::to_string(info->place));
        return true;
    }
    case zc_subscription_notify: {
        // rustnarok-client events.rs InstanceWait: only the position changes.
        const auto place = decode_subscription_notify(p);
        if (!place) return true;
        if (instance.phase == Phase::waiting) {
            instance.place = *place == place_none ? std::nullopt : std::optional<std::uint16_t>(*place);
            ++version;
        }
        traces_.push_back("memorial: standby place " + std::to_string(*place));
        return true;
    }
    case zc_info: {
        // rustnarok-client events.rs InstanceStatus: made, both deadlines.
        const auto info = decode_info(p);
        if (!info) return true;
        instance = Instance{Phase::made, info->name, std::nullopt, info->time_limit, info->idle_limit};
        ++version;
        traces_.push_back("memorial: info " + info->name + " time " + std::to_string(info->time_limit) + " idle " +
                          std::to_string(info->idle_limit));
        return true;
    }
    case zc_notify: {
        const auto notify = decode_notify(p);
        if (!notify) return true;
        traces_.push_back("memorial: notify " + std::to_string(notify->type) + " limit " + std::to_string(notify->limit));
        if (notify->type == in_notify) {
            // instance_stopidletimer sends 0 when someone enters: the idle limit goes.
            if (active()) {
                instance.idle_limit = notify->limit;
                ++version;
            }
            return true;
        }
        if (const auto id = notify_message(notify->type)) {
            // rustnarok-client events.rs InstanceNotify: a chat line, then the window goes.
            const bool fail = notify->type == in_create_fail;
            auto line = msg(*id, fail ? "記憶迷宮 '%s'創立失敗，請再試一次" : "記憶迷宮已刪除");
            if (fail) line = fill(line, instance.name);
            notices_.push_back({line, fail ? ro::Rgba{255, 120, 120, 255} : ro::Rgba{255, 255, 255, 255}});
        }
        instance = Instance{};
        ++version;
        return true;
    }
    default: return false;
    }
}

void MemorialData::request_destroy() {
    if (instance.phase != Phase::made) return;
    outbox_.push_back(memorial::encode_command(memorial::command_destroy));
    traces_.push_back("memorial: destroy requested");
}

std::vector<std::string> MemorialData::lines(std::uint64_t now) const {
    using namespace memorial;
    std::vector<std::string> out;
    switch (instance.phase) {
    case Phase::none: break;
    case Phase::waiting:
        out.push_back(plain(fill(msg(msg_waiting, "%s 等候中"), instance.name)));
        if (instance.place) out.push_back(plain(fill(msg(msg_priority, "等候順序 : %d"), std::to_string(*instance.place))));
        break;
    case Phase::made:
        // 推論: "開放進場" while the idle limit runs (nobody inside:
        // instance_startidletimer), "進行中" once someone is in (the idle
        // limit is cleared by instance_stopidletimer). rustnarok-client
        // always shows 1339.
        out.push_back(plain(fill(msg(instance.idle_limit ? msg_ready : msg_in, instance.idle_limit ? "%s 開放進場" : "%s 進行中"),
                                 instance.name)));
        if (instance.time_limit) {
            out.push_back(plain(msg(msg_time_limit, "迷宮任務限制時間:")) + " " +
                          countdown_text(messages, seconds_left(instance.time_limit, now)));
        }
        if (instance.idle_limit) {
            out.push_back(plain(fill(msg(msg_enter_notice, "%s 時間內未進場時所申請之迷宮就會刪除"),
                                     countdown_text(messages, seconds_left(instance.idle_limit, now)))));
        }
        break;
    }
    return out;
}
