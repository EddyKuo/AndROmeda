#include "windows/map_monsters.hpp"

#include <algorithm>
#include <map>
#include <utility>

namespace map_monsters {

bool is_plant(std::uint32_t mob_class) { return mob_class >= 1078 && mob_class <= 1085; }

Range suggest(int typical_level, int max_level) {
    if (typical_level <= 0) return {};
    // level_penalty.yml: 100% from Difference -5, 140% at +10 (see the header).
    const int from = std::clamp(typical_level - 10, 1, max_level);
    const int to = std::clamp(typical_level + 5, from, max_level);
    return {from, to};
}

Summary summarize(const WorldInfoDb& db, const std::string& map, const MobDropDb* drops) {
    Summary out;
    std::map<std::pair<std::uint32_t, std::string>, std::size_t> index;
    for (const auto& row : db.mobs) {
        if (row.map != map || row.name.empty()) continue;
        const auto mob_class = row.mob_class();
        const auto key = std::make_pair(mob_class, row.name);
        const auto found = index.find(key);
        if (found != index.end()) {
            auto& m = out.monsters[found->second];
            m.amount += row.amount();
            m.level = std::max(m.level, row.level);
            m.mvp = m.mvp || row.type == 301;
            continue;
        }
        index.emplace(key, out.monsters.size());
        out.monsters.push_back({row.name, mob_class, row.level, row.amount(), row.type == 301, is_plant(mob_class)});
    }
    if (const auto* spawns = drops ? drops->spawns(map) : nullptr) {
        std::map<std::uint32_t, std::string> names;
        for (const auto& m : out.monsters) names.emplace(m.mob_class, m.name);
        out.monsters.clear();
        out.served = true;
        for (const auto& s : *spawns) {
            const auto* mob = drops->mob(s.mob);
            if (!mob) continue;
            const auto known = names.find(s.mob);
            out.monsters.push_back({known != names.end() ? known->second : mob->name, s.mob, mob->level, s.amount, s.mvp,
                                    is_plant(s.mob), s.respawn_ms});
        }
    }
    std::ranges::sort(out.monsters, [](const Monster& a, const Monster& b) {
        return a.level != b.level ? a.level < b.level : a.name < b.name;
    });
    // Levels: amount-weighted, without MVPs and herbs.
    std::vector<std::pair<int, int>> levels; // level, amount
    for (const auto& m : out.monsters) {
        if (m.mvp || m.plant || m.level <= 0) continue;
        levels.emplace_back(m.level, std::max(1, m.amount));
        out.counted += std::max(1, m.amount);
    }
    if (levels.empty()) return out;
    out.min_level = levels.front().first; // monsters are sorted by level
    out.max_level = levels.back().first;
    // The lower median: the first level where half the monsters are reached.
    int seen = 0;
    for (const auto& [level, amount] : levels) {
        seen += amount;
        if (2 * seen >= out.counted) {
            out.typical_level = level;
            break;
        }
    }
    const auto range = suggest(out.typical_level);
    out.suggest_from = range.from, out.suggest_to = range.to;
    return out;
}

int fit(const Summary& s, int hero_level) {
    if (!s.has_levels() || hero_level <= 0) return 0;
    if (hero_level < s.suggest_from) return -1;
    if (hero_level > s.suggest_to) return 1;
    return 0;
}

} // namespace map_monsters
