#pragma once

#include "ui/minimap_marks.hpp"

#include "ro/packets_gen.hpp"

#include <cstdint>
#include <functional>
#include <map>
#include <set>
#include <string>
#include <vector>

// boss55 (docs/3-features/33-ui/335-minimap-markers.md §8): ro_server's
// map-wide marks of every MVP and boss on the map, ZC_ROSERVER_BOSS_MARKS
// 0x7f00 (protocol/packets.yaml, docs/2-dev/22-server/226-custom-packets.md).
// rathena never sends it, so against rathena the radar stays empty and the
// minimap is as before. No GL here (ro_client/tests/boss_radar_test.cpp).
namespace boss_radar {

struct Mark {
    std::uint16_t mob_class = 0;
    std::uint8_t type = 0; // rathena e_mob_bosstype: 1 mini-boss, 2 MVP
    std::uint16_t x = 0, y = 0;
    std::string name;      // the server's name (md->name)
};

class Radar {
public:
    // full 1: the list replaces every mark (also an empty list: a map
    // without bosses). full 0: each entry adds or moves its mark, boss type
    // 0 removes it (the monster died or left the map).
    void apply(const ro::protocol::gen::ZcRoserverBossMarks& packet);
    // A map change: the old map's marks go (the server sends the new map's
    // list once the map is loaded).
    void clear() { marks_.clear(); }
    [[nodiscard]] const std::map<std::uint32_t, Mark>& marks() const { return marks_; }

    // The minimap spots, by unit id, but the ones in `in_sight` (the unit's
    // own isBoss mark is drawn for those). Named by the client's monster
    // table (monster(class)), else as the server sent it.
    [[nodiscard]] std::vector<minimap_marks::Spot>
    spots(const std::set<std::uint32_t>& in_sight,
          const std::function<const std::string*(std::uint32_t)>& monster) const;

private:
    std::map<std::uint32_t, Mark> marks_;
};

} // namespace boss_radar
