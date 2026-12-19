#include "ui/boss_radar.hpp"

namespace boss_radar {

void Radar::apply(const ro::protocol::gen::ZcRoserverBossMarks& packet) {
    if (packet.full) marks_.clear();
    for (const auto& e : packet.marks) {
        if (e.boss_type == minimap_marks::bosstype_none) {
            marks_.erase(e.gid);
            continue;
        }
        marks_[e.gid] = {e.mob_class, e.boss_type, e.x, e.y, e.name};
    }
}

std::vector<minimap_marks::Spot> Radar::spots(const std::set<std::uint32_t>& in_sight,
                                              const std::function<const std::string*(std::uint32_t)>& monster) const {
    std::vector<minimap_marks::Spot> out;
    for (const auto& [gid, mark] : marks_) {
        if (in_sight.contains(gid)) continue;
        const std::string* chinese = monster ? monster(mark.mob_class) : nullptr;
        const auto kind =
            mark.type == minimap_marks::bosstype_mvp ? minimap_marks::Kind::mvp : minimap_marks::Kind::mini_boss;
        out.push_back({mark.x, mark.y, kind, chinese ? *chinese : mark.name});
    }
    return out;
}

} // namespace boss_radar
