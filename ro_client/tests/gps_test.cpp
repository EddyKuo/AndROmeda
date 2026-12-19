// gps: the GPS step machine (windows/gps.hpp, docs/3-features/35-movement/351-gps.md)
// on a made-up Navi table: a Kafra teleport, a portal, the Kafra menus,
// the "not enough zeny" page, cancelling and a Kafra that is not there.
#include "windows/gps.hpp"

#include <algorithm>
#include <cstdlib>
#include <iostream>
#include <set>
#include <string>
#include <vector>

namespace {

int failures = 0;
void require(bool ok, const std::string& what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

// A flat GAT file of walkable cells (as mouse_walk_test.cpp); wall_x >= 0
// adds a column of blocked cells (type 1) there.
ro::GatMap flat(unsigned width, unsigned height, int wall_x = -1) {
    std::vector<std::byte> out;
    const auto bytes = [&](const void* p, std::size_t n) {
        const auto* b = static_cast<const std::byte*>(p);
        out.insert(out.end(), b, b + n);
    };
    const char magic[] = {'G', 'R', 'A', 'T', 1, 2};
    bytes(magic, sizeof magic);
    bytes(&width, 4);
    bytes(&height, 4);
    for (unsigned tile = 0; tile < width * height; ++tile) {
        for (int corner = 0; corner < 4; ++corner) {
            const float value = 0;
            bytes(&value, 4);
        }
        const unsigned type = int(tile % width) == wall_x ? 1 : 0;
        bytes(&type, 4);
    }
    return ro::GatMap(out);
}

void link(WorldInfoDb& db, std::uint32_t id, const std::string& map, int type, const std::string& label, int x, int y,
          const std::string& to, int tx, int ty) {
    WorldInfoDb::Link l;
    l.id = id, l.map = map, l.type = type, l.label = label, l.x = x, l.y = y, l.to_map = to, l.to_x = tx, l.to_y = ty;
    db.links_by_map.emplace(map, db.links.size());
    db.links.push_back(l);
}

// prontera --Kafra (20,20)--> izlude (10,10) --portal (30,10)--> izlu_fild (5,5);
// walking: prontera (39,5) -> a -> b -> izlu_fild: one hop longer.
// A second Kafra link at (35,35) also goes to izlude; a guide (type 201)
// and a Kafra link to a map no Kafra menu names are never used.
WorldInfoDb make_db() {
    WorldInfoDb db;
    db.maps["izlude"] = {"依斯魯得島", 0, 40, 40};
    db.maps["izlu_fild"] = {"依斯魯得島郊外", 0, 40, 40};
    link(db, 1, "prontera", 204, "卡普拉 職員", 20, 20, "izlude", 10, 10);
    link(db, 2, "prontera", 200, "", 39, 5, "a", 1, 1);
    link(db, 3, "a", 200, "", 2, 2, "b", 1, 1);
    link(db, 4, "b", 200, "", 2, 2, "izlu_fild", 5, 5);
    link(db, 5, "izlude", 200, "", 30, 10, "izlu_fild", 5, 5);
    link(db, 6, "prontera", 201, "解說員", 6, 6, "izlu_fild", 5, 5);
    link(db, 7, "prontera", 204, "卡普拉 職員", 7, 7, "prt_mk", 5, 5);
    link(db, 8, "prontera", 204, "卡普拉 職員", 35, 35, "izlude", 10, 10);
    return db;
}

struct Rig {
    WorldInfoDb db = make_db();
    ro::GatMap gat = flat(40, 40);
    Navigator navi;
    Gps gps;
    Gps::View view;
    double now = 1000;
    std::vector<Gps::Command> step(double ms = 50) {
        now += ms;
        view.now_ms = now;
        view.gat = &gat;
        return gps.tick(navi, db, view);
    }
    void dialog(Gps::Dialog::Kind kind, std::vector<std::string> options = {}, std::string message = {}) {
        Gps::Dialog d;
        d.kind = kind, d.npc = 77, d.options = options, d.shown = options, d.message = message;
        gps.on_dialog(d);
    }
    // Ticks until a command of that kind comes (at most n ticks).
    std::optional<Gps::Command> until(Gps::Command::Kind kind, int n = 40) {
        for (int i = 0; i < n; ++i) {
            for (const auto& c : step()) {
                if (c.kind == kind) return c;
            }
        }
        return std::nullopt;
    }
    bool said(const std::string& part) const {
        for (const auto& m : gps.messages) {
            if (m.find(part) != std::string::npos) return true;
        }
        return false;
    }
};

using K = Gps::Command::Kind;
using D = Gps::Dialog::Kind;

const std::vector<std::string> kafra_menu{"Save", "Use Storage", "Use Teleport Service", "Rent a Pushcart",
                                          "Check Other Information", "Cancel"};
const std::vector<std::string> prontera_menu{"Izlude -> 600 z", "Geffen -> 1200 z", "Payon -> 1200 z", "Cancel"};

// Walks up to the Kafra and gets through both menus.
void to_destination(Rig& r) {
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    require(r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "navigation target");
    require(r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now), "gps starts");
    require(r.navi.steps().size() == 3 && r.navi.steps()[0].type == 204 && r.navi.steps()[0].x == 20,
            "the route takes the nearer Kafra teleport (2 hops, not 3 walking)");
    const auto walk = r.until(K::walk);
    require(walk && walk->cell.x <= 5 + 14 && walk->cell.y <= 5 + 14, "walks a piece of at most 14 cells");
    require(r.gps.phase() == Gps::Phase::kafra_walk && r.gps.status() == "GPS：走向卡普拉職員", "status: to the Kafra");
    r.view.cell = {17, 18};
    r.view.npcs = {{77, "卡普拉職員 Kafra Employee", 20, 20}, {78, "Guard", 18, 18}};
    const auto talk = r.until(K::talk);
    require(talk && talk->npc == 77, "talks to the Kafra when 4 cells away");
    r.view.dialog_open = true, r.view.dialog_npc = 77;
    r.dialog(D::say, {}, "[Kafra Employee]");
    r.dialog(D::next);
    require(r.until(K::next).has_value(), "next on the welcome page");
    r.dialog(D::menu, kafra_menu);
    const auto first = r.until(K::choose);
    require(first && first->choice == 3, "chooses Use Teleport Service (3rd)");
    r.dialog(D::say, {}, "Please choose your destination.");
    r.dialog(D::next);
    require(r.until(K::next).has_value(), "next before the destinations");
    r.dialog(D::menu, prontera_menu);
    const auto second = r.until(K::choose);
    require(second && second->choice == 1, "chooses Izlude by its menu name, not by index");
    require(r.gps.phase() == Gps::Phase::warping, "waits for the warp");
}

void kafra_route() {
    Rig r;
    to_destination(r);
    // The server warps (F_KafTele: warp "izlude", 128, 98; end): no close.
    r.view.map = "izlude.gat";
    r.view.cell = {10, 10};
    r.view.npcs.clear();
    const auto cmds = r.step();
    bool hid = false;
    for (const auto& c : cmds) hid = hid || c.kind == K::hide_window;
    require(hid, "the Kafra's window goes after the warp");
    r.view.dialog_open = false;
    const auto walk = r.until(K::walk);
    require(walk && walk->cell.x > 10, "walks towards the portal");
    require(r.gps.status().find("出口") != std::string::npos, "status: to the exit");
    r.view.map = "izlu_fild";
    r.view.cell = {5, 5};
    r.until(K::walk);
    r.view.cell = {7, 7};
    r.step();
    require(!r.gps.active() && r.said("已抵達"), "arrives and stops with a message");
    require(!r.navi.allow, "the GPS filter is taken off the navigator");
}

void not_enough_zeny() {
    Rig r;
    to_destination(r);
    r.dialog(D::say, {}, "[Kafra Employee]");
    r.dialog(D::say, {}, "I'm sorry, but you don't have");
    r.dialog(D::say, {}, "enough zeny for the Teleport");
    r.dialog(D::close);
    const auto close = r.until(K::close);
    require(close && close->npc == 77, "answers ZC_CLOSE_DIALOG with a close");
    require(!r.gps.active() && r.said("Zeny 不夠"), "stops: not enough zeny");
}

void player_cancels() {
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", -1, -1, false, "x");
    r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now);
    r.until(K::walk);
    r.gps.player_moved(r.navi);
    require(!r.gps.active() && r.said("自己移動"), "a ground click stops GPS");
    require(r.navi.active(), "the route stays");
}

