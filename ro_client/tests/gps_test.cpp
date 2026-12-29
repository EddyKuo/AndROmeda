// gps: the GPS step machine (windows/gps.hpp, docs/3-features/35-movement/351-gps.md)
// on a made-up Navi table: a Kafra teleport, a portal, the Kafra menus,
// the "not enough zeny" page, cancelling and a Kafra that is not there.
#include "windows/gps.hpp"
#include "windows/price_text.hpp"
#include "world/goal_gats.hpp"

#include <algorithm>
#include <cstdlib>
#include <filesystem>
#include <fstream>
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
std::vector<std::byte> flat_file(unsigned width, unsigned height, int wall_x = -1) {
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
    return out;
}
ro::GatMap flat(unsigned width, unsigned height, int wall_x = -1) { return ro::GatMap(flat_file(width, height, wall_x)); }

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
    // A plugin's trip knows the map's code only; "GPS：出發，目的地 izlu_fild" was in the chat.
    require(r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", 8, 8, false, "izlu_fild") &&
                r.navi.display() == r.db.map_name("izlu_fild") && r.navi.display() != "izlu_fild",
            "the destination has the map's title");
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

// agent: a trip with a limit on what its service NPCs may take (266 §15 navigate maxZeny).
void budgets() {
    require(price_in_text("Izlude -> 600 z") == 600 && price_in_text("Alberta Marina -> 500 Zeny.") == 500 &&
                price_in_text("would cost ^FF000010,000^000000 Zeny!") == 10000 &&
                price_in_text("Move to Eden Group.") == -1 && price_in_text("Zone 12") == -1 && price_in_text("Lv 5 zombie") == -1,
            "budget: prices as the scripts write them");
    // Nothing to spend: the walk through a and b, never the Kafra 20 cells away.
    Rig none;
    none.view.map = "prontera", none.view.cell = {5, 5};
    none.navi.start(none.db, "prontera", {5, 5}, "izlu_fild", 8, 8, false, "x");
    require(none.gps.start(none.navi, none.db, "prontera", {5, 5}, none.now, 0), "budget 0: a walked route");
    for (const auto& step : none.navi.steps()) require(step.type != 204, "budget 0: no paid link");
    none.gps.player_moved(none.navi);
    require(none.gps.end() == Gps::End::stopped, "budget 0: the end is known");

    // One map less is not worth the fare; two are, and so is the only way.
    const auto fare = [](const WorldInfoDb& db, const std::string& to, std::int64_t budget) {
        return Gps::fare(Navigator{}, db, "prontera", {5, 5}, to, 8, 8, budget);
    };
    auto far = make_db();
    require(fare(far, "izlu_fild", 2000) == 0, "fare: nothing to save one map");
    require(fare(far, "izlu_fild", 0) == 0, "fare: nothing without a budget");
    link(far, 90, "prontera", 204, "卡普拉 職員", 20, 20, "payon", 10, 10);
    require(fare(far, "payon", 2000) == 2000, "fare: the only way");
    link(far, 91, "izlu_fild", 200, "", 30, 10, "far_a", 5, 5);
    link(far, 92, "far_a", 200, "", 30, 10, "far_b", 5, 5);
    link(far, 93, "far_b", 200, "", 30, 10, "payon", 5, 5);
    require(fare(far, "payon", 2000) == 2000, "fare: several maps saved");

    Rig moved;
    moved.view.map = "prontera", moved.view.cell = {5, 5};
    moved.navi.start(moved.db, "prontera", {5, 5}, "izlu_fild", 8, 8, false, "x");
    require(moved.gps.start(moved.navi, moved.db, "prontera", {5, 5}, moved.now, 0) && moved.gps.ordered(), "ordered: by a program");
    moved.navi.start(moved.db, "prontera", {5, 5}, "prontera", 6, 6, true, "here");
    moved.step();
    require(!moved.gps.active() && moved.gps.end() == Gps::End::stopped,
            "ordered: another target ends the trip, not as arrived");

    const auto at_menu = [](Rig& r, std::int64_t budget) {
        r.view.map = "prontera", r.view.cell = {5, 5};
        r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", 8, 8, true, "x");
        r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now, budget);
        r.view.cell = {17, 18};
        r.view.npcs = {{77, "Kafra Employee", 20, 20}};
        require(r.until(K::talk).has_value(), "budget: talks to the Kafra");
        r.view.dialog_open = true, r.view.dialog_npc = 77;
        r.dialog(D::menu, prontera_menu);
    };
    Rig enough;
    at_menu(enough, 600);
    const auto choose = enough.until(K::choose);
    require(choose && choose->choice == 1, "budget 600: takes the 600 z teleport");

    Rig little;
    at_menu(little, 599);
    bool chose = false, cancelled = false;
    for (int i = 0; i < 40; ++i) {
        for (const auto& c : little.step()) {
            chose = chose || c.kind == K::choose;
            cancelled = cancelled || c.kind == K::cancel_menu;
        }
    }
    require(cancelled && !chose, "budget 599: leaves the menu without choosing");
    require(little.gps.skipped_links().contains(1), "budget 599: that Kafra is left out");

    // Seen live in Morocc: with 624 z it asked one Kafra after the other for each place, up and down the town.
    Rig town;
    link(town.db, 50, "prontera", 204, "卡普拉 職員", 40, 20, "izlude", 10, 10);
    link(town.db, 51, "prontera", 204, "卡普拉 職員", 60, 20, "izlude", 10, 10);
    at_menu(town, 599);
    require(town.until(K::cancel_menu).has_value() && town.gps.active(), "budget: goes on without her");
    for (const auto& step : town.navi.steps()) require(step.type != 204, "budget: the others of the town are not asked");
    town.gps.stop(town.navi, "");
    const auto again = [&](std::int64_t budget) {
        town.navi.start(town.db, "prontera", {5, 5}, "izlu_fild", 8, 8, true, "x");
        require(town.gps.start(town.navi, town.db, "prontera", {5, 5}, town.now, budget), "budget: another trip");
        return std::ranges::any_of(town.navi.steps(), [](const auto& step) { return step.type == 204; });
    };
    require(!again(599), "budget: nor on the next trip");
    require(again(600), "budget: until there is enough for the fare she named");

    // The Kafra is the only way: the trip ends for the price.
    Rig only;
    only.db = {};
    link(only.db, 1, "prontera", 204, "卡普拉 職員", 20, 20, "izlude", 10, 10);
    link(only.db, 5, "izlude", 200, "", 30, 10, "izlu_fild", 5, 5);
    at_menu(only, 100);
    require(only.until(K::cancel_menu).has_value() && !only.gps.active() && only.gps.end() == Gps::End::budget,
            "budget: ends for the price when nothing else goes there");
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

