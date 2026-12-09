#include "skills/cooldowns.hpp"

#include <algorithm>
#include <fstream>
#include <sstream>

namespace client {

std::size_t Cooldowns::load_item_delays(const std::filesystem::path& path) {
    std::ifstream in(path);
    std::string line;
    std::size_t count = 0;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty() || line[0] == '#') continue;
        std::istringstream fields(line);
        std::string id, ms, status;
        if (!std::getline(fields, id, '\t') || !std::getline(fields, ms, '\t')) continue;
        std::getline(fields, status, '\t');
        try {
            set_item_delay(std::uint32_t(std::stoul(id)), std::stod(ms), status);
            ++count;
        } catch (const std::exception&) {
        }
    }
    return count;
}

void Cooldowns::set_item_delay(std::uint32_t item, double ms, std::string status) {
    delays_[item] = {ms, std::move(status)};
}

const Cooldowns::ItemDelay* Cooldowns::item_delay(std::uint32_t item) const {
    const auto found = delays_.find(item);
    return found == delays_.end() ? nullptr : &found->second;
}

void Cooldowns::skill(std::uint16_t id, double ms, double now) {
    if (ms <= 0) skills_.erase(id);
    else skills_[id] = {now, ms};
}

void Cooldowns::global(double ms, double now) {
    // ShortCut.js setDelayOnIndex: a new delay that ends sooner changes nothing.
    if (ms <= 0 || (global_ && global_->end() >= now + ms)) return;
    global_ = Span{now, ms};
}

void Cooldowns::item_used(std::uint32_t item, double now) {
    const auto* delay = item_delay(item);
    if (!delay || delay->ms <= 0) return;
    // A Delay.Status item: its status packet (item_status) brings the
    // server's own time; until then the item_db Delay.Duration.
    if (!delay->status.empty()) statuses_[delay->status] = {now, delay->ms};
    else items_[item] = {now, delay->ms};
}

bool Cooldowns::item_status(std::uint32_t val1, double ms, double now) {
    const auto* delay = item_delay(val1);
    if (!delay || delay->status.empty() || ms <= 0) return false;
    statuses_[delay->status] = {now, ms};
    return true;
}

void Cooldowns::clear() {
    skills_.clear();
    global_.reset();
    items_.clear();
    statuses_.clear();
}

std::optional<float> Cooldowns::share(const Span* span, double now) {
    if (!span || span->length <= 0 || now >= span->end()) return std::nullopt;
    return float(std::clamp((now - span->start) / span->length, 0.0, 1.0));
}

std::optional<float> Cooldowns::skill_share(std::uint16_t id, double now) const {
    // The one that ends last shows (rustnarok-client keeps one block per skill;
    // roBrowserLegacy keeps the later end per icon).
    const Span* best = nullptr;
    if (const auto found = skills_.find(id); found != skills_.end() && now < found->second.end()) best = &found->second;
    if (global_ && now < global_->end() && (!best || global_->end() > best->end())) best = &*global_;
    return share(best, now);
}

std::optional<float> Cooldowns::item_share(std::uint32_t item, double now) const {
    if (const auto found = items_.find(item); found != items_.end()) {
        if (auto passed = share(&found->second, now)) return passed;
    }
    if (const auto* delay = item_delay(item); delay && !delay->status.empty()) {
        if (const auto found = statuses_.find(delay->status); found != statuses_.end()) return share(&found->second, now);
    }
    return std::nullopt;
}

std::vector<Cooldowns::Active> Cooldowns::active(double now) const {
    std::vector<Active> out;
    const auto add = [&](std::string kind, std::uint32_t id, std::string status, const Span& span) {
        if (const auto passed = share(&span, now)) out.push_back({std::move(kind), std::move(status), id, *passed, span.end() - now});
    };
    for (const auto& [id, span] : skills_) add("skill", id, "", span);
    if (global_) add("global", 0, "", *global_);
    for (const auto& [id, span] : items_) add("item", id, "", span);
    for (const auto& [name, span] : statuses_) add("status", 0, name, span);
    return out;
}

std::uint64_t Cooldowns::key(double now) const {
    std::uint64_t key = 1469598103934665603ull;
    const auto mix = [&](std::uint64_t value) { key = (key ^ value) * 1099511628211ull; };
    const auto add = [&](std::uint64_t id, const Span& span) {
        if (const auto passed = share(&span, now)) {
            mix(id);
            mix(std::uint64_t(*passed * steps));
        }
    };
    for (const auto& [id, span] : skills_) add(id, span);
    if (global_) add(0xffffffffull, *global_);
    for (const auto& [id, span] : items_) add(0x100000000ull + id, span);
    for (const auto& [name, span] : statuses_) add(std::hash<std::string>{}(name), span);
    return key;
}

} // namespace client
