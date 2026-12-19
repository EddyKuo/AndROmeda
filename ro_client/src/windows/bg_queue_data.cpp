#include "windows/bg_queue_data.hpp"

#include "ro/packets_gen.hpp"

#include <algorithm>
#include <exception>

namespace gen = ro::protocol::gen;

namespace {

// Chat colours: an answer that went through, one that did not (the client's
// usual green / red system lines; rustnarok-client CHAT_ITEM / CHAT_ERROR).
constexpr ro::Rgba ok_color{140, 220, 140, 255}, error_color{255, 120, 120, 255};

std::uint16_t le16(std::span<const std::uint8_t> p) { return std::uint16_t(p[0] | p[1] << 8); }

// rathena safestrncpy(name, ..., NAME_LENGTH): 23 bytes and the NUL.
std::string field(const std::string& name) { return name.substr(0, 23); }

// Replaces the first %s or %d with each value in turn.
std::string fill(std::string text, const std::vector<std::string>& values) {
    for (const auto& value : values) {
        std::size_t at = std::string::npos;
        for (const char* code : {"%s", "%d"}) at = std::min(at, text.find(code));
        if (at == std::string::npos) break;
        text.replace(at, 2, value);
    }
    return text;
}

} // namespace

namespace bg_queue {

std::optional<std::size_t> apply_message(std::uint8_t result) {
    if (result >= 1 && result <= 8) return 2098 + std::size_t(result);
    if (result == 9) return 2108; // BG_APPLY_PARTYGUILD_LEADER: MSI_BATTLEFIELD_MSG_JOIN_ONLYBOSS
    if (result == 10) return 2107; // BG_APPLY_PLAYER_CLASS: MSI_BATTLEFIELD_MSG_NOTJOB
    return std::nullopt;
}

std::size_t cancel_message(std::uint8_t result) { return result == 1 ? 2110 : 2112; }

std::size_t ask_message(std::uint16_t kind) {
    return kind == kind_party ? msg_ask_alone + 1 : kind == kind_guild ? msg_ask_alone + 2 : msg_ask_alone;
}

ro::protocol::Bytes encode_apply(std::uint16_t kind, const std::string& name) {
    return gen::encode(gen::CzReqEntryQueueApply{kind, field(name)});
}

ro::protocol::Bytes encode_cancel(const std::string& name) { return gen::encode(gen::CzReqEntryQueueCancel{field(name)}); }

ro::protocol::Bytes encode_lobby_reply(bool accept, const std::string& name) {
    return gen::encode(gen::CzReplyLobbyAdmission{std::uint8_t(accept ? 1 : 2), field(name), field(name)});
}

ro::protocol::Bytes encode_ranking(const std::string& name) { return gen::encode(gen::CzReqEntryQueueRanking{field(name)}); }

} // namespace bg_queue

void BgQueueData::add_lengths(ro::protocol::PacketLengths& lengths) {
    // packets.yaml (rathena clif_packetdb.hpp:1525-1536, packets.hpp:218-221).
    for (const auto id : {bg_queue::cz_apply, bg_queue::zc_ack_apply, bg_queue::zc_notify_apply, bg_queue::cz_cancel,
                          bg_queue::zc_ack_cancel, bg_queue::zc_notify_lobby, bg_queue::cz_reply_lobby,
                          bg_queue::zc_ack_lobby, bg_queue::cz_ranking, bg_queue::zc_entry_init,
                          bg_queue::zc_notify_point}) {
        for (const auto& info : gen::packets) {
            if (info.id == id) lengths.set(id, info.length);
        }
    }
}

std::string BgQueueData::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

const ro::Battleground* BgQueueData::find(const std::string& name) const {
    if (!battlegrounds) return nullptr;
    for (const auto& bg : *battlegrounds) {
        if (bg.name == name) return &bg;
    }
    return nullptr;
}