void other_dialog_and_death() {
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", -1, -1, false, "x");
    r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now);
    r.view.dialog_open = true, r.view.dialog_npc = 5;
    r.step();
    require(!r.gps.active() && r.said("其他對話"), "a dialog GPS did not open stops it");
    Rig d;
    d.view.map = "prontera";
    d.view.cell = {5, 5};
    d.navi.start(d.db, "prontera", {5, 5}, "izlu_fild", -1, -1, false, "x");
    d.gps.start(d.navi, d.db, "prontera", {5, 5}, d.now);
    d.view.dead = true;
    d.step();
    require(!d.gps.active() && d.said("倒下"), "death stops GPS");
}

void missing_kafra() {
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {19, 19}; // at the first Kafra link, nobody there
    r.navi.start(r.db, "prontera", {19, 19}, "izlu_fild", -1, -1, false, "x");
    r.gps.start(r.navi, r.db, "prontera", {19, 19}, r.now);
    require(r.navi.steps()[0].x == 20, "first the nearer Kafra");
    for (int i = 0; i < 60; ++i) r.step();
    require(r.gps.skipped_links().contains(1), "the empty Kafra link is skipped");
    require(r.gps.active() && r.navi.steps()[0].x == 35, "plans again with the other Kafra");
}

// prt_maze01-like: a wall at x 20 splits "maze" into two rooms. The exit to
// "out" is in the east room; a portal back into "maze" at (10,30) leads there
// (to 25,5), another one at (2,2) only goes round the west room.
void maze_portals() {
    Rig r;
    r.db = WorldInfoDb{};
    link(r.db, 1, "maze", 200, "", 30, 30, "out", 10, 10);
    link(r.db, 2, "maze", 200, "", 10, 30, "maze", 25, 5);
    link(r.db, 3, "maze", 200, "", 2, 2, "maze", 15, 15);
    r.gat = flat(40, 40, 20);
    r.view.map = "maze";
    r.view.cell = {5, 5};
    require(r.navi.start(r.db, "maze", {5, 5}, "out", 12, 12, false, "out"), "maze: navigation target");
    require(r.navi.steps().size() == 2, "maze: one map change (the same-map portals are not hops)");
    require(r.gps.start(r.navi, r.db, "maze", {5, 5}, r.now), "maze: gps starts");
    auto walk = r.until(K::walk);
    require(walk && walk->cell.x < 20 && walk->cell.y > 5, "maze: walks to the room's portal, not into the wall");
    require(r.navi.walk(r.gat, {5, 5}, r.db).back() == ro::GridPoint{10, 30}, "maze: the walk ends on the right portal");
    // The warp: same map, the hero jumps to the east room.
    r.view.cell = {25, 5};
    r.view.walking = false;
    walk = r.until(K::walk);
    require(walk && walk->cell.x > 20 && walk->cell.y > 5, "maze: after the warp, walks to the exit");
    require(r.gps.active(), "maze: still running after the warp");
    r.view.map = "out";
    r.view.cell = {12, 12};
    r.step();
    require(!r.gps.active() && r.said("已抵達"), "maze: arrives");
    // No portal chain at all: the GPS still gives up.
    Rig s;
    s.db = WorldInfoDb{};
    link(s.db, 1, "maze", 200, "", 30, 30, "out", 10, 10);
    s.gat = flat(40, 40, 20);
    s.view.map = "maze";
    s.view.cell = {5, 5};
    s.navi.start(s.db, "maze", {5, 5}, "out", 12, 12, false, "out");
    s.gps.start(s.navi, s.db, "maze", {5, 5}, s.now);
    for (int i = 0; i < 100 && s.gps.active(); ++i) s.step(50);
    require(!s.gps.active() && s.said("走不到"), "maze: no portal chain stops with a reason");
}

