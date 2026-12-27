// minimap-markers (docs/3-features/33-ui/335-minimap-markers.md): which units the
// minimap marks (MVP, mini-boss, NPC, warp), the Navi_Npc / Navi_Link spots
// of a map, how they merge with the units in sight, and which mark is under
// the mouse.
#include "ui/minimap_marks.hpp"
#include "ui/room_sign.hpp"

#include <cstdlib>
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

ro::protocol::UnitEntry unit(std::uint8_t kind, std::uint16_t job, std::uint8_t boss = 0, std::uint32_t option = 0) {
    ro::protocol::UnitEntry u;
    u.kind = kind;
    u.look.job = job;
    u.is_boss = boss;
    u.option = option;
    return u;
}

void classify() {
    using minimap_marks::classify;
    // rathena e_mob_bosstype: 0 none, 1 mini-boss (Class: Boss), 2 MVP.
    require(!classify(unit(5, 1002, 0)), "an ordinary monster has no mark");
    require(classify(unit(5, 1086, 2)) == Kind::mvp, "isBoss 2 is an MVP (Golden Thief Bug)");
    require(classify(unit(5, 1120, 1)) == Kind::mini_boss, "isBoss 1 is a mini-boss (Ghostring)");
    require(!classify(unit(5, 1086, 2, 0x2)), "a hidden MVP has no mark");
    require(classify(unit(6, 86)) == Kind::npc, "an NPC");
    require(classify(unit(0xC, 1002)) == Kind::npc, "an NPC with a monster sprite (npc2)");
    require(classify(unit(6, 45)) == Kind::warp, "the warp portal (job 45)");
    require(!classify(unit(6, 111)), "JT_HIDDEN_NPC draws nothing");
    require(!classify(unit(6, 139)), "JT_HIDDEN_WARP_NPC draws nothing");
    require(!classify(unit(6, 32767)), "JT_INVISIBLE draws nothing");
    require(!classify(unit(6, 2337)), "2337 draws nothing (invisible_units.hpp, ActorResourcePaths.js)");
    require(!classify(unit(6, 86, 0, 0x40)), "an invisible NPC (option 0x40) has no mark");
    require(!classify(unit(0, 1)), "players have no mark here (party and guild marks come from their packets)");
    require(!classify(unit(6, 86, 2)) || classify(unit(6, 86, 2)) == Kind::npc, "isBoss only counts for monsters");
}

void looks() {
    const auto mvp = minimap_marks::look(Kind::mvp), mini = minimap_marks::look(Kind::mini_boss),
               npc = minimap_marks::look(Kind::npc), navi = minimap_marks::look(Kind::navi_npc),
               info = minimap_marks::look(Kind::boss_info);
    require(!(mvp.colour == mini.colour) && !(mvp.colour == npc.colour) && !(mini.colour == npc.colour),
            "MVP, mini-boss and NPC differ in colour");
    require(mvp.size > mini.size && mini.size > npc.size, "MVP biggest, then mini-boss, then NPC");
    require(navi.size <= npc.size, "a navi NPC is no bigger than an NPC in sight");
    require(info.cross && minimap_marks::look(Kind::compass).cross, "server marks are crosses (MiniMapCommon.js)");
}

const char* rows =
    "map\tprt_fild06\t普隆德拉原野\t5001\t380\t340\n"
    "npc\tprontera\t15706\t101\t10242\t卡普拉傳送服務\t普隆德拉\t143\t87\n"
    "npc\tprontera\t10049\t101\t105\t訓練教官\tprontera_in\t246\t62\n"
    "npc\tizlude\t1\t101\t105\t別張地圖\tx\t10\t10\n"
    "link\tprontera\t17664\t200\t99999\tprt-East Field\t\t289\t203\tprt_fild06\t27\t193\n"
    "link\tprontera\t15842\t201\t729\t伊甸園傳送師\t1\t124\t76\tmoc_para01\t31\t14\n";

