#include "windows/mob_drops.hpp"

#include <algorithm>
#include <array>
#include <charconv>
#include <fstream>
#include <istream>
#include <optional>
#include <set>
#include <string_view>
#include <tuple>

namespace {

std::vector<std::string_view> split(std::string_view line) {
    std::vector<std::string_view> out;
    for (std::size_t at = 0;;) {
        const auto tab = line.find('\t', at);
        out.push_back(line.substr(at, tab == std::string_view::npos ? tab : tab - at));
        if (tab == std::string_view::npos) return out;
        at = tab + 1;
    }
}

// The fields from the second on as numbers; nothing when one is not.
template <std::size_t N>
std::optional<std::array<int, N>> numbers(const std::vector<std::string_view>& fields, std::size_t first) {
    std::array<int, N> out{};
    if (fields.size() < first + N) return std::nullopt;
    for (std::size_t i = 0; i < N; ++i) {
        const auto text = fields[first + i];
        const auto [end, error] = std::from_chars(text.data(), text.data() + text.size(), out[i]);
        if (error != std::errc{} || end != text.data() + text.size()) return std::nullopt;
    }
    return out;
}

bool before(const MobDropDb::Drop& a, const MobDropDb::Drop& b) {
    return std::tuple(a.mvp, -a.rate, a.item) < std::tuple(b.mvp, -b.rate, b.item);
}

} // namespace

std::size_t MobDropDb::load(const std::filesystem::path& file) {
    std::ifstream in(file, std::ios::binary);
    return in ? read(in) : 0;
}

std::size_t MobDropDb::read(std::istream& in) {
    std::size_t rows = 0;
    std::string line;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        const auto f = split(line);
        if (f[0] == "penalty") {
            const auto n = numbers<2>(f, 1);
            if (!n) continue;
            penalty_[(*n)[0]] = (*n)[1];
        } else if (f[0] == "mob") {
            const auto n = numbers<3>(f, 1);
            if (!n || f.size() < 5) continue;
            auto& mob = mobs_[std::uint32_t((*n)[0])];
            mob.level = (*n)[1], mob.fixed = (*n)[2] != 0, mob.name = std::string(f[4]);
        } else if (f[0] == "drop") {
            const auto n = numbers<4>(f, 1);
            if (!n) continue;
            mobs_[std::uint32_t((*n)[0])].drops.push_back({std::uint32_t((*n)[1]), (*n)[2] * 10, (*n)[3] != 0, false});
        } else if (f[0] == "mapdrop") {
            const auto n = numbers<3>(f, 2);
            if (!n) continue;
            map_drops_[std::string(f[1])].emplace(std::uint32_t((*n)[0]), Drop{std::uint32_t((*n)[1]), (*n)[2], false, true});
        } else if (f[0] == "spawn") {
            const auto n = numbers<4>(f, 2);
            if (!n) continue;
            auto& list = spawns_[std::string(f[1])];
            const Spawn row{std::uint32_t((*n)[0]), (*n)[1], (*n)[2], (*n)[3] != 0};
            const auto same = std::ranges::find(list, row.mob, &Spawn::mob);
            if (same == list.end()) {
                list.push_back(row);
            } else {
                same->amount += row.amount;
                same->respawn_ms = std::min(same->respawn_ms, row.respawn_ms);
            }
        } else {
            continue;
        }
        ++rows;
    }
    for (auto& [id, mob] : mobs_) std::ranges::sort(mob.drops, before);
    return rows;
}

const MobDropDb::Mob* MobDropDb::mob(std::uint32_t id) const {
    const auto found = mobs_.find(id);
    return found == mobs_.end() ? nullptr : &found->second;
}

const std::vector<MobDropDb::Spawn>* MobDropDb::spawns(const std::string& map) const {
    const auto found = spawns_.find(map);
    return found == spawns_.end() ? nullptr : &found->second;
}

std::vector<std::pair<std::string, MobDropDb::Spawn>> MobDropDb::places(std::uint32_t mob) const {
    std::vector<std::pair<std::string, Spawn>> out;
    for (const auto& [map, list] : spawns_) {
        for (const auto& spawn : list) {
            if (spawn.mob == mob) out.emplace_back(map, spawn);
        }
    }
    std::ranges::sort(out, [](const auto& a, const auto& b) {
        return std::tuple(-a.second.amount, a.second.respawn_ms, a.first) < std::tuple(-b.second.amount, b.second.respawn_ms, b.first);
    });
    return out;
}

