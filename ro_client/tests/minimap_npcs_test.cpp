// minimap-markers (docs/3-features/33-ui/335-minimap-markers.md): the map-wide NPC
// and warp list from the server's NPC scripts (map_npcs.tsv,
// tools/datagen/build_map_npcs.py), its names through twro_text.tsv, the
// Navi_Link fallback for warps without a destination, the Convex Mirror boss
// name, and the Towninfo.lub town icons (world_info.tsv "town" rows).
#include "ui/minimap_npcs.hpp"

#include "locale/map_titles.hpp"
#include "locale/twro_text.hpp"
#include "windows/world_info_db.hpp"

#include <filesystem>
#include <fstream>
#include <iostream>
#include <string>

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

using minimap_marks::Kind;

WorldInfoDb world_db() {
    const auto file = std::filesystem::temp_directory_path() / "ro_minimap_npcs_test_world_info.tsv";
    {
        std::ofstream out(file, std::ios::binary);
        out << "map\tprt_fild08\t普隆德拉 野外\t0\t400\t400\n"
               "map\tprt_in\t普隆德拉 室內\t0\t300\t300\n"
               "link\tprontera\t1\t200\t45\tlabel\tdisplay\t41\t42\tprt_church\t10\t10\n"
               "town\tprontera\t6\t146\t89\t便利服務\n"
               "town\tprontera\t0\t134\t221\t工具店\n"
               "town\tprontera\t7\t76\t93\t造型店\n"
               "town\tgeffen\t4\t1\t2\t解說員\n";
    }
    WorldInfoDb db;
    db.load(file);
    std::filesystem::remove(file);
    return db;
}

MapNpcs list() {
    MapNpcs npcs;
    npcs.add_row("npc\tprontera\t146\t89\t112\tKafra Employee#prt1");
    npcs.add_row("npc\tprontera\t150\t186\t113\tInput Tester");
    npcs.add_row("npc\tprontera\t10\t10\t113\t#nameless");
    npcs.add_row("warp\tprontera\t156\t22\tprt_fild08\t170\t375\tprt001");
    npcs.add_row("warp\tprontera\t40\t40\t\t0\t0\tdoor#d");
    npcs.add_row("warp\tprontera\t90\t90\t\t0\t0\tdoor#e");
    npcs.add_row("npc\tgeffen\t1\t1\t113\tGuide");
    npcs.add_row("boss\tprt_maze03\t1039\tBaphomet");
    npcs.add_row("boss\tpay_dun04\t1150\tMoonlight Flower");
    npcs.add_row("boss\tgef_fild10\t1087\tOrc Hero");
    npcs.add_row("boss\tgef_fild10\t1190\tOrc Lord");
    npcs.add_row("junk line");
    return npcs;
}

void loading() {
    const auto npcs = list();
    require(npcs.size() == 11, "npc, warp and boss rows read, junk skipped");
    require(!npcs.empty(), "a list with rows is not empty");
    require(MapNpcs{}.empty(), "an empty list is empty (the client then keeps twRO's Navi_Npc)");
    const auto file = std::filesystem::temp_directory_path() / "ro_minimap_npcs_test_map_npcs.tsv";
    {
        std::ofstream out(file, std::ios::binary);
        out << "npc\tprontera\t1\t2\t113\tA\r\nwarp\tprontera\t3\t4\tprt_in\t5\t6\tw\n";
    }
    MapNpcs loaded;
    require(loaded.load(file) == 2, "load counts the rows (CRLF too)");
    std::filesystem::remove(file);
    require(MapNpcs{}.load("no/such/map_npcs.tsv") == 0, "a missing file is no error");
    require(loaded.map("prontera")->warps[0].rx == 2, "a table without the reach of its warps: a usual one");
    require(loaded.add_row("warp\tprontera\t9\t9\tprt_in\t5\t6\tw\t10\t1"), "a row with it");
    require(loaded.map("prontera")->warps[1].rx == 10 && loaded.map("prontera")->warps[1].ry == 1, "the reach of a warp");
}