void navi() {
    const auto file = std::filesystem::temp_directory_path() / "ro_minimap_marks_test.tsv";
    {
        std::ofstream out(file, std::ios::binary);
        out << rows;
    }
    WorldInfoDb db;
    require(db.load(file) > 0, "the rows load");
    std::filesystem::remove(file);

    auto spots = minimap_marks::navi_spots(db, "prontera");
    require(spots.size() == 3, "two NPCs and one portal on prontera (the 201 service link is an NPC row too)");
    bool kafra = false, portal = false;
    for (const auto& s : spots) {
        kafra = kafra || (s.kind == Kind::navi_npc && s.name == "卡普拉傳送服務" && s.x == 143 && s.y == 87);
        portal = portal || (s.kind == Kind::warp && s.x == 289 && s.y == 203 && s.name.find("普隆德拉原野") != std::string::npos);
    }
    require(kafra, "the Kafra row with its name and cell");
    require(portal, "the portal is named after the map it leads to");
    require(minimap_marks::navi_spots(db, "prontera.gat").size() == 3, "a map name with .gat");

    // The Kafra is in sight one cell off: the server's unit wins.
    std::vector<minimap_marks::Spot> seen{{144, 88, Kind::npc, "Kafra"}, {289, 203, Kind::mvp, "boss"}};
    minimap_marks::drop_seen(spots, seen);
    require(spots.size() == 2, "the navi Kafra goes, the portal stays (an MVP is not a warp)");
    require(seen[0].name == "Kafra", "an NPC in sight keeps the server's name");
    std::vector<minimap_marks::Spot> warp{{291, 201, Kind::warp, "prtwarp01"}};
    minimap_marks::drop_seen(spots, warp);
    require(spots.size() == 1, "a portal in sight 2 cells off replaces the navi one");
    require(warp[0].name.find("普隆德拉原野") != std::string::npos, "and takes its destination name");
}

const char* maze_rows =
    "mob\tprt_maze03\t24804\t300\t1639501\t小巴風特 \tBAPHOMET_\t57\t1769478\n"
    "mob\tprt_maze03\t24805\t301\t66575\t巴風特 \tBAPHOMET\t81\t4391430\n"
    "mob\tgef_dun02\t1\t301\t66622\t黃金蟲 \tGOLDEN_BUG\t65\t1\n"
    "mob\tgef_dun02\t2\t301\t66623\t別的 MVP \tOTHER_MVP\t65\t1\n";

void bosses() {
    const auto file = std::filesystem::temp_directory_path() / "ro_minimap_marks_boss_test.tsv";
    {
        std::ofstream out(file, std::ios::binary);
        out << maze_rows;
    }
    WorldInfoDb db;
    require(db.load(file) > 0, "the boss rows load");
    std::filesystem::remove(file);
    require(minimap_marks::boss_name(db, "prt_maze03", "Baphomet") == "巴風特", "the map's MVP row by sprite name");
    require(minimap_marks::boss_name(db, "prt_maze03.gat", "Something") == "巴風特", "the only MVP of the map");
    require(minimap_marks::boss_name(db, "gef_dun02", "Golden Thief Bug") == "Golden Thief Bug",
            "two MVPs and no sprite match: the name as sent");
    require(minimap_marks::boss_name(db, "gef_dun02", "golden bug") == "黃金蟲", "sprite match ignores case and spaces");
    require(minimap_marks::boss_name(db, "prontera", "Baphomet") == "Baphomet", "a map without MVP rows");
}

void placing() {
    // A 400 x 200 map in a 160 px square: 0.4 px a cell, 40 px padding top and bottom.
    const auto [x0, y0] = minimap_marks::place(0, 199, 400, 200, 160);
    require(x0 == 1 && y0 == 41, "north-west cell");
    const auto [x1, y1] = minimap_marks::place(399, 0, 400, 200, 160);
    require(x1 == 160 && y1 == 120, "south-east cell");
    const auto [x2, y2] = minimap_marks::place(5, 900, 400, 200, 160);
    require(y2 == 41, "a y past the map is clamped");
    (void)x2;
}

void hovering() {
    const std::vector<std::pair<int, int>> places{{50, 50}, {52, 50}, {100, 100}};
    const std::vector<int> sizes{3, 3, 6};
    require(minimap_marks::hit(places, sizes, 51, 50) == 1u, "overlapping marks: the last drawn wins");
    require(minimap_marks::hit(places, sizes, 47, 50) == 0u, "a 3 px dot is pointed at within 3 px");
    require(!minimap_marks::hit(places, sizes, 45, 50), "nothing 5 px away");
    require(minimap_marks::hit(places, sizes, 103, 103) == 2u, "a 6 px mark within its half size");
    require(!minimap_marks::hit(places, sizes, 120, 120), "empty space");
    require(!minimap_marks::hit({}, {}, 1, 1), "no marks");
}

void hidden_owner_room_sign() {
    // knight.txt: the arena waiting room hangs on an NPC under hideonnpc.
    require(room_sign::shown_while_hidden(std::uint8_t{2}), "an NPC waiting room shows over a hidden NPC");
    require(room_sign::shown_while_hidden(std::uint8_t{3}), "an NPC sign that cannot be clicked too");
    require(!room_sign::shown_while_hidden(std::uint8_t{1}), "a hidden player's room stays hidden");
    require(!room_sign::shown_while_hidden(std::uint8_t{0}), "a locked one too");
}

} // namespace

int main() {
    hidden_owner_room_sign();
    classify();
    looks();
    navi();
    bosses();
    placing();
    hovering();
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return EXIT_FAILURE;
    }
    std::cout << "minimap marks ok\n";
    return EXIT_SUCCESS;
}
