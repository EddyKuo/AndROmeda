#include "game_api/attack_evidence.hpp"

namespace client::game_api {

void AttackEvidence::seen(const std::string& monster, double now_ms) {
    monsters_.try_emplace(monster, Seen{.since = now_ms});
}

void AttackEvidence::hit_by(const std::string& monster, Side by, double now_ms) {
    seen(monster, now_ms);
    auto& m = monsters_[monster];
    (by == Side::us ? m.by_us : by == Side::other ? m.by_other : m.by_unknown) = now_ms;
}

void AttackEvidence::aimed_at(const std::string& monster, Side at, double now_ms) {
    if (at == Side::unknown) return;
    seen(monster, now_ms);
    auto& m = monsters_[monster];
    (at == Side::us ? m.at_us : m.at_other) = now_ms;
}

std::optional<bool> AttackEvidence::attacking_us(const std::string& monster, double now_ms) const {
    const auto found = monsters_.find(monster);
    if (found == monsters_.end()) return std::nullopt;
    const auto& m = found->second;
    // The last one it went for is whom it is after: a monster taken over by somebody else is no longer on us.
    if (now_ms - m.at_us <= window_ms && m.at_us >= m.at_other) return true;
    if (now_ms - m.since < settle_ms && now_ms - m.at_other > window_ms) return std::nullopt;
    return false;
}

std::optional<bool> AttackEvidence::engaged_by_others(const std::string& monster, bool hurt, bool strangers, double now_ms) const {
    const auto found = monsters_.find(monster);
    if (found == monsters_.end()) return std::nullopt;
    const auto& m = found->second;
    const auto lately = [now_ms](double at) { return now_ms - at <= window_ms; };
    if (lately(m.by_other) || lately(m.at_other)) return true;
    if (lately(m.by_unknown)) return std::nullopt;
    if (lately(m.by_us) || lately(m.at_us)) return false;
    if ((strangers || hurt) && now_ms - m.since < settle_ms) return std::nullopt;
    // Hurt by somebody nobody saw: unless it was us, some time ago.
    if (hurt && m.by_us == never && m.by_other == never) return std::nullopt;
    return false;
}

} // namespace client::game_api