// The NPC in the way out says goodbye and warps after its window is closed; one that asks something is left to the player.
void talking_portal() {
    for (const bool asks : {false, true}) {
        Rig r;
        r.view.map = "prontera";
        r.view.cell = {5, 5};
        r.navi.start(r.db, "prontera", {5, 5}, "a", -1, -1, false, "a");
        r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now);
        r.step();
        r.view.cell = {38, 5};
        r.dialog(D::say, {}, "Off we go!");
        r.view.dialog_open = true, r.view.dialog_npc = 77;
        r.step();
        require(r.gps.active(), "portal: a window at the way out does not stop GPS");
        r.dialog(asks ? D::menu : D::close, {"Yes", "No"});
        const auto answer = r.until(K::close, 20);
        require(answer.has_value() != asks, "portal: closes the last page, answers no question");
        if (asks) {
            require(!r.gps.active() && r.gps.end() == Gps::End::dialog, "portal: a question stops GPS");
            continue;
        }
        r.view.dialog_open = false;
        r.view.map = "a", r.view.cell = {1, 1};
        r.step();
        require(!r.gps.active() && r.gps.end() == Gps::End::arrived, "portal: arrives on the other side");
    }
}

// The Eden Teleport Officer names no price, for he takes none: used with whatever there is to spend.
void free_officer() {
    for (const std::int64_t budget : {0, 500}) {
        Rig r;
        r.db.maps["moc_para01"] = {"夢羅克伊甸園內部", 0, 40, 40};
        link(r.db, 9, "prontera", 201, "伊甸園傳送師", 20, 20, "moc_para01", 31, 14);
        r.view.map = "prontera", r.view.cell = {17, 18};
        r.view.npcs = {{77, "伊甸園傳送師 Eden Teleport Officer#1", 20, 20}};
        r.navi.start(r.db, "prontera", {17, 18}, "moc_para01", -1, -1, true, "x");
        require(r.gps.start(r.navi, r.db, "prontera", {17, 18}, r.now, budget), "officer: a way without a fare");
        require(r.until(K::talk).has_value(), "officer: talks to him");
        r.view.dialog_open = true, r.view.dialog_npc = 77;
        r.dialog(D::menu, {"Move to Eden Group.", "Don't want to talk anymore."});
        const auto choose = r.until(K::choose);
        require(choose && choose->choice == 1, "officer: goes along, though he names no price");
    }
}

// A door that only the client's data knows (morocc 204,287, eden_in): left out after a round of the cells about it.
void door_that_is_not_there() {
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    link(r.db, 9, "prontera", 200, "", 12, 5, "izlu_fild", 5, 5);
    r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", -1, -1, false, "x");
    r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now);
    require(r.navi.steps()[0].x == 12, "dead door: at first it is the way");
    for (int i = 0; i < 2000 && r.gps.active() && !r.gps.skipped_links().contains(9); ++i) {
        for (const auto& c : r.step()) {
            if (c.kind == K::walk) r.view.cell = c.cell; // he gets to every cell, and nothing happens
        }
    }
    require(r.gps.skipped_links().contains(9), "dead door: left out");
    require(r.gps.active() && r.navi.steps()[0].x == 20, "dead door: on by the Kafra");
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
    // On the portal's cell and nothing happens (gef_tower 157,126: the server's warp begins a row further): the cells
    // round this portal are asked for, not those round the exit.
    r.view.cell = {10, 30};
    r.view.walking = false;
    for (int i = 0; i < 4; ++i) {
        walk = r.until(K::walk, 200);
        require(walk && walk->cell.x <= 12 && walk->cell.y >= 28 && walk->cell.y <= 32, "maze: tries the cells round the inner portal");
    }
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

