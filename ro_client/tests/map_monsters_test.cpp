// world-map-monsters (docs/3-features/33-ui/336-world-map-monsters.md): the
// Navi_Mob field order in WorldInfoDb::load, and map_monsters::summarize /
// suggest / fit on rows taken from twRO's navi_mob_tw.lub (build/world_info.tsv).
#include "windows/map_monsters.hpp"

#include <cstdlib>
#include <filesystem>
#include <fstream>
#include <iostream>
#include <sstream>
#include <string>

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

// Rows as build_world_info.py writes them: map, id, type, amount<<16|class,
// name (twRO ends it with a space), sprite, level, element/size/race.
const char* rows =
    "mob\tprt_maze03\t24793\t300\t656397\t黑蛇 \tSIDE_WINDER\t70\t1638658\n"
    "mob\tprt_maze03\t24794\t300\t1967115\t赤蒼蠅 \tHUNTER_FLY\t63\t2883588\n"
    "mob\tprt_maze03\t24804\t300\t1639501\t小巴風特 \tBAPHOMET_\t57\t1769478\n"
    "mob\tprt_maze03\t24805\t301\t66575\t巴風特 \tBAPHOMET\t81\t4391430\n"
    "mob\tprt_maze03\t24919\t300\t132157\t紅菇 \tRED_MUSHROOM\t1\t1441795\n"
    "mob\tabbey01\t24620\t300\t3671052\t綠腐屍 \tGHOUL\t61\t3211521\n"
    "mob\tpay_fild01\t23355\t300\t1967082\t波利 \tPORING\t1\t1376515\n"
    // Made up: a second Poring spawn line (x10) on the same map.
    "mob\tpay_fild01\t90000\t300\t656362\t波利 \tPORING\t1\t1376515\n"
    "mob\tpay_fild01\t23356\t300\t1967087\t綠棉蟲 \tFABRE\t6\t1441796\n"
    "mob\tpay_fild01\t23357\t300\t9176050\t樹精 \tWILOW\t8\t1442051\n"
    "mob\tpay_fild01\t26781\t300\t328760\t綠草 \tGREEN_PLANT\t1\t1441795\n"
    // A nameless row (twRO has three, e.g. gl_cas02_ NG_CHIMERA).
    "mob\tpay_fild01\t90001\t300\t65536\t\t\t0\t0\n";

WorldInfoDb load() {
    const auto file = std::filesystem::temp_directory_path() / "ro_map_monsters_test.tsv";
    {
        std::ofstream out(file, std::ios::binary);
        out << rows;
    }
    WorldInfoDb db;
    require(db.load(file) > 0, "the rows load");
    std::filesystem::remove(file);
    return db;
}

void fields(const WorldInfoDb& db) {
    require(db.mobs.size() == 12, "twelve rows");
    const auto& ghoul = db.mobs[5];
    // 3671052 = 56 << 16 | 1036 (GHOUL); 3211521 = 0x310101: element 49 (Undead 2), size 1, race 1 (Undead).
    require(ghoul.amount() == 56 && ghoul.mob_class() == 1036, "amount and class from the 4th field");
    require(ghoul.race() == 1 && ghoul.info == 3211521, "element / size / race from the 8th field");
    require(ghoul.level == 61 && ghoul.name == "綠腐屍", "level, and the name without its trailing space");
}

void maze(const WorldInfoDb& db) {
    const auto s = map_monsters::summarize(db, "prt_maze03");
    require(s.monsters.size() == 5, "five monsters listed (herb and MVP included)");
    require(s.monsters.front().name == "紅菇" && s.monsters.front().plant && s.monsters.front().amount == 2,
            "sorted by level, the herb first");
    bool mvp = false;
    for (const auto& m : s.monsters) mvp = mvp || (m.name == "巴風特" && m.mvp && m.amount == 1);
    require(mvp, "Baphomet (type 301) is marked MVP");
    // Counted: 小巴風特 Lv57 x25, 赤蒼蠅 Lv63 x30, 黑蛇 Lv70 x10 (no herb, no MVP).
    require(s.min_level == 57 && s.max_level == 70, "level range without the herb and the MVP");
    require(s.counted == 65, "65 monsters counted");
    require(s.typical_level == 63, "weighted median: 55 of 65 at Lv63 or below");
    require(s.suggest_from == 53 && s.suggest_to == 68, "suggested 53-68");
    require(map_monsters::fit(s, 50) == -1 && map_monsters::fit(s, 60) == 0 && map_monsters::fit(s, 80) == 1,
            "fit: below, inside, above");
    require(map_monsters::fit(s, 0) == 0, "fit: unknown hero level");
}

void field(const WorldInfoDb& db) {
    const auto s = map_monsters::summarize(db, "pay_fild01");
    require(s.monsters.size() == 4, "Poring on two spawn lines is one entry, the nameless row is skipped");
    require(s.monsters.front().name == "波利" && s.monsters.front().amount == 40, "the amounts of both lines add up");
    // Counted: Lv1 x40, Lv6 x30, Lv8 x140: half of 210 is reached at Lv8.
    require(s.min_level == 1 && s.max_level == 8 && s.typical_level == 8, "the many Willows set the typical level");
    require(s.suggest_from == 1 && s.suggest_to == 13, "clamped at level 1");
}

void empty_and_suggest(const WorldInfoDb& db) {
    const auto s = map_monsters::summarize(db, "prontera");
    require(s.monsters.empty() && !s.has_levels() && s.suggest_from == 0, "a town has nothing");
    require(map_monsters::suggest(0).from == 0, "no level, no range");
    const auto top = map_monsters::suggest(272);
    require(top.from == 262 && top.to == 275, "clamped at the top");
    require(map_monsters::is_plant(1078) && map_monsters::is_plant(1085) && !map_monsters::is_plant(1002),
            "herbs and mushrooms 1078..1085");
}

// The server's own spawn lines go before Navi_Mob, whose names stay.
void served(const WorldInfoDb& db) {
    std::istringstream in("mob\t1002\t1\t0\tPoring\nmob\t1010\t8\t0\tWillow\nmob\t2398\t1\t0\tLittle Poring\n"
                          "spawn\tpay_fild01\t1002\t30\t5000\t0\nspawn\tpay_fild01\t2398\t4\t60000\t0\n");
    MobDropDb drops;
    drops.read(in);
    const auto s = map_monsters::summarize(db, "pay_fild01", &drops);
    require(s.served && s.monsters.size() == 2, "only what the server puts there");
    for (const auto& m : s.monsters) {
        require(m.mob_class == 1002 ? m.name == "波利" && m.amount == 30 && m.respawn_ms == 5000 : m.name == "Little Poring", "names and numbers");
    }
    const auto other = map_monsters::summarize(db, "abbey01", &drops);
    require(!other.served && other.monsters.size() == 1 && other.monsters[0].respawn_ms == -1, "a map without a line keeps Navi_Mob's");
}

} // namespace

int main() {
    const auto db = load();
    fields(db);
    maze(db);
    field(db);
    empty_and_suggest(db);
    served(db);
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return EXIT_FAILURE;
    }
    std::cout << "map_monsters_test: all passed\n";
    return EXIT_SUCCESS;
}
