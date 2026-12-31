// The drops on the world map (docs/3-features/33-ui/336-world-map-monsters.md
// section 7): MobDropDb on rows as tools/datagen/build_mob_drops.py writes
// them, and, given the file, on the whole table.
#include "windows/mob_drops.hpp"

#include <algorithm>
#include <cstdlib>
#include <iostream>
#include <sstream>
#include <string>

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
}

// db/re/level_penalty.yml Type Drop, db/re/mob_db.yml 1083, 1079, 1255, 1511
// (some of their drops); 9001 and the map drop on its map are made up.
const char* rows =
    "# a comment\n"
    "penalty\t-16\t50\npenalty\t-13\t60\npenalty\t-10\t70\npenalty\t-7\t80\npenalty\t-4\t90\n"
    "penalty\t4\t90\npenalty\t7\t80\npenalty\t10\t70\npenalty\t13\t60\npenalty\t16\t50\n"
    "mob\t1083\t1\t0\t光芒草\n"
    "drop\t1083\t710\t3\t0\ndrop\t1083\t510\t5000\t0\ndrop\t1083\t508\t1000\t0\n"
    "mob\t1079\t1\t0\t藍草\ndrop\t1079\t510\t2750\t0\n"
    "mob\t1255\t98\t0\t奈利蟲\ndrop\t1255\t510\t115\t0\ndrop\t1255\t4167\t1\t0\n"
    "mob\t1511\t69\t0\t古埃及王\ndrop\t1511\t608\t3500\t1\ndrop\t1511\t616\t200\t0\n"
    "mob\t9001\t10\t1\t活動魔物\ndrop\t9001\t510\t1000\t0\n"
    "mapdrop\tbeach_dun\t1255\t25271\t25\nmapdrop\tbeach_dun\t0\t510\t5\n"
    "spawn\tlou_dun01\t1083\t5\t5000\t0\n"
    "spawn\tcmd_fild01\t1083\t1\t1800000\t0\nspawn\tcmd_fild01\t1079\t6\t1800000\t0\n"
    "spawn\tbeach_dun\t1255\t20\t5000\t0\nspawn\tbeach_dun\t1255\t2\t180000\t0\n"
    "spawn\tmoc_pryd06\t1511\t1\t3600000\t1\n"
    "drop\t1255\tnot a number\t5\t0\nspawn\tbeach_dun\n\n";

void table(const MobDropDb& db) {
    const auto herb = db.drops(1083, "lou_dun01");
    require(herb.size() == 3 && herb[0].item == 510 && herb[0].rate == 50000 && herb[2].item == 710, "the most frequent first");
    const auto* boss = db.mob(1511);
    require(boss && boss->drops.size() == 2 && boss->drops[0].item == 616 && boss->drops[1].mvp, "MVP rewards after the others");
    const auto* beach = db.spawns("beach_dun");
    require(beach && beach->size() == 1 && beach->front().amount == 22 && beach->front().respawn_ms == 5000,
            "two spawn lines are one monster, back when the first is");
    require(!db.spawns("prontera") && !db.mob(1), "what is not there");
    require(db.drops(1255, "").size() == 2 && db.drops(1255, "beach_dun").size() == 4, "a map's own drops count on that map only");
}

void levels(const MobDropDb& db) {
    const auto& herb = *db.mob(1083);
    // Monster 1, hero 1..: differences 0, -3, -4, -6, -7, -15, -16, -98.
    const std::pair<int, int> expected[]{{0, 100}, {1, 100}, {4, 100}, {5, 90}, {7, 90}, {8, 80}, {16, 60}, {17, 50}, {99, 50}};
    for (const auto& [hero, percent] : expected) {
        require(db.penalty(herb, hero) == percent, "level 1 herb, hero " + std::to_string(hero));
    }
    const auto& nereid = *db.mob(1255);
    require(db.penalty(nereid, 94) == 90 && db.penalty(nereid, 95) == 100 && db.penalty(nereid, 82) == 50, "a stronger monster too");
    require(db.penalty(*db.mob(9001), 99) == 100, "MD_FIXEDITEMDROP: none");
    require(db.rate(herb, {510, 50000}, 99) == 25000, "half of 50 %");
    require(db.rate(nereid, {4167, 10}, 60) == 10, "a card stays at 1 of 10000");
    require(db.rate(nereid, {510, 1150}, 94) == 1030, "115 * 90 / 100 = 103, without the rest");
    require(db.rate(*db.mob(1511), {608, 35000, true}, 99) == 35000, "an MVP reward: none");
}

void search(const MobDropDb& db) {
    const auto found = db.sources(510, 98);
    require(found.size() == 4, "four places with 510");
    if (found.size() == 4) {
        require(found[0].map == "lou_dun01" && found[0].rate == 25000, "back in 5 seconds comes first");
        require(found[1].map == "beach_dun" && found[1].rate == 1155, "then the rarer one of the same kind, its two chances together");
        require(found[2].map == "cmd_fild01" && found[2].spawn.mob == 1083 && found[3].spawn.mob == 1079, "then what takes half an hour, by rate");
    }
    require(db.sources(608, 0).size() == 1 && db.sources(608, 0)[0].mvp, "an MVP reward is a source");
    require(db.sources(1, 0).empty(), "nothing drops item 1");
    const auto together = db.chances(1255, "beach_dun", 98);
    require(together.size() == 3 && together[0].item == 510 && together[0].rate == 1155, "1 - (1 - 1.15 %) * (1 - 0.005 %)");
    const auto places = db.places(1083);
    require(places.size() == 2 && places[0].first == "lou_dun01", "the map with the most first");
    const auto items = db.items();
    require(items.size() == 7 && std::ranges::is_sorted(items) && items.back() == 25271, "every item once");
}

void words() {
    using mob_drops::percent, mob_drops::respawn;
    require(percent(27500) == "27.5%" && percent(100000) == "100%" && percent(13750) == "13.75%", "percent");
    require(percent(10) == "0.01%" && percent(5) == "0.005%" && percent(1030) == "1.03%", "small percent");
    require(respawn(5000) == "5 秒" && respawn(50000) == "50 秒", "seconds");
    require(respawn(60000) == "1 分" && respawn(90000) == "1.5 分" && respawn(1800000) == "30 分", "minutes");
    require(respawn(3600000) == "1 小時" && respawn(18000000) == "5 小時", "hours");
}

} // namespace

int main(int argc, char** argv) {
    MobDropDb db;
    std::istringstream in(rows);
    require(db.read(in) == 10 + 5 + 9 + 2 + 6, "the rows that are right");
    table(db);
    levels(db);
    search(db);
    words();
    // The whole table, when it was built.
    MobDropDb whole;
    if (argc > 1 && whole.load(argv[1])) {
        require(whole.mobs().size() > 2000 && whole.items().size() > 2000, "the whole table");
        const auto herb = whole.sources(510, 0);
        require(std::ranges::any_of(herb, [](const auto& s) { return s.map == "lou_dun01" && s.rate == 50000; }), "510 in lou_dun01");
        for (const auto& [id, mob] : whole.mobs()) {
            require(!mob.name.empty(), "a name for " + std::to_string(id));
            for (const auto& drop : mob.drops) require(drop.rate > 0 && drop.rate <= MobDropDb::rate_max, "the rate of " + std::to_string(id));
        }
        std::cout << "mob_drops.tsv: " << whole.mobs().size() << " monsters, " << whole.items().size() << " items\n";
    }
    if (failures) return EXIT_FAILURE;
    std::cout << "mob_drops_test: all passed\n";
    return EXIT_SUCCESS;
}