// A wall only the server has, across the way: x 12, y 0..24. The server walks straight pieces that do not touch it
// and ignores the others. GPS learns the cells and gets round it (a stall in prontera at 147,124 held it for good).
void server_wall() {
    Rig r;
    r.view.map = "izlude";
    r.view.cell = {5, 10};
    require(r.navi.start(r.db, "izlude", {5, 10}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "wall: target");
    require(r.gps.start(r.navi, r.db, "izlude", {5, 10}, r.now), "wall: gps starts");
    auto server = flat(40, 40);
    for (unsigned y = 0; y < 25; ++y) server.set_terrain({12, y}, 1);
    const auto near_portal = [&] { return std::abs(int(r.view.cell.x) - 30) <= 1 && std::abs(int(r.view.cell.y) - 10) <= 1; };
    for (int i = 0; i < 12000 && !near_portal() && r.gps.active(); ++i) { // at most 10 minutes
        for (const auto& c : r.step()) {
            if (c.kind != K::walk) continue;
            const auto way = server.find_path(r.view.cell, c.cell);
            if (!way.empty() && way.size() <= 15) r.view.cell = c.cell;
        }
    }
    require(r.gps.active() && near_portal(), "wall: GPS gets round a wall only the server has");
    // Refused everywhere (a server that lags): the learned walls are dropped, not kept as a prison.
    for (unsigned y = 0; y < 40; ++y) r.navi.refuse(r.gat, {29, y});
    require(!r.navi.walk(r.gat, {5, 10}, r.db).empty(), "wall: with no way left the refused cells are forgotten");
    // The hero stands on a cell that is a wall in the client's .gat.
    r.gat.set_terrain({5, 11}, 1);
    const auto out = r.navi.walk(r.gat, {5, 11}, r.db);
    require(out.size() > 2 && out.front() == ro::GridPoint{5, 11}, "wall: a walk starts from a cell the client blocks");
}

// A house lets the hero out at 47,228 of prontera, and its door is at 50,228: the straight way east leads back in. The
// server walks its own way to the cell it is asked for, so no piece may cross the door either.
void other_warps_on_the_way() {
    Rig r;
    r.db = {};
    link(r.db, 1, "m", 200, "", 36, 20, "n", 5, 5);
    r.view.map = "m";
    r.view.cell = {17, 20};
    const Navigator::Warp door{20, 20, 2, 2};
    r.navi.warps_of = [&](const std::string&) { return std::vector<Navigator::Warp>{door, {36, 20, 1, 1}}; };
    require(r.navi.start(r.db, "m", {17, 20}, "n", 8, 8, false, "n"), "warps: target");
    require(r.gps.start(r.navi, r.db, "m", {17, 20}, r.now), "warps: gps starts");
    bool taken = false;
    for (int i = 0; i < 400 && r.view.cell.x < 35 && !taken; ++i) {
        for (const auto& c : r.step()) {
            if (c.kind != K::walk) continue;
            for (const auto& cell : r.gat.find_path(r.view.cell, c.cell, ro::PathRules::rathena)) taken = taken || door.covers(cell);
            r.view.cell = c.cell;
        }
    }
    require(!taken && r.view.cell.x >= 35, "warps: round the door, and into the one it goes to");
    // Behind a door that fills the passage there is no other way: better through it than not at all.
    Rig n;
    n.gat = flat(40, 40);
    for (unsigned y = 0; y < 40; ++y) {
        if (y < 19 || y > 21) n.gat.set_terrain({20, y}, 1);
    }
    n.db = {};
    link(n.db, 1, "m", 200, "", 36, 20, "n", 5, 5);
    n.navi.warps_of = r.navi.warps_of;
    require(n.navi.start(n.db, "m", {10, 20}, "n", 8, 8, false, "n"), "warps: target behind the door");
    require(!n.navi.walk(n.gat, {10, 20}, n.db).empty(), "warps: a way through is kept when there is none round");
}

// The server ignores a walk its own map does not allow (its cells differ
// from the client's .gat; rathena unit_walktoxy OFFICIAL_WALKPATH sends
// nothing back): the hero stays put, so GPS asks for 12, 6, 3, 1 cells,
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
        require(dist(sent[0]) == 12 && dist(sent[1]) == 6 && dist(sent[2]) == 3 && dist(sent[3]) == 1,
                "refused: pieces of 12, 6, 3, 1 cells");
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

// A script's navigateto gave the Navigator another place while the trip ran: getting there is not getting to the goal.
void another_target() {
    Rig r;
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    r.navi.start(r.db, "prontera", {5, 5}, "izlu_fild", 8, 8, false, "x");
    require(r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now) && !r.gps.retargeted(r.navi), "on its way to the goal");
    r.navi.start(r.db, "prontera", {5, 5}, "prontera", 7, 5, true, "y");
    require(r.gps.retargeted(r.navi), "another target is noticed");
    r.view.cell = {7, 5};
    r.step();
    require(!r.gps.active() && r.gps.end() == Gps::End::stopped, "the other place does not count as arrived");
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

// gps-services: the menus of the service NPCs GPS drives, as the rathena
// Renewal scripts send them (the file:line of each select is in
// windows/gps_services.cpp).
void service_menus() {
    bool dest = false;
    const auto pick = [&](const std::string& label, const std::string& map, const std::vector<std::string>& options,
                          const std::string& display = {}, std::vector<std::string> shown = {}) {
        if (shown.empty()) shown = options;
        dest = false;
        return Gps::menu_option(label, map, display, options, shown, &dest);
    };
    // Kafra (F_Kafra, F_KafTele) through the same call.
    require(pick("卡普拉 職員", "izlude", kafra_menu) == 2 && !dest, "Kafra: teleport service first");
    require(pick("卡普拉 職員", "izlude", prontera_menu) == 0 && dest, "Kafra: then the destination");
    // Fisk (alberta 189,151) and Sailor_izlude.
    const std::vector<std::string> fisk{"Sunken Ship -> 250 zeny.", "Izlude Marina -> 500 zeny.", "Never mind."};
    require(pick("船員", "alb2trea", fisk) == 0 && dest, "Fisk: Sunken Ship");
    require(pick("船員", "izlude", fisk) == 1 && dest, "Fisk: Izlude Marina");
    const std::vector<std::string> sailor{"Byalan Island -> 150 Zeny.", "Alberta Marina  -> 500 Zeny.", "Cancel."};
    require(pick("船員", "izlu2dun", sailor) == 0 && dest, "Izlude sailor: Byalan Island");
    require(pick("船員", "alberta", sailor) == 1 && dest, "Izlude sailor: Alberta Marina");
    require(pick("船員", "alberta", {"Yes please.", "I changed my mind."}) == 0, "Fisk#a2t: back to Alberta");
    require(pick("船員", "izlude", {"Yeah, I'm tired to death.", "Nope, I love this place!"}) == 0,
            "Sailor#2izlude: back to Izlude");
    require(pick("船員", "geffen", fisk) == -1, "Fisk does not sail to Geffen");
    // Zain / Sarumane (cmd_fild07).
    const std::vector<std::string> zain{"Alberta - 600 Zeny", "Izlude - 800 Zeny", "Cancel"};
    require(pick("快艇船員", "izlude", zain) == 1 && dest, "Zain: Izlude");
    // Sea Captain (Amatsu): the place, then All Aboard!.
    require(pick("貿易船 船長", "amatsu", {"About Amatsu...", "Go to Amatsu", "Cancel"}) == 1 && dest,
            "Sea Captain: Go to Amatsu");
    require(pick("貿易船 船長", "amatsu", {"All Aboard!", "Cancel"}) == 0 && !dest, "Sea Captain: All Aboard!");
    require(pick("貿易船 船長", "alberta", {"Back to Alberta", "Cancel"}) == 0 && dest, "Sea Captain: back");
    // Brasilis, Dewata, Port Malaya, Lasagna, Odin Shrine.
    require(pick("布蘭妮號 船員", "brasilis", {"Take me to Brasilis!", "I'll stay here."}) == 0, "Crewman: Brasilis");
    require(pick("布蘭妮號 船員", "alberta", {"Go back to Alberta.", "Not yet~."}) == 0, "Crewman: back");
    require(pick("德瓦他方向船員", "dewata", {"Yes!", "No."}) == 0, "Dewata Sailor: Yes!");
    require(pick("艾爾貝塔方向船員", "alberta", {"Yes.", "No."}) == 0, "Alberta Sailor: Yes.");
    require(pick("歐巴塔拉馬號船員", "malaya", {"About Port Malaya.", "Go to Port Malaya.", "Cancel."}) == 1,
            "Optamara Crew: Go to Port Malaya");
    require(pick("歐巴塔拉馬號船員", "alberta", {"Return.", "Do not return."}) == 0, "Optamara Crew: Return.");
    require(pick("康-奇麗娜號船員", "lasagna", {"To Lasagna - 2000z", "Cancel"}) == 0, "Con-Chliina: Lasagna");
    require(pick("船夫", "odin_tem01", {"No, thanks.", "Sure!"}) == 1, "Boatman: Sure!");
    require(pick("船夫", "hugel", {"I still need to look around...", "Yes, take me back to Hugel."}) == 1,
            "Boatman: back to Hugel");
    // Eden Teleport Officer and the Juno Airship Representative.
    require(pick("伊甸園傳送師", "moc_para01", {"Move to Eden Group.", "Don't want to talk anymore."}) == 0,
            "Eden: Move to Eden Group");
    const std::vector<std::string> rep{"Prontera", "Izlude", "Geffen", "Morocc", "Payon", "Alberta", "Comodo", "Cancel"};
    require(pick("飛空艇 宣傳人員", "payon", rep) == 4 && dest, "Airship Representative: Payon");
    // The twRO text the window shows also names the place.
    require(pick("船員", "izlu2dun", {"x", "y"}, "拜蘭島", {"取消", "拜蘭島 -> 150 Zeny"}) == 1,
            "a ship: the shown twRO map name");
}

void service_links() {
    const auto make = [](int type, const std::string& label, const std::string& to) {
        WorldInfoDb::Link l;
        l.type = type, l.label = label, l.to_map = to;
        return l;
    };
    require(Gps::usable_link(make(204, "船員", "alb2trea")), "ship to the Sunken Ship");
    require(Gps::usable_link(make(201, "船員", "izlude")), "ship back to Izlude");
    require(Gps::usable_link(make(204, "快艇船員", "alberta")), "Comodo boat");
    require(Gps::usable_link(make(204, "康-奇麗娜號船員", "lasagna")), "Lasagna ship");
    require(Gps::usable_link(make(201, "伊甸園傳送師", "moc_para01")), "Eden");
    require(!Gps::usable_link(make(204, "船夫", "tur_dun01")), "Turtle Island needs its quest (TURTLE)");
    require(!Gps::usable_link(make(201, "分流移動器", "orcsd01a")), "channel maps are twRO's only");
    require(!Gps::usable_link(make(201, "緊急傳送 職員", "mid_camp")), "no Emergency Transport on rathena");
    require(!Gps::usable_link(make(205, "登艇機組員", "airplane")), "the airship runs on a timer");
    require(!Gps::usable_link(make(201, "船員", "nowhere")), "a ship to a place no menu names");
}

// prontera -> (portal) alberta -> Fisk (船員) -> alb2trea; also a twRO
// channel mover to alb2trea that GPS must not take.
WorldInfoDb ship_db() {
    WorldInfoDb db;
    db.maps["alb2trea"] = {"沉船", 0, 40, 40};
    link(db, 1, "prontera", 200, "", 39, 5, "alberta", 1, 1);
    link(db, 2, "alberta", 204, "船員", 20, 20, "alb2trea", 5, 5);
    link(db, 3, "prontera", 201, "分流移動器", 6, 6, "alb2trea", 5, 5);
    link(db, 4, "alberta", 201, "伊甸園傳送師", 30, 30, "moc_para01", 5, 5);
    return db;
}

void ship_route() {
    Rig r;
    r.db = ship_db();
    r.view.map = "prontera";
    r.view.cell = {5, 5};
    require(r.navi.start(r.db, "prontera", {5, 5}, "alb2trea", -1, -1, true, "沉船"), "ship: target");
    require(r.gps.start(r.navi, r.db, "prontera", {5, 5}, r.now), "ship: GPS finds a route through the ship");
    require(r.navi.steps().size() == 3 && r.navi.steps()[1].label == "船員", "ship: portal, then the sailor");
    r.view.map = "alberta";
    r.view.cell = {17, 18};
    r.view.npcs = {{78, "Guard", 19, 19}, {77, "菲斯克 Fisk", 20, 20}};
    const auto talk = r.until(K::talk);
    require(talk && talk->npc == 77, "ship: talks to the sailor, not the guard");
    require(r.gps.status().find("船員") != std::string::npos, "ship: the status names the sailor");
    r.view.dialog_open = true, r.view.dialog_npc = 77;
    r.dialog(D::say, {}, "[Fisk]");
    r.dialog(D::next);
    require(r.until(K::next).has_value(), "ship: next on the first page");
    r.dialog(D::menu, {"Sunken Ship -> 250 zeny.", "Izlude Marina -> 500 zeny.", "Never mind."});
    const auto choose = r.until(K::choose);
    require(choose && choose->choice == 1, "ship: chooses the Sunken Ship");
    r.view.map = "alb2trea";
    r.view.cell = {5, 5};
    r.view.npcs.clear();
    r.step();
    r.view.dialog_open = false;
    r.step();
    require(!r.gps.active() && r.said("已抵達"), "ship: arrives");
}

// Eden Teleport Officer: "Move to Eden Group." -> close2 -> warp
// (eden_common.txt). GPS answers the close and waits for the warp.
void close_then_warp() {
    Rig r;
    r.db = ship_db();
    r.view.map = "alberta";
    r.view.cell = {28, 28};
    require(r.navi.start(r.db, "alberta", {28, 28}, "moc_para01", -1, -1, true, "伊甸園"), "eden: target");
    require(r.gps.start(r.navi, r.db, "alberta", {28, 28}, r.now), "eden: GPS starts");
    r.view.npcs = {{77, "伊甸園傳送師 Eden Teleport Officer", 30, 30}};
    require(r.until(K::talk).has_value(), "eden: talks");
    r.view.dialog_open = true, r.view.dialog_npc = 77;
    r.dialog(D::next);
    r.until(K::next);
    r.dialog(D::menu, {"Move to Eden Group.", "Don't want to talk anymore."});
    const auto choose = r.until(K::choose);
    require(choose && choose->choice == 1, "eden: Move to Eden Group");
    r.dialog(D::say, {}, "Let's go to our secret base!");
    r.dialog(D::close);
    require(r.until(K::close).has_value(), "eden: answers close2");
    r.view.dialog_open = false;
    r.step();
    require(r.gps.active(), "eden: still waiting for the warp after the close");
    r.view.map = "moc_para01";
    r.view.cell = {5, 5};
    r.step();
    require(!r.gps.active() && r.said("已抵達"), "eden: arrives");
}

// A service NPC whose menu has no way to the destination (a quest the hero
// has not done): GPS leaves the menu, skips that link and plans again.
void service_fails_and_replans() {
    Rig r;
    r.db = ship_db();
    link(r.db, 5, "alberta", 204, "船員", 35, 35, "alb2trea", 5, 5);
    r.view.map = "alberta";
    r.view.cell = {18, 18};
    r.navi.start(r.db, "alberta", {18, 18}, "alb2trea", -1, -1, true, "沉船");
    require(r.gps.start(r.navi, r.db, "alberta", {18, 18}, r.now) && r.navi.steps()[0].x == 20, "fail: nearer sailor");
    r.view.npcs = {{77, "Fisk", 20, 20}};
    require(r.until(K::talk).has_value(), "fail: talks");
    r.view.dialog_open = true, r.view.dialog_npc = 77;
    r.dialog(D::menu, {"Do you know about Turtle Island?", "Stop talking."});
    const auto cancel = r.until(K::cancel_menu);
    require(cancel.has_value(), "fail: leaves the menu with its cancel");
    r.view.dialog_open = false;
    r.step();
    require(r.gps.skipped_links().contains(2), "fail: the link is skipped");
    require(r.gps.active() && r.navi.steps()[0].x == 35, "fail: plans again with the other sailor");
}

void skipped_services_route() {
    Rig r;
    r.db = WorldInfoDb{};
    link(r.db, 1, "prontera", 201, "分流移動器", 6, 6, "orcsd01a", 5, 5);
    link(r.db, 2, "prontera", 201, "緊急傳送 職員", 7, 7, "mid_camp", 5, 5);
    link(r.db, 3, "prontera", 205, "登艇機組員", 8, 8, "airplane", 5, 5);
    for (const char* to : {"orcsd01a", "mid_camp", "airplane"}) {
        Rig s;
        s.db = r.db;
        s.navi.start(s.db, "prontera", {5, 5}, to, -1, -1, true, to);
        require(!s.gps.start(s.navi, s.db, "prontera", {5, 5}, s.now), std::string("no GPS route to ") + to);
    }
}

// gps-regions: world_info.tsv rows written to a file and loaded as the
// client does (the two last link fields are the walkable regions of the
// source and the arrival cell, build_world_info.py link_region_rows).
WorldInfoDb load_tsv(const std::string& name, const std::string& text) {
    const auto file = std::filesystem::temp_directory_path() / ("ro_gps_test_" + name + ".tsv");
    {
        std::ofstream out(file, std::ios::binary);
        out << text;
    }
    WorldInfoDb db;
    db.load(file);
    std::filesystem::remove(file);
    return db;
}

std::vector<std::string> route_maps(const Navigator& navi) {
    std::vector<std::string> maps;
    for (const auto& s : navi.steps()) maps.push_back(s.map);
    return maps;
}

// s_atelier (rathena npc/re/warps/other/s_workshop.txt): the Prontera warp
// drops you at 13,119 (region 0), the exit to Juno is at 107,122 (region
// 500). Rooms are joined only by warps inside the map: 31,128 -> 76,125
// (room 700) and back. The 2-hop route through s_atelier cannot be walked;
// GPS must take the 3-hop one through mid and mid2.
const char* split_rows =
    "map\tprontera\t普隆德拉\t0\t300\t300\n"
    "map\ts_atelier\t影子工坊\t0\t200\t200\n"
    "map\tyuno\t朱諾\t0\t300\t300\n"
    "map\tmid\tmid\t0\t40\t40\n"
    "map\tmid2\tmid2\t0\t40\t40\n"
    "link\tprontera\t1\t200\t99999\ts_atelier0005\trathena\t272\t108\ts_atelier\t13\t119\t0\t0\n"
    "link\ts_atelier\t2\t200\t99999\ts_atelier0016\trathena\t107\t122\tyuno\t274\t66\t500\t0\n"
    "link\ts_atelier\t3\t200\t99999\ts_atelier0007\trathena\t31\t128\ts_atelier\t76\t125\t0\t700\n"
    "link\ts_atelier\t4\t200\t99999\ts_atelier0008\trathena\t76\t128\ts_atelier\t28\t128\t700\t0\n"
    "link\tprontera\t5\t200\t99999\t\t\t10\t10\tmid\t5\t5\t0\t0\n"
    "link\tmid\t6\t200\t99999\t\t\t30\t30\tmid2\t5\t5\t0\t0\n"
    "link\tmid2\t7\t200\t99999\t\t\t30\t30\tyuno\t100\t100\t0\t0\n";

void split_map() {
    {
        auto db = load_tsv("split", split_rows);
        require(db.links.size() == 7, "split: the rows load");
        require(!db.links.empty() && db.links[0].from_region == 0 && db.links[1].from_region == 500 &&
                    db.links[2].to_region == 700,
                "split: link regions are read");
        Navigator navi;
        require(navi.start(db, "prontera", {150, 150}, "yuno", -1, -1, false, "朱諾"), "split: a route to yuno");
        require(route_maps(navi) == std::vector<std::string>{"prontera", "mid", "mid2", "yuno"},
                "split: not through the s_atelier room that has no way to the Juno exit");
        require(Navigator::reachable(db, "prontera", -1, {}).contains({"yuno", 0}), "split: reach counts regions");
        require(!Navigator::reachable(db, "prontera", -1, {}).contains({"s_atelier", 500}),
                "split: the Juno room is not reached from Prontera's");
    }
    {
        // A warp inside the map from room 700 to room 500 joins them: the
        // route through s_atelier (2 map changes) wins again, and its step
        // on s_atelier is the Juno exit (walk() goes through the warps).
        auto db = load_tsv("joined", std::string(split_rows) +
                                         "link\ts_atelier\t8\t200\t99999\ts_atelier0013\trathena\t80\t130\ts_atelier\t110\t129\t700\t500\n");
        Navigator navi;
        require(navi.start(db, "prontera", {150, 150}, "yuno", -1, -1, false, "朱諾"), "joined: a route");
        require(route_maps(navi) == std::vector<std::string>{"prontera", "s_atelier", "yuno"},
                "joined: through s_atelier once the rooms are joined");
        require(navi.steps().size() == 3 && navi.steps()[1].x == 107 && navi.steps()[1].y == 122,
                "joined: the s_atelier step walks to the Juno exit");
    }
    {
        // Old files have no region fields: every map is one area, as before.
        auto db = load_tsv("old", "link\ta\t1\t200\t99999\t\t\t5\t5\tb\t6\t6\n");
        require(db.links.size() == 1 && db.links[0].from_region == -1 && db.links[0].to_region == -1,
                "old rows: regions unknown");
    }
    {
        // The route comes back to hall in another room: arriving on hall the
        // first time is step 1, not the later step on hall.
        auto db = load_tsv("hall",
                           "link\tprontera\t1\t200\t99999\t\t\t5\t5\thall\t5\t5\t0\t0\n"
                           "link\thall\t2\t200\t99999\t\t\t6\t6\tside\t5\t5\t0\t0\n"
                           "link\tside\t3\t200\t99999\t\t\t6\t6\thall\t30\t30\t0\t9\n"
                           "link\thall\t4\t200\t99999\t\t\t31\t31\tgoal\t5\t5\t9\t0\n");
        Navigator navi;
        require(navi.start(db, "prontera", {1, 1}, "goal", -1, -1, false, "goal"), "hall: a route");
        require(route_maps(navi) == std::vector<std::string>{"prontera", "hall", "side", "hall", "goal"},
                "hall: through hall twice");
        navi.update(db, "hall", {5, 5});
        require(navi.current() == 1, "hall: the first visit is the next step");
        navi.update(db, "side", {5, 5});
        navi.update(db, "hall", {30, 30});
        require(navi.current() == 3, "hall: the second visit is the later step");
    }
}

// gps-regions: the start and goal cells' regions come from the map's .gat
// (Navigator::gat_of; the client hands the loaded map). split: a wall at
// x == 20 parts the map into region 0 (west) and region 21 (east, its first
// cell is 21,0).
void split_start_and_goal() {
    const auto gat = flat(40, 40, 20);
    auto db = load_tsv("ends",
                       "link\tsplit\t1\t200\t99999\t\t\t5\t5\teast\t5\t5\t0\t0\n"
                       "link\tsplit\t2\t200\t99999\t\t\t30\t5\twest\t5\t5\t21\t0\n"
                       "link\toutside\t3\t200\t99999\t\t\t1\t1\tsplit\t5\t6\t0\t0\n"
                       "link\toutside\t4\t200\t99999\t\t\t2\t2\tother\t1\t1\t0\t0\n"
                       "link\tother\t5\t200\t99999\t\t\t3\t3\tsplit\t35\t6\t0\t21\n");
    Navigator navi;
    navi.gat_of = [&](const std::string& map) { return map == "split" ? &gat : nullptr; };
    require(Navigator::walk_region(gat, {3, 3}) == 0 && Navigator::walk_region(gat, {30, 3}) == 21 &&
                Navigator::walk_region(gat, {20, 3}) == -1,
            "walk_region: the smallest cell index of the area");
    require(!navi.start(db, "split", {3, 3}, "west", -1, -1, false, "west"),
            "start region: no walk from the west half to the east exit");
    require(navi.start(db, "split", {30, 3}, "west", -1, -1, false, "west"), "start region: from the east half");
    require(navi.start(db, "outside", {1, 1}, "split", 30, 30, false, "split"), "goal region: a route");
    require(route_maps(navi) == std::vector<std::string>{"outside", "other", "split"},
            "goal region: arrive in the east half, not the west one");
    navi.gat_of = {};
    require(navi.start(db, "split", {3, 3}, "west", -1, -1, false, "west"), "no .gat: the start map is one area");
}

// How far it is on foot (nav.cells of the plugins): round the walls of the maps whose .gat is known, straight on the
// others, and through the portals inside a map.
void cells_on_foot() {
    const auto walled = flat(40, 40, 20);
    ro::GatMap open = flat(40, 40, 99);
    auto db = load_tsv("cells",
                       "link\topen\t1\t200\t99999\t\t\t30\t5\tfar\t10\t10\t0\t-1\n"
                       "link\tfar\t2\t200\t99999\t\t\t10\t30\tsplit\t5\t5\t-1\t0\n"
                       "link\tsplit\t3\t200\t99999\t\t\t5\t15\tsplit\t30\t15\t0\t21\n");
    Navigator navi;
    navi.gat_of = [&](const std::string& map) -> const ro::GatMap* {
        return map == "open" ? &open : map == "split" ? &walled : nullptr;
    };
    require(!navi.cells_left(db, {5, 5}), "cells: no route, no length");
    require(navi.start(db, "open", {5, 5}, "split", 30, 30, false, "split"), "cells: a route");
    const auto walk = navi.cells_left(db, {5, 5});
    // 25 on the first map, 20 straight on the unknown one, 10 to the portal inside the last, 10 for it and 15 behind it.
    require(walk && walk->leg == 25 && walk->all == 80, "cells: " + (walk ? std::to_string(walk->all) : "none"));
    const auto leg = navi.cells_left(db, {15, 5}, true);
    require(leg && leg->leg == 15 && leg->all == 15, "cells: of this map only");
    require(navi.start(db, "open", {5, 5}, "far", -1, -1, false, "far"), "cells: to anywhere on a map");
    require(navi.cells_left(db, {5, 5})->all == 25, "cells: being there is enough");
}

// --reach world_info.tsv [from]: how many Navi_Map maps GPS can reach from
// a map (prontera) with the links usable_link allows (351-gps.md §5 counts).
int reach(const char* file, const std::string& from) {
    WorldInfoDb db;
    if (db.load(file) == 0) {
        std::cerr << "cannot read " << file << '\n';
        return EXIT_FAILURE;
    }
    // gps-regions: (map, area) nodes, as the planner sees them; the start
    // area is unknown (the whole start map).
    std::set<std::string> seen;
    for (const auto& node : Navigator::reachable(db, from, -1, [](const WorldInfoDb::Link& l) { return Gps::usable_link(l); }))
        seen.insert(node.first);
    int maps = 0;
    for (const auto& map : seen) maps += db.maps.contains(map) ? 1 : 0;
    std::cout << "reach from " << from << ": " << maps << " of " << db.maps.size() << " maps\n";
    for (const auto& map : seen) std::cout << map << '\n';
    return EXIT_SUCCESS;
}

// --route world_info.tsv map x y to_map [to_map.gat to_x to_y]: the route GPS plans (live-test routes); with the last
// three to the room of that cell.
int route(const char* file, const std::string& map, int x, int y, const std::string& to, const ro::GatMap* gat, int to_x,
          int to_y) {
    WorldInfoDb db;
    if (db.load(file) == 0) return EXIT_FAILURE;
    Navigator navi;
    navi.allow = [](const WorldInfoDb::Link& l) { return Gps::usable_link(l); };
    navi.gat_of = [&](const std::string& name) { return name == to ? gat : nullptr; };
    if (!navi.start(db, map, {std::uint32_t(x), std::uint32_t(y)}, to, to_x, to_y, true, to)) {
        std::cout << "no route " << map << " -> " << to << '\n';
        return EXIT_FAILURE;
    }
    for (const auto& s : navi.steps()) {
        if (s.to_map.empty()) break;
        std::cout << s.map << ' ' << s.x << ',' << s.y << " [" << s.type << (s.label.empty() ? "" : " " + s.label) << "] -> "
                  << s.to_map << ' ' << s.to_x << ',' << s.to_y << '\n';
    }
    return EXIT_SUCCESS;
}

} // namespace

