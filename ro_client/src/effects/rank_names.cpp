#include "effects/rank_names.hpp"

namespace {

std::uint16_t u16(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 2 <= p.size() ? std::uint16_t(p[at] | p[at + 1] << 8) : 0;
}
std::uint32_t u32(std::span<const std::uint8_t> p, std::size_t at) {
    return at + 4 <= p.size() ? std::uint32_t(p[at] | p[at + 1] << 8 | p[at + 2] << 16 | std::uint32_t(p[at + 3]) << 24) : 0;
}
std::string text(std::span<const std::uint8_t> p, std::size_t at, std::size_t size) {
    std::string out;
    for (std::size_t i = at; i < at + size && i < p.size() && p[i]; ++i) out += char(p[i]);
    return out;
}

constexpr double name_ttl_ms = 8000; // OwnerNameResolver.getNameByGID ttl
constexpr double rank_wait_ms = 5000; // Main.js onRank timeout
constexpr ro::Rgba announce{255, 240, 120, 255}; // ChatBox.TYPE.ANNOUNCE, as coverage_extras.cpp

} // namespace

ro::protocol::Bytes rank_names::encode_reqname_bygid(std::uint32_t char_id) {
    return {std::uint8_t(cz_reqname_bygid), std::uint8_t(cz_reqname_bygid >> 8), std::uint8_t(char_id),
            std::uint8_t(char_id >> 8), std::uint8_t(char_id >> 16), std::uint8_t(char_id >> 24)};
}

const std::string* CharNames::find(std::uint32_t char_id) const {
    const auto found = names_.find(char_id);
    return found == names_.end() ? nullptr : &found->second;
}

void CharNames::request(std::uint32_t char_id, double now_ms) {
    if (!char_id || names_.contains(char_id)) return;
    if (const auto asked = asked_.find(char_id); asked != asked_.end() && now_ms - asked->second < name_ttl_ms) return;
    asked_[char_id] = now_ms;
    outbox_.push_back(rank_names::encode_reqname_bygid(char_id));
}

bool CharNames::observe(std::span<const std::uint8_t> p) {
    if (p.size() < 32 || u16(p, 0) != rank_names::zc_ack_reqname_bygid) return false;
    const auto id = u32(p, 4);
    // flag 3: found, 2: not (rathena clif_solved_charname, name[0] ? 3 : 2).
    if (auto name = text(p, 8, 24); !name.empty()) names_[id] = std::move(name);
    return asked_.erase(id) > 0;
}

std::string RankNames::msg(std::size_t id, const char* fallback) const {
    if (messages && id < messages->size() && !(*messages)[id].empty()) return (*messages)[id];
    return fallback;
}

bool RankNames::handle(std::span<const std::uint8_t> p, double now_ms) {
    if (p.size() < 2) return false;
    const auto id = u16(p, 0);
    if (id == rank_names::zc_ack_reqname_bygid) {
        const bool ours = names.observe(p);
        if (board_) tick(now_ms);
        return ours;
    }
    if (id != rank_names::zc_ack_ranking2 || p.size() < 84) return false;
    // PACKET_ZC_ACK_RANKING2: type.W, chars.10L, points.10L (88 bytes).
    Board board;
    board.type = u16(p, 2);
    board.since_ms = now_ms;
    for (std::size_t i = 0; i < 10; ++i) {
        board.ids[i] = u32(p, 4 + i * 4);
        board.points[i] = u32(p, 44 + i * 4);
        names.request(board.ids[i], now_ms);
    }
    board_ = board;
    tick(now_ms);
    return true;
}

void RankNames::tick(double now_ms) {
    if (!board_) return;
    bool waiting = false;
    for (const auto cid : board_->ids) waiting |= cid && !names.find(cid) && names.pending(cid);
    if (waiting && now_ms - board_->since_ms < rank_wait_ms) return;
    print(now_ms);
}

void RankNames::print(double) {
    // Main.js onRankDisplay: header with msgstringtable 2386..2389 and 2383,
    // then "[rank] name : points <2385>" for the ten places.
    const auto& b = *board_;
    const char* fallback[] = {"BlackSmith", "Alchemist", "Taekwon", "Killer"};
    const std::string title = b.type < 4 ? msg(2386 + b.type, fallback[b.type]) : "Unknown";
    notices_.push_back({"=========== " + title + " " + msg(2383, "排行") + " ===========", announce});
    for (std::size_t i = 0; i < 10; ++i) {
        const auto* name = b.ids[i] ? names.find(b.ids[i]) : nullptr;
        notices_.push_back({"[" + std::to_string(i + 1) + "] " + (name ? *name : std::string("None")) + " : " +
                                std::to_string(b.points[i]) + " " + msg(2385, "點數"),
                            announce});
    }
    board_.reset();
}