// The server ignores a walk its own map does not allow (its cells differ
// from the client's .gat; rathena unit_walktoxy OFFICIAL_WALKPATH sends
// nothing back): the hero stays put, so GPS asks for 14, 7, 3, 1 cells,
// then steps to the side, without stopping or resending the refused cell.
void refused_walk() {
    Rig r;
    r.view.map = "izlude";
    r.view.cell = {5, 10};
    require(r.navi.start(r.db, "izlude", {5, 10}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "refused: target");
    require(r.gps.start(r.navi, r.db, "izlude", {5, 10}, r.now), "refused: gps starts");
    std::vector<ro::GridPoint> sent;
    for (int i = 0; i < 120 && sent.size() < 6; ++i) { // 6 s, the hero never moves
        for (const auto& c : r.step()) {
            if (c.kind == K::walk) sent.push_back(c.cell);
        }
    }
    const auto dist = [](ro::GridPoint c) { return std::max(std::abs(int(c.x) - 5), std::abs(int(c.y) - 10)); };
    require(sent.size() >= 5, "refused: keeps trying (" + std::to_string(sent.size()) + " requests)");
    if (sent.size() >= 5) {
        require(dist(sent[0]) == 14 && dist(sent[1]) == 7 && dist(sent[2]) == 3 && dist(sent[3]) == 1,
                "refused: pieces of 14, 7, 3, 1 cells");
        require(sent[4] != sent[3] && dist(sent[4]) <= 2, "refused: then a side step");
    }
    require(r.gps.active(), "refused: still running after 6 s in place");
    // The side step is answered: the hero moves and GPS walks on.
    r.view.cell = sent.back();
    const auto next = r.until(K::walk);
    require(next.has_value() && r.gps.active(), "refused: walks on once the hero moves");
}

// The portal cell is blocked in the client's .gat (a wall at x 30), so the
// route ends one cell short of it; the server's map may let the hero in.
// GPS asks for the portal cell and the cells round it instead of standing
// there until "stuck".
void blocked_portal() {
    Rig r;
    r.gat = flat(40, 40, 30);
    r.view.map = "izlude";
    r.view.cell = {29, 10};
    require(r.navi.start(r.db, "izlude", {29, 10}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "portal: target");
    require(r.gps.start(r.navi, r.db, "izlude", {29, 10}, r.now), "portal: gps starts");
    std::vector<ro::GridPoint> sent;
    for (int i = 0; i < 80 && sent.size() < 3; ++i) {
        for (const auto& c : r.step()) {
            if (c.kind == K::walk) sent.push_back(c.cell);
        }
    }
    require(sent.size() >= 3 && sent[0] == ro::GridPoint{30, 10} && sent[1] != sent[0] && sent[2] != sent[1],
            "portal: asks for the portal cell, then the cells round it");
    require(r.gps.active(), "portal: still running");

    // The server lets the hero onto a side cell that is not the warp; GPS
    // walks back next to the portal and goes on down its list instead of
    // starting it again (it used to bounce between two cells for minutes).
    Rig b;
    b.gat = flat(40, 40, 30);
    b.view.map = "izlude";
    b.view.cell = {29, 10};
    b.navi.start(b.db, "izlude", {29, 10}, "izlu_fild", 8, 8, false, "依斯魯得島郊外");
    b.gps.start(b.navi, b.db, "izlude", {29, 10}, b.now);
    std::set<std::pair<unsigned, unsigned>> asked;
    for (int i = 0; i < 400; ++i) {
        for (const auto& c : b.step()) {
            if (c.kind != K::walk) continue;
            asked.insert({c.cell.x, c.cell.y});
            if (int(c.cell.x) < 30) b.view.cell = c.cell; // walkable on this side: the server moves the hero
        }
    }
    int round_portal = 0;
    for (const auto& [x, y] : asked) round_portal += std::abs(int(x) - 30) <= 2 && std::abs(int(y) - 10) <= 2;
    require(round_portal >= 8, "portal: keeps trying new cells round it (" + std::to_string(round_portal) + ")");
    require(b.gps.active(), "portal: still running after 20 s of tries");
}

// The GPS button's four states (gps_press, 2026-12-11): find without a
// route, start with one, pause while running (the route stays, the next
// press resumes), and 取消 shown while there is a route or GPS waits.
void button_states() {
    require(gps_press(false, false, false) == GpsPress::find, "button: no route -> find");
    require(gps_press(false, false, true) == GpsPress::start, "button: route, GPS off -> start");
    require(gps_press(true, false, true) == GpsPress::pause, "button: GPS running -> pause");
    require(gps_press(false, true, false) == GpsPress::disarm, "button: waiting for a target -> stop waiting");
    require(!gps_cancel_shown(false, false) && gps_cancel_shown(true, false) && gps_cancel_shown(false, true),
            "取消 only while there is a route or GPS waits");
    // Pause, resume, cancel on a real route.
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", -1, -1, false, "x");
    const auto route = [&] { return r.navi.active() && !r.navi.arrived(); };
    require(gps_press(r.gps.active(), false, route()) == GpsPress::start, "route set: the button starts");
    r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now);
    r.until(K::walk);
    require(gps_press(r.gps.active(), false, route()) == GpsPress::pause, "running: the button pauses");
    r.gps.stop(r.navi, "paused");
    require(!r.gps.active() && route() && gps_cancel_shown(route(), false), "paused: the route and 取消 stay");
    require(gps_press(r.gps.active(), false, route()) == GpsPress::start, "paused: the button resumes");
    require(r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now) && r.until(K::walk), "resumes walking");
    r.gps.stop(r.navi, {}); // 取消 (stop_gps_and_route)
    r.navi.stop();
    require(!route() && !gps_cancel_shown(route(), false), "cancelled: no route, no 取消");
    require(gps_press(r.gps.active(), false, route()) == GpsPress::find, "cancelled: the button finds again");
}