std::string BgQueueData::level_line(const ro::Battleground& bg) const {
    using namespace bg_queue;
    const auto low = std::to_string(bg.condition[1]), high = std::to_string(bg.condition[2]);
    switch (bg.condition[0]) {
    case 1: return fill(msg(msg_level_down, "Base LV %d 以下"), {low});
    case 2: return fill(msg(msg_level_up, "Base LV %d 以上"), {low});
    case 3: return fill(msg(msg_level_range, "Base LV %d ~ %d"), {low, high});
    default: return msg(msg_no_limit, "無限制");
    }
}

bool BgQueueData::handle(std::span<const std::uint8_t> p, double now_ms) {
    using namespace bg_queue;
    if (p.size() < 2) return false;
    try {
        switch (le16(p)) {
        case zc_ack_apply: {
            // events.rs BattleQueue: queued on 1; a line by result.
            const auto in = gen::decode_as<gen::ZcAckEntryQueueApply>(p);
            traces_.push_back("bg_queue: apply result " + std::to_string(in.result) + " " + in.name_);
            if (in.result == apply_accept) {
                queued = in.name_;
                waiting.reset();
            }
            if (const auto id = apply_message(in.result)) {
                say(msg(*id, ""), in.result == apply_accept ? ok_color : error_color);
            }
            ++version;
            return true;
        }
        case zc_notify_apply: {
            const auto in = gen::decode_as<gen::ZcNotifyEntryQueueApply>(p);
            queued = in.name_;
            waiting = in.rank;
            ++version;
            return true;
        }
        case zc_ack_cancel: {
            const auto in = gen::decode_as<gen::ZcAckEntryQueueCancel>(p);
            traces_.push_back("bg_queue: cancel result " + std::to_string(in.result));
            if (in.result == 1) {
                queued.clear();
                waiting.reset();
            }
            say(msg(cancel_message(in.result), ""), ok_color);
            ++version;
            return true;
        }
        case zc_notify_lobby: {
            // events.rs QueueReady: the question, 20 s to answer.
            const auto in = gen::decode_as<gen::ZcNotifyLobbyAdmission>(p);
            traces_.push_back("bg_queue: lobby " + in.name_);
            lobby = Lobby{in.name_, in.lobby_name, now_ms + lobby_ms};
            ++version;
            return true;
        }
        case zc_ack_lobby: {
            // rathena clif_bg_queue_ack_lobby ("plays a gong sound"; which one
            // is not known, so none) -> events.rs QueueAccepted 1: 1542.
            const auto in = gen::decode_as<gen::ZcReplyAckLobbyAdmission>(p);
            if (in.result == 1) say(msg(msg_accepted, ""), ok_color);
            ++version;
            return true;
        }
        case zc_notify_point: {
            const auto in = gen::decode_as<gen::ZcBattlefieldNotifyPoint>(p);
            score = std::array<int, 2>{int(std::uint16_t(in.point_camp_a)), int(std::uint16_t(in.point_camp_b))};
            score_map = map_moves;
            traces_.push_back("bg_queue: score " + std::to_string((*score)[0]) + " : " + std::to_string((*score)[1]));
            return true;
        }
        case zc_entry_init:
            // clif_bg_queue_entry_init: "silently removes all the battlegrounds
            // stuff client side".
            traces_.push_back("bg_queue: entry init");
            queued.clear();
            waiting.reset();
            lobby.reset();
            ++inits;
            ++version;
            return true;
        default: return false;
        }
    } catch (const std::exception& error) {
        traces_.push_back(std::string("bg_queue: bad packet: ") + error.what());
        return true;
    }
}

void BgQueueData::tick(double now_ms) {
    if (lobby && now_ms >= lobby->until_ms) {
        lobby.reset();
        ++version;
    }
}

void BgQueueData::apply(std::uint16_t kind, const std::string& name) {
    outbox_.push_back(bg_queue::encode_apply(kind, name));
}

void BgQueueData::cancel() {
    if (!queued.empty()) outbox_.push_back(bg_queue::encode_cancel(queued));
}

void BgQueueData::answer_lobby(bool accept) {
    if (!lobby) return;
    outbox_.push_back(bg_queue::encode_lobby_reply(accept, lobby->name));
    lobby.reset();
    ++version;
}

void BgQueueData::ask_number() {
    if (!queued.empty()) outbox_.push_back(bg_queue::encode_ranking(queued));
}
