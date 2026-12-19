// boss55 (docs/3-features/33-ui/335-minimap-markers.md §8): ro_server's map-wide
// boss marks, ZC_ROSERVER_BOSS_MARKS 0x7f00. A full list replaces the marks,
// a change adds, moves or (boss type 0) removes one; the minimap gets MVPs
// red and bosses orange, named from the client's monster table, and leaves
// out the bosses in sight (the unit is drawn instead).
#include "ui/boss_radar.hpp"

#include "ro/packets_gen.hpp"

#include <iostream>
#include <set>
#include <string>

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

using ro::protocol::gen::ZcRoserverBossMarks;
using ro::protocol::gen::ZcRoserverBossMarksEntry;

ZcRoserverBossMarksEntry entry(std::uint32_t gid, std::uint16_t cls, std::uint8_t type, std::uint16_t x,
                               std::uint16_t y, std::string name) {
    ZcRoserverBossMarksEntry e;
    e.gid = gid;
    e.mob_class = cls;
    e.boss_type = type;
    e.x = x;
    e.y = y;
    e.name = std::move(name);
    return e;
}

// Through the wire bytes, as the handler gets them.
void apply(boss_radar::Radar& radar, std::uint8_t full, std::vector<ZcRoserverBossMarksEntry> marks) {
    ZcRoserverBossMarks p;
    p.full = full;
    p.marks = std::move(marks);
    const auto bytes = ro::protocol::gen::encode(p);
    radar.apply(ro::protocol::gen::decode_as<ZcRoserverBossMarks>(bytes));
}

const std::string* chinese(std::uint32_t cls) {
    static const std::string baphomet = "巴風特";
    return cls == 1039 ? &baphomet : nullptr;
}

void lifecycle() {
    boss_radar::Radar radar;
    apply(radar, 1, {entry(10, 1039, 2, 50, 60, "Baphomet"), entry(11, 1090, 1, 20, 30, "Mastering")});
    require(radar.marks().size() == 2, "a full list holds both bosses");

    auto spots = radar.spots({}, chinese);
    require(spots.size() == 2, "two spots");
    require(spots[0].kind == minimap_marks::Kind::mvp && spots[0].x == 50 && spots[0].y == 60, "boss type 2 is an MVP mark at its cell");
    require(spots[0].name == "巴風特", "the MVP is named from the client's monster table");
    require(spots[1].kind == minimap_marks::Kind::mini_boss, "boss type 1 is a mini-boss mark");
    require(spots[1].name == "Mastering", "a class the table lacks keeps the server's name");

    apply(radar, 0, {entry(10, 1039, 2, 70, 80, "Baphomet")});
    spots = radar.spots({}, chinese);
    require(spots.size() == 2 && spots[0].x == 70 && spots[0].y == 80, "a change moves the mark");

    require(radar.spots({10}, chinese).size() == 1, "a boss in sight is left to the unit's own mark");

    apply(radar, 0, {entry(10, 1039, 0, 0, 0, "")});
    require(radar.marks().size() == 1 && !radar.marks().contains(10), "boss type 0 removes the dead boss");

    apply(radar, 0, {entry(12, 1086, 2, 5, 5, "Golden Thief Bug")});
    require(radar.marks().size() == 2, "a spawned boss is added");

    apply(radar, 1, {});
    require(radar.marks().empty(), "an empty full list (a map without bosses) clears every mark");

    apply(radar, 1, {entry(13, 1039, 2, 1, 1, "Baphomet")});
    radar.clear();
    require(radar.marks().empty(), "clear (map change) drops the marks");
}

void without_server() {
    // A real rathena never sends 0x7f00: the radar stays empty, nothing is drawn.
    boss_radar::Radar radar;
    require(radar.spots({}, chinese).empty(), "no packet, no spots");
}

} // namespace

int main() {
    lifecycle();
    without_server();
    if (failures) return 1;
    std::cout << "boss_radar_test: ok\n";
    return 0;
}