ro::GatMap load_gat(const char* path) {
    std::ifstream in(path, std::ios::binary);
    const std::vector<char> text((std::istreambuf_iterator<char>(in)), {});
    return ro::GatMap(std::as_bytes(std::span(text)));
}

// ro_gps_test --walk CLIENT.gat SERVER.gat X Y TO_X TO_Y [NPC_X NPC_Y]: GPS from (X, Y) to a portal at (TO_X, TO_Y) on a server
// whose cells differ from the client's. Prints each walk it asks for.
int walk_between(int n, char** a) {
    Rig r;
    if (n == 8) r.view.npcs = {{9, "someone", std::atoi(a[6]), std::atoi(a[7])}};
    r.db = {};
    const int to_x = std::atoi(a[4]), to_y = std::atoi(a[5]);
    link(r.db, 1, "m", 200, "", to_x, to_y, "n", 5, 5);
    r.gat = load_gat(a[0]);
    const auto server = load_gat(a[1]);
    r.view.map = "m";
    r.view.cell = {std::uint32_t(std::atoi(a[2])), std::uint32_t(std::atoi(a[3]))};
    r.navi.start(r.db, "m", r.view.cell, "n", 8, 8, false, "n");
    r.gps.start(r.navi, r.db, "m", r.view.cell, r.now);
    const double from = r.now;
    std::vector<ro::GridPoint> way;
    ro::GridPoint server_at = r.view.cell; // while he walks, the client shows him a cell further on
    double next_cell = 0;
    while (r.gps.active() && r.now - from < 180000) {
        if (std::abs(int(r.view.cell.x) - to_x) <= 1 && std::abs(int(r.view.cell.y) - to_y) <= 1) {
            std::cout << "there after " << (r.now - from) / 1000 << " s\n";
            return 0;
        }
        for (const auto& c : r.step()) {
            if (c.kind != K::walk) continue;
            const auto found = server.find_path(server_at, c.cell, ro::PathRules::rathena);
            const bool goes = found.size() > 1 && found.size() <= 15; // OFFICIAL_WALKPATH, without the straight lines
            std::cout << (r.now - from) / 1000 << " s: " << r.view.cell.x << ',' << r.view.cell.y << " -> " << c.cell.x
                      << ',' << c.cell.y << (goes ? "" : "  refused") << '\n';
            if (goes) way.assign(found.begin() + 1, found.end()), next_cell = r.now + 150;
        }
        if (!way.empty() && r.now >= next_cell) server_at = way.front(), way.erase(way.begin()), next_cell = r.now + 150;
        r.view.walking = !way.empty();
        r.view.cell = way.empty() ? server_at : way.front();
        for (const auto& npc : r.view.npcs) { // stopped on the NPC's cell: moved off it, here always south-west
            if (!r.view.walking && npc.x == int(r.view.cell.x) && npc.y == int(r.view.cell.y)) --r.view.cell.x, --r.view.cell.y, server_at = r.view.cell;
        }
    }
    std::cout << "not there: " << r.gps.last_message() << '\n';
    return 1;
}