void spots() {
    const auto db = world_db();
    TwroText twro;
    twro.add_row("npc\tprontera\t146\t89\tKafra Employee\t卡普拉 職員");
    const auto npcs = list();
    const auto got = minimap_npcs::list_spots(npcs, db, &twro, "prontera.gat");
    const auto find = [&](std::uint32_t x, std::uint32_t y) -> const minimap_marks::Spot* {
        for (const auto& s : got) {
            if (s.x == x && s.y == y) return &s;
        }
        return nullptr;
    };
    require(got.size() == 6, "prontera has 3 NPCs and 3 warps in the list");
    const auto* kafra = find(146, 89);
    require(kafra && kafra->kind == Kind::navi_npc && kafra->name == "卡普拉 職員",
            "an NPC gets twro_text.tsv's name for its map, cell and name");
    const auto* tester = find(150, 186);
    require(tester && tester->name == "Input Tester", "no Chinese name: the English name stays");
    const auto* nameless = find(10, 10);
    require(nameless && nameless->name.empty(), "a name that starts with '#' shows nothing (no tooltip)");
    const auto* warp = find(156, 22);
    require(warp && warp->kind == Kind::warp && warp->name == "→ 普隆德拉 野外", "a warp is named after where it leads");
    const auto* door = find(40, 40);
    require(door && door->name == "→ " + std::string(map_titles::unknown()),
            "a warp without a destination (a map no table names) takes the Navi_Link portal within 2 cells (twRO fallback)");
    const auto* other = find(90, 90);
    require(other && other->name == "傳送點", "a warp with neither is just a warp");
    require(minimap_npcs::list_spots(npcs, db, nullptr, "prontera")[0].name == "Kafra Employee",
            "without twro_text.tsv the name before '#' shows");
    require(minimap_npcs::list_spots(npcs, db, &twro, "izlude").empty(), "a map without rows has no spots");
}

void boss() {
    const auto npcs = list();
    TwroText twro;
    twro.add_row("mob\t1039\t巴風特");
    twro.add_row("mob\t1087\t獸人英雄");
    using minimap_npcs::boss_display;
    require(boss_display(npcs, &twro, "prt_maze03.gat", "Baphomet") == "巴風特",
            "the boss_monster of the map by its mob_db name, then twRO's mob name for the class");
    require(boss_display(npcs, &twro, "prt_maze03", "BAPHOMET") == "巴風特", "the name compares without case");
    require(boss_display(npcs, &twro, "prt_maze03", "Something Else") == "巴風特",
            "one boss on the map: that one, whatever the name");
    require(boss_display(npcs, &twro, "gef_fild10", "Orc Hero") == "獸人英雄", "two bosses: the one with the name");
    require(boss_display(npcs, &twro, "gef_fild10", "Orc Lord") == "Orc Lord",
            "no twRO name for the class: the name as sent");
    require(boss_display(npcs, &twro, "gef_fild10", "Nobody") == "Nobody", "two bosses, no name match: as sent");
    require(boss_display(npcs, &twro, "prontera", "Baphomet") == "Baphomet", "no boss row on the map: as sent");
    require(boss_display(npcs, nullptr, "prt_maze03", "Baphomet") == "Baphomet", "no twro_text.tsv: as sent");
    require(boss_display(npcs, &twro, "pay_dun04", "Moonlight Flower") == "Moonlight Flower",
            "a class twRO lacks keeps the sent name");
}

void towns() {
    const auto db = world_db();
    require(db.towns.size() == 4, "world_info.tsv town rows read");
    const auto icons = minimap_npcs::town_icons(db, "prontera.gat");
    require(icons.size() == 3, "prontera has 3 town icons");
    require(icons[0].type == 6 && icons[0].x == 146 && icons[0].y == 89 && icons[0].name == "便利服務",
            "type, cell and name from Towninfo.lub");
    using minimap_npcs::town_icon_file;
    // roBrowserLegacy MiniMapCommon.js init: store, weaponshop, armorshops,
    // smithy, guide, inn, kafra for types 0..6.
    require(std::string(town_icon_file(0)) == "store" && std::string(town_icon_file(1)) == "weaponshop" &&
                std::string(town_icon_file(2)) == "armorshops" && std::string(town_icon_file(3)) == "smithy" &&
                std::string(town_icon_file(4)) == "guide" && std::string(town_icon_file(5)) == "inn" &&
                std::string(town_icon_file(6)) == "kafra",
            "types 0..6 as MiniMapCommon.js");
    require(std::string(town_icon_file(7)) == "style", "type 7 (造型店) is style.bmp");
    require(town_icon_file(8) == nullptr && town_icon_file(-1) == nullptr, "unknown types have no icon");
}

} // namespace

int main() {
    loading();
    spots();
    boss();
    towns();
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return 1;
    }
    std::cout << "minimap_npcs: all passed\n";
    return 0;
}
