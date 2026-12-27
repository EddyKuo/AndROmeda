#include "game_api/change_tracker.hpp"

#include <algorithm>
#include <utility>

namespace client::game_api {

namespace {
GameEvent event(const char* type, Json::Object data) { return {type, {}, Json(std::move(data)), 0}; }

// Experience won since last: across level-ups too when the old level's need is known. Nothing when it cannot be told or
// went down (death).
std::optional<std::int64_t> gained(const std::optional<std::int64_t>& old_level, const std::optional<std::int64_t>& old_exp,
                                   const std::optional<std::int64_t>& old_next, const std::optional<std::int64_t>& level,
                                   const std::optional<std::int64_t>& exp) {
    if (!old_level || !old_exp || !level || !exp) return std::nullopt;
    if (*level == *old_level) return *exp > *old_exp ? std::optional(*exp - *old_exp) : std::nullopt;
    if (*level == *old_level + 1 && old_next && *old_next >= *old_exp) return *old_next - *old_exp + *exp;
    return std::nullopt;
}
} // namespace

std::vector<GameEvent> ChangeTracker::character(const Character& now) {
    std::vector<GameEvent> out;
    if (last_) {
        const auto& was = *last_;
        const auto base = gained(was.base_level, was.base_exp, was.base_next, now.base_level, now.base_exp);
        const auto job = gained(was.job_level, was.job_exp, was.job_next, now.job_level, now.job_exp);
        if (base || job) {
            out.push_back(event("ExpGained", {{"base", base ? Json(*base) : Json()}, {"job", job ? Json(*job) : Json()}}));
        }
        const auto level = [&](const char* kind, const std::optional<std::int64_t>& before,
                               const std::optional<std::int64_t>& after) {
            if (before && after && *after > *before) {
                out.push_back(event("LevelUp", {{"kind", kind}, {"level", *after}}));
            }
        };
        level("base", was.base_level, now.base_level);
        level("job", was.job_level, now.job_level);
        if (was.zeny && now.zeny && *was.zeny != *now.zeny) {
            out.push_back(event("ZenyChanged", {{"delta", *now.zeny - *was.zeny}}));
        }
    }
    last_ = now;
    return out;
}

std::vector<GameEvent> ChangeTracker::bag(std::map<std::uint32_t, std::int64_t> now) {
    std::vector<GameEvent> out;
    if (bag_) {
        for (const auto& [item, amount] : now) {
            const auto before = bag_->find(item);
            const auto delta = amount - (before == bag_->end() ? 0 : before->second);
            if (delta) out.push_back(event("BagChanged", {{"itemId", item}, {"delta", delta}}));
        }
        for (const auto& [item, amount] : *bag_) {
            if (!now.contains(item)) out.push_back(event("BagChanged", {{"itemId", item}, {"delta", -amount}}));
        }
    }
    bag_ = std::move(now);
    return out;
}

std::vector<GameEvent> ChangeTracker::link(bool connected, const std::string& reason) {
    std::vector<GameEvent> out;
    if (connected_ && *connected_ != connected) {
        out.push_back(event(connected ? "Reconnected" : "Disconnected",
                            {{"reason", connected || reason.empty() ? Json() : Json(reason)}}));
    }
    connected_ = connected;
    return out;
}

void ChangeTracker::forget() {
    last_.reset();
    bag_.reset();
}

DialogTracker::Change DialogTracker::observe(View now) {
    if (!now.open) now = View{};
    if (now == view_) return Change::none;
    const bool was_open = view_.open;
    view_ = std::move(now);
    ++step_;
    return view_.open == was_open ? Change::content : view_.open ? Change::opened : Change::closed;
}

void ShopTracker::observe(View now) {
    if (!now.open) now = View{};
    if (now == view_) return;
    // Choosing "buy" or "sell" keeps the opening; another NPC or an opening after a close is a new one.
    if (now.open && (!view_.open || view_.npc != now.npc)) ++opened_;
    view_ = std::move(now);
    ++revision_;
}

std::string ShopTracker::key() const {
    return view_.open ? std::to_string(view_.npc) + ":" + std::to_string(opened_) : std::string{};
}

} // namespace client::game_api