void no_target() {
    Rig r;
    require(!r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now) && r.said("導航視窗"), "no target: asks for one");
}

void menus() {
    require(Gps::kafra_menu_name("izlude.gat") == "Izlude" && Gps::kafra_menu_name("yuno") == "Juno" &&
                Gps::kafra_menu_name("gef_fild10") == "Orc Dungeon" && Gps::kafra_menu_name("prt_fild08").empty(),
            "Kafra menu names (F_KafTele)");
    const std::vector<std::string> morocc{"Prontera -> 1200 z", "Payon -> 1200 z", "Alberta -> 1800 z",
                                          "Comodo -> 1800 z", "Comodo Pharos Beacon -> 1200 z", "Cancel"};
    require(Gps::destination_option(morocc, morocc, "comodo", "") == 3, "Comodo is not Comodo Pharos Beacon");
    require(Gps::destination_option(morocc, morocc, "cmd_fild07", "") == 4, "Comodo Pharos Beacon");
    require(Gps::destination_option(morocc, morocc, "geffen", "吉芬") == -1, "no such destination");
    const std::vector<std::string> raw{"x -> 1 z", "y -> 2 z"}, shown{"吉芬 -> 1200 z", "依斯魯得島 -> 600 z"};
    require(Gps::destination_option(raw, shown, "nowhere", "依斯魯得島") == 1, "the shown twRO name also matches");
    require(Gps::teleport_option(kafra_menu, kafra_menu) == 2, "teleport option (server text)");
    const std::vector<std::string> tw{"儲存記錄點", "使用倉庫", "使用傳送服務", "取消"};
    require(Gps::teleport_option({"a", "b", "c", "d"}, tw) == 2, "teleport option (twRO text)");
    require(Gps::is_kafra("Kafra Employee") && Gps::is_kafra("卡普拉職員") && !Gps::is_kafra("解說員"), "Kafra names");
    WorldInfoDb::Link guide;
    guide.type = 201, guide.label = "卡普拉 職員", guide.to_map = "izlude";
    require(!Gps::usable_link(guide), "only type 204 Kafra links");
}

} // namespace

int main() {
    menus();
    kafra_route();
    not_enough_zeny();
    player_cancels();
    other_dialog_and_death();
    missing_kafra();
    no_target();
    button_states();
    maze_portals();
    refused_walk();
    blocked_portal();
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return EXIT_FAILURE;
    }
    std::cout << "gps_test: all passed\n";
    return EXIT_SUCCESS;
}