std::vector<MobDropDb::Drop> MobDropDb::drops(std::uint32_t mob_id, const std::string& map) const {
    const auto* found = mob(mob_id);
    auto out = found ? found->drops : std::vector<Drop>{};
    if (const auto own = map_drops_.find(map); own != map_drops_.end()) {
        for (const std::uint32_t whose : {std::uint32_t{0}, mob_id}) {
            const auto [first, last] = own->second.equal_range(whose);
            for (auto it = first; it != last; ++it) out.push_back(it->second);
        }
        std::ranges::sort(out, before);
    }
    return out;
}

int MobDropDb::penalty(const Mob& mob, int hero_level) const {
    if (hero_level <= 0 || mob.fixed) return 100;
    // PenaltyDatabase::loadingFinished (pc.cpp): between two steps the one nearer to 0 holds.
    const int difference = mob.level - hero_level;
    int out = 100;
    if (difference >= 0) {
        for (const auto& [step, rate] : penalty_) {
            if (step >= 0 && step <= difference) out = rate;
        }
    } else {
        for (auto it = penalty_.rbegin(); it != penalty_.rend(); ++it) {
            if (it->first <= 0 && it->first >= difference) out = it->second;
        }
    }
    return out;
}

int MobDropDb::rate(const Mob& mob, const Drop& drop, int hero_level) const {
    if (drop.mvp) return drop.rate;
    const int unit = drop.here ? 1 : 10; // the server counts the monster's own drops of 10000, without a rest
    const auto changed = int(std::int64_t(drop.rate / unit) * penalty(mob, hero_level) / 100);
    return std::min(std::max(changed, 1) * unit, rate_max);
}

std::vector<MobDropDb::Chance> MobDropDb::chances(std::uint32_t mob_id, const std::string& map, int hero_level) const {
    std::vector<Chance> out;
    const auto* found = mob(mob_id);
    if (!found) return out;
    for (const auto& drop : drops(mob_id, map)) {
        const int rate = this->rate(*found, drop, hero_level);
        const auto same = std::ranges::find_if(out, [&](const Chance& c) { return c.item == drop.item && c.mvp == drop.mvp; });
        if (same == out.end()) {
            out.push_back({drop.item, rate, drop.mvp});
        } else { // each is rolled for itself (mob.cpp mob_dead)
            same->rate = int(rate_max - std::int64_t(rate_max - same->rate) * (rate_max - rate) / rate_max);
        }
    }
    std::ranges::stable_sort(out, [](const Chance& a, const Chance& b) { return std::tie(a.mvp, b.rate) < std::tie(b.mvp, a.rate); });
    return out;
}

std::vector<MobDropDb::Source> MobDropDb::sources(std::uint32_t item, int hero_level) const {
    std::vector<Source> out;
    for (const auto& [map, list] : spawns_) {
        for (const auto& spawn : list) {
            for (const auto& chance : chances(spawn.mob, map, hero_level)) {
                if (chance.item == item) out.push_back({map, spawn, chance.rate, chance.mvp});
            }
        }
    }
    std::ranges::sort(out, [](const Source& a, const Source& b) {
        const bool a_late = a.spawn.respawn_ms > mob_drops::soon_ms, b_late = b.spawn.respawn_ms > mob_drops::soon_ms;
        return std::tie(a_late, b.rate, b.spawn.amount, a.map, a.spawn.mob) < std::tie(b_late, a.rate, a.spawn.amount, b.map, b.spawn.mob);
    });
    return out;
}

std::vector<std::uint32_t> MobDropDb::items() const {
    std::set<std::uint32_t> out;
    for (const auto& [id, mob] : mobs_) {
        for (const auto& drop : mob.drops) out.insert(drop.item);
    }
    for (const auto& [map, list] : map_drops_) {
        for (const auto& [mob, drop] : list) out.insert(drop.item);
    }
    return {out.begin(), out.end()};
}

namespace mob_drops {

std::string percent(int rate) {
    // Thousandths of a percent.
    auto rest = std::to_string(rate % 1000);
    rest.insert(0, 3 - rest.size(), '0');
    while (!rest.empty() && rest.back() == '0') rest.pop_back();
    return std::to_string(rate / 1000) + (rest.empty() ? "" : "." + rest) + "%";
}

std::string respawn(int ms) {
    const auto one_place = [](int tenths) {
        return std::to_string(tenths / 10) + (tenths % 10 ? "." + std::to_string(tenths % 10) : "");
    };
    if (ms < 60000) return std::to_string(std::max(1, ms / 1000)) + " 秒";
    if (ms < 3600000) return one_place(ms / 6000) + " 分";
    return one_place(int(std::int64_t(ms) / 360000)) + " 小時";
}

} // namespace mob_drops