// NPCs on the way: GPS never asks to stop on a cell where one stands.
void npc_on_the_way() {
    Rig r;
    r.view.map = "izlude";
    r.view.cell = {5, 10};
    r.view.npcs = {{77, "Guard", 17, 10}, {78, "Guard", 18, 10}};
    require(r.navi.start(r.db, "izlude", {5, 10}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "npc: target");
    require(r.gps.start(r.navi, r.db, "izlude", {5, 10}, r.now), "npc: gps starts");
    const auto first = r.until(K::walk);
    require(first && first->cell == ro::GridPoint{16, 10}, "npc: the piece ends before the cell the NPC stands on");
    r.view.cell = {16, 10};
    const auto on = r.until(K::walk);
    require(on && on->cell.x > 18, "npc: past both of them");
    // Next to it with one-cell pieces: round it.
    r.view.cell = {16, 10};
    for (int i = 0; i < 200; ++i) {
        for (const auto& c : r.step()) {
            require(c.cell != ro::GridPoint{17, 10} && c.cell != ro::GridPoint{18, 10}, "npc: never onto its cell");
        }
    }
}

// From outside, GPS does not know the rooms of the map the goal is on and takes the first door. Once inside the wrong
// room (no walk to the goal) it plans again, now with the rooms: out and in by the other door.
void wrong_room() {
    Rig r;
    r.db = load_tsv("rooms", "link\toutside\t1\t200\t99999\t\t\t10\t5\trooms\t5\t6\t0\t0\n"
                             "link\toutside\t2\t200\t99999\t\t\t35\t35\trooms\t35\t6\t0\t21\n"
                             "link\trooms\t3\t200\t99999\t\t\t5\t5\toutside\t10\t7\t0\t0\n");
    const auto rooms = flat(40, 40, 20);
    r.navi.gat_of = [&](const std::string& map) { return map == "rooms" && r.view.map == "rooms" ? &rooms : nullptr; };
    r.view.map = "outside";
    r.view.cell = {5, 5};
    require(r.navi.start(r.db, "outside", {5, 5}, "rooms", 30, 30, false, "rooms"), "rooms: target");
    require(r.gps.start(r.navi, r.db, "outside", {5, 5}, r.now), "rooms: gps starts");
    require(r.navi.steps()[0].x == 10, "rooms: the nearer door first");
    r.view.map = "rooms";
    r.view.cell = {5, 6};
    r.gat = flat(40, 40, 20);
    r.step(), r.step();
    require(r.gps.active() && r.navi.steps().size() == 3 && r.navi.steps()[1].x == 35,
            "rooms: out again and in by the other door");
}

// The same rooms with the goal map's .gat at hand from outside (prt_in from prontera: the door at 84,89 led to a room
// that has no way to the tool dealer, 40 s for nothing): the right door at once.
void right_room_at_once() {
    const auto rooms = flat(40, 40, 20);
    const std::string doors = "link\toutside\t1\t200\t99999\t\t\t10\t5\trooms\t5\t6\t0\t0\n";
    const auto db = load_tsv("door", doors + "link\toutside\t2\t200\t99999\t\t\t35\t35\trooms\t35\t6\t0\t21\n");
    Navigator navi;
    navi.gat_of = [&](const std::string& map) { return map == "rooms" ? &rooms : nullptr; };
    require(navi.start(db, "outside", {5, 5}, "rooms", 30, 30, false, "rooms") && navi.steps()[0].x == 35,
            "door: the one that leads to the goal's room");
    require(navi.start(db, "outside", {5, 5}, "rooms", 5, 30, false, "rooms") && navi.steps()[0].x == 10,
            "door: the other one for the other room");
    require(navi.start(db, "outside", {5, 5}, "rooms", -1, -1, false, "rooms") && navi.steps()[0].x == 10,
            "door: the nearer one when no cell is asked for");
    // No link into the goal's room: as near as the links go, as before.
    const auto one = load_tsv("one-door", doors);
    require(navi.start(one, "outside", {5, 5}, "rooms", 30, 30, false, "rooms") && navi.steps()[0].x == 10,
            "door: the only one there is");
}

// The blacksmiths' guildsman stands behind a counter (ein_in01 18,28), in a room of a few cells that no door leads to.
// GPS took the nearest door of the map, and was in the wrong room (seen live, 2026-12-25).
void behind_a_counter() {
    auto rooms = flat(40, 40, 20);
    for (std::uint32_t x = 28; x <= 32; ++x) {
        for (std::uint32_t y = 28; y <= 32; ++y) {
            if (x == 28 || x == 32 || y == 28 || y == 32) rooms.set_terrain({x, y}, 1);
        }
    }
    const auto db = load_tsv("counter", "link\toutside\t1\t200\t99999\t\t\t10\t5\trooms\t5\t6\t0\t0\n"
                                        "link\toutside\t2\t200\t99999\t\t\t35\t35\trooms\t35\t6\t0\t21\n"
                                        "link\trooms\t3\t200\t99999\t\t\t5\t5\toutside\t10\t7\t0\t0\n");
    Navigator navi;
    navi.gat_of = [&](const std::string& map) { return map == "rooms" ? &rooms : nullptr; };
    const auto beside_him = [&] {
        const auto& last = navi.steps().back();
        const ro::GridPoint cell{std::uint32_t(last.x), std::uint32_t(last.y)};
        return Navigator::walk_region(rooms, cell) == 21 && std::abs(last.x - 30) <= 3 && std::abs(last.y - 30) <= 3;
    };
    require(navi.start(db, "outside", {5, 5}, "rooms", 30, 30, false, "rooms") && navi.steps()[0].x == 35 && beside_him(),
            "counter: the door to the room before it");
    require(navi.target_x() == 30 && navi.target_y() == 30, "counter: the goal is still the one behind it");
    require(navi.start(db, "rooms", {3, 3}, "rooms", 30, 30, false, "rooms") && navi.steps().size() == 3,
            "counter: out of the wrong room and in by the other door");
    require(navi.start(db, "rooms", {25, 3}, "rooms", 30, 30, false, "rooms") && navi.steps().size() == 1 && beside_him(),
            "counter: in the right room one walks up to it");
    navi.update(db, "rooms", {std::uint32_t(navi.steps()[0].x), std::uint32_t(navi.steps()[0].y)});
    require(navi.arrived(), "counter: before it one has arrived");
}

// prontera's fountain steps (150-152,268-272) are ground in twRO's .gat and walls in rathena's map cache: the server
// refused the walks past them, and the hero stood there for a second each time (all agents, 2026-12-26). With the table
// of the server's cells every walk that GPS asks for is one the server takes, and the next one goes out before the hero stops.
void steps_that_are_walls() {
    const auto file = std::filesystem::temp_directory_path() / "ro_gps_test_server_cells.tsv";
    {
        std::ofstream out(file);
        out << "map\tizlude\t40\t40\nrow\tizlude\t10\t9\t15\t1\nrow\tizlude\t11\t9\t15\t1\nrow\tizlude\t9\t9\t15\t5\n"
               "row\tizlude\t8\t9\t15\t1\nrow\tizlude\t7\t9\t15\t1\nrow\tizlude\t12\t9\t99\t0\nrow\tizlude\t99\t1\t2\t1\n"
               "map\tprontera\t41\t40\nrow\tprontera\t1\t1\t1\t1\nrow\tnowhere\t1\t1\t1\t1\njunk\n";
    }
    ServerCells cells;
    require(cells.load(file) == 2, "cells: two maps");
    std::filesystem::remove(file);
    auto other = flat(40, 40);
    require(cells.apply("prontera", other) == 0 && other.tile({1, 1}).walkable(), "cells: not for a map of another size");
    require(cells.apply("payon", other) == 0, "cells: a map without a row stays as it is");

    // The server's own ground, and a client with or without the table.
    auto server = flat(40, 40);
    require(cells.apply("izlude", server) == 5 * 7 + 31 && !server.tile({9, 10}).walkable() && server.tile({39, 12}).walkable(),
            "cells: the runs of the map, not over its edge");
    for (const bool told : {false, true}) {
        Rig r;
        if (told) cells.apply("izlude", r.gat);
        r.view.map = "izlude";
        r.view.cell = {3, 9};
        require(r.navi.start(r.db, "izlude", {3, 9}, "izlu_fild", 8, 8, false, "依斯魯得島郊外"), "cells: target");
        require(r.gps.start(r.navi, r.db, "izlude", {3, 9}, r.now), "cells: gps starts");
        std::vector<ro::GridPoint> way;
        ro::GridPoint server_at = r.view.cell; // while he walks, the client shows him a cell further on
        double next_cell = 0, still = 0;
        int refused = 0;
        for (int i = 0; i < 400 && std::abs(int(r.view.cell.x) - 30) > 1; ++i) {
            for (const auto& c : r.step()) {
                if (c.kind != K::walk) continue;
                const auto found = server.find_path(server_at, c.cell, ro::PathRules::rathena);
                if (found.size() < 2 || found.size() > 15) ++refused;
                else way.assign(found.begin() + 1, found.end()), next_cell = r.now + 150;
            }
            if (way.empty()) still += 50;
            else if (r.now >= next_cell) server_at = way.front(), way.erase(way.begin()), next_cell = r.now + 150;
            r.view.walking = !way.empty();
            r.view.cell = way.empty() ? server_at : way.front();
        }
        require(std::abs(int(r.view.cell.x) - 30) <= 1, "cells: gets there");
        if (told) require(refused == 0 && still <= 100, "cells: never refused, never stands still");
        else require(refused > 0, "cells: without the table the server refuses walks");
    }
}

// A dealer behind a corner of his counter (alberta_in 182,97): the nearest cell to him, 180,94, is over 3 cells away. GPS
// stood there for 12 s and then said it was stuck (all agents that sold in Alberta, 2026-12-26).
void as_near_as_it_gets() {
    Rig r;
    for (std::uint32_t x = 27; x <= 33; ++x) {
        for (std::uint32_t y = 27; y <= 33; ++y) {
            if (x != 28 || y != 27) r.gat.set_terrain({x, y}, 1);
        }
    }
    r.view.map = "izlude";
    r.view.cell = {28, 20};
    require(r.navi.start(r.db, "izlude", {28, 20}, "izlude", 30, 30, false, "依斯魯得島"), "near: target");
    require(r.gps.start(r.navi, r.db, "izlude", {28, 20}, r.now), "near: gps starts");
    const auto walk = r.until(K::walk);
    require(walk && walk->cell == ro::GridPoint{28, 27}, "near: to the nearest cell");
    r.view.cell = {28, 27};
    r.step(), r.step();
    require(!r.gps.active() && r.said("已抵達"), "near: there, not stuck");
}

// Where the client gets the goal map's .gat: the game files, by the map's own name or the one whose files it uses.
void gats_of_other_maps() {
    const auto root = std::filesystem::temp_directory_path() / "ro_gps_test_gats";
    std::filesystem::remove_all(root);
    std::filesystem::create_directories(root / "data");
    const auto put = [&](const char* name, std::span<const std::byte> bytes) {
        std::ofstream(root / "data" / name, std::ios::binary).write(reinterpret_cast<const char*>(bytes.data()), std::streamsize(bytes.size()));
    };
    const std::string names = "copy.rsw#rooms.rsw#\n";
    put("rooms.gat", flat_file(40, 30, 20));
    put("broken.gat", std::as_bytes(std::span(names)));
    put("resnametable.txt", std::as_bytes(std::span(names)));
    ro::Vfs files;
    files.mount_directory(root);
    GoalGats gats;
    const auto* rooms = gats.find(files, "rooms");
    require(rooms && rooms->width() == 40 && rooms->height() == 30, "gats: read from the game files");
    require(rooms == gats.find(files, "rooms"), "gats: read once");
    require(gats.find(files, "copy") != nullptr, "gats: a map that uses the files of another");
    require(!gats.find(files, "nowhere") && !gats.find(files, "broken"), "gats: none or a damaged one: the map is not known");
    for (int i = 0; i < 9; ++i) require(!gats.find(files, "nowhere" + std::to_string(i)), "gats: many others");
    require(gats.find(files, "rooms") != nullptr, "gats: read again after many others");
    std::filesystem::remove_all(root);
}

int main(int argc, char** argv) {
    if ((argc == 8 || argc == 10) && std::string(argv[1]) == "--walk") return walk_between(argc - 2, argv + 2);
    if (argc >= 3 && std::string(argv[1]) == "--reach") return reach(argv[2], argc >= 4 ? argv[3] : "prontera");
    if (argc >= 7 && std::string(argv[1]) == "--route") {
        std::optional<ro::GatMap> gat;
        if (argc >= 10) gat = load_gat(argv[7]);
        return route(argv[2], argv[3], std::atoi(argv[4]), std::atoi(argv[5]), argv[6], gat ? &*gat : nullptr,
                     gat ? std::atoi(argv[8]) : -1, gat ? std::atoi(argv[9]) : -1);
    }
    service_menus();
    service_links();
    ship_route();
    close_then_warp();
    service_fails_and_replans();
    skipped_services_route();
    menus();
    kafra_route();
    not_enough_zeny();
    player_cancels();
    budgets();
    other_dialog_and_death();
    talking_portal();
    missing_kafra();
    door_that_is_not_there();
    free_officer();
    no_target();
    another_target();
    button_states();
    maze_portals();
    refused_walk();
    other_warps_on_the_way();
    server_wall();
    steps_that_are_walls();
    as_near_as_it_gets();
    wrong_room();
    right_room_at_once();
    behind_a_counter();
    gats_of_other_maps();
    npc_on_the_way();
    blocked_portal();
    split_map();
    split_start_and_goal();
    cells_on_foot();
    if (failures) {
        std::cerr << failures << " failure(s)\n";
        return EXIT_FAILURE;
    }
    std::cout << "gps_test: all passed\n";
    return EXIT_SUCCESS;
}
