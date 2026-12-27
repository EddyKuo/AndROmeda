// mouse-walk: hold-to-walk timer, goal cell, camera follow and the grid
// selector quad (docs/9-archive/94-client-features/mouse-walk.md). No window needed.
#include "app/grid_selector.hpp"
#include "app/mouse_walk.hpp"

#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <cstring>
#include <iostream>
#include <vector>

namespace {

int failures = 0;
void require(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}

// A GAT file: every corner at height (file space, Y down), blocked cells type 1.
std::vector<std::byte> gat(unsigned width, unsigned height, std::vector<unsigned> blocked = {}, float h = 0) {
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
            const float value = h + float(corner);
            bytes(&value, 4);
        }
        const unsigned type = std::find(blocked.begin(), blocked.end(), tile) != blocked.end() ? 1 : 0;
        bytes(&type, 4);
    }
    return out;
}

void hold_walk() {
    mouse_walk::HoldWalk hold;
    require(hold.press(1000), "press sends at once");
    require(hold.held(), "press starts the timer");
    require(!hold.due(1499), "no tick before 500 ms");
    require(hold.due(1500), "tick at 500 ms");
    require(!hold.due(1600), "one tick per interval");
    require(hold.due(2000), "tick again 500 ms later");
    hold.release();
    require(!hold.held() && !hold.due(5000), "release stops the timer");
    // walkIntervalProcess: a press within 200 ms of the last tick sends
    // nothing and leaves no timer.
    require(!hold.press(2100), "press inside 200 ms dropped");
    require(!hold.held(), "dropped press leaves no timer");
    require(hold.press(2200), "press at 200 ms sends");
    require(hold.ticks() == 4, "tick count");
    // A hit ended the walk.
    hold.hasten(2250);
    require(!hold.due(2399), "not inside the 200 ms");
    require(hold.due(2400), "held: asked again at once");
    hold.release();
    hold.hasten(3000);
    require(!hold.due(3000), "not held: a single click is not repeated");
}

void goals() {
    const ro::GatMap open(gat(40, 40));
    require(!mouse_walk::walk_goal(open, {5, 5}, std::nullopt), "no ground under the cursor");
    require(!mouse_walk::walk_goal(open, {5, 5}, ro::GridPoint{5, 5}), "cursor on the hero's cell");
    const auto near = mouse_walk::walk_goal(open, {5, 5}, ro::GridPoint{8, 9});
    require(near && *near == ro::GridPoint{8, 9}, "walkable cursor cell asked as is");
    // Further than 30 steps: cut along the path.
    const auto far = mouse_walk::walk_goal(open, {0, 0}, ro::GridPoint{39, 0});
    require(far && *far == ro::GridPoint{30, 0}, "long walk cut at 30 steps");
    // checkFreeCell: a blocked cursor cell gives a walkable one next to it.
    const ro::GatMap wall(gat(10, 10, {5 + 5 * 10}));
    const auto beside = mouse_walk::walk_goal(wall, {1, 1}, ro::GridPoint{5, 5});
    require(beside && !(*beside == ro::GridPoint{5, 5}) && std::abs(int(beside->x) - 5) <= 1 &&
                std::abs(int(beside->y) - 5) <= 1,
            "blocked cell replaced by a neighbour");
    // A unit standing on the cell moves the goal too.
    const auto taken = mouse_walk::walk_goal(open, {1, 1}, ro::GridPoint{6, 6},
                                             [](ro::GridPoint p) { return p == ro::GridPoint{6, 6}; });
    require(taken && !(*taken == ro::GridPoint{6, 6}), "occupied cell skipped");
    // Search order: from the hero's side (d_x = hero west of the cell ? -1 : 1).
    const auto order = mouse_walk::free_cell(wall, {1, 5}, {5, 5}, 9);
    require(order && *order == ro::GridPoint{6, 4}, "checkFreeCell order");
}

void camera() {
    mouse_walk::CameraFollow follow;
    auto at = follow.update({10, 0, 10}, 16, 5);
    require(at[0] == 10 && at[2] == 10, "first frame snaps");
    at = follow.update({20, 0, 10}, 100, 5); // lerp 0.6
    require(std::fabs(at[0] - 16) < 1e-4f, "Camera.js lerp = dt * 0.006");
    at = follow.update({20, 0, 10}, 1000, 5); // lerp capped at 1
    require(std::fabs(at[0] - 20) < 1e-4f, "lerp capped at 1");
    at = follow.update({20 + 21 * 5, 0, 10}, 16, 5);
    require(std::fabs(at[0] - (20 + 21 * 5)) < 1e-4f, "jump over 20 cells snaps");
    follow.set_smooth(false);
    at = follow.update({0, 0, 10}, 16, 5);
    require(at[0] == 0, "smooth off follows exactly");
}

void walking() {
    // A hit ends the walk on the nearest cell centre: a step half done is finished.
    require(mouse_walk::halt_step(3, 70, 150) == 3, "back to the cell it left");
    require(mouse_walk::halt_step(3, 75, 150) == 4, "on to the next cell");
    require(mouse_walk::cell_at(12.4, 7.6, 5) == ro::GridPoint{2, 1}, "cell under a point");
    // From a centre: one straight cell takes the speed, a diagonal sqrt(2) of it.
    auto l = mouse_walk::lead(7.5, 7.5, {2, 1}, 150, 5);
    require(std::fabs(l.ms - 150) < 1e-6 && l.x == 7.5, "lead from the centre");
    l = mouse_walk::lead(7.5, 7.5, {2, 2}, 150, 5);
    require(std::fabs(l.ms - 150 * std::sqrt(2.0)) < 1e-6, "diagonal lead");
    // Taken over 0.4 cell past the centre towards (2,1): 0.6 cell left.
    l = mouse_walk::lead(9.5, 7.5, {2, 1}, 150, 5);
    require(std::fabs(l.ms - 90) < 1e-6 && l.x == 9.5, "lead from part way");
    mouse_walk::RoundTrip trip;
    require(trip.skip_cap() == 0, "no round trip: no fast-forward");
    trip.observe(80);
    require(trip.skip_cap() == 40, "half the ping");
    trip.observe(8);
    trip.observe(120); // an answer that waited for the cell boundary
    require(trip.skip_cap() == 4, "half the shortest round trip");
}

void selector() {
    const ro::GatMap blocked(gat(4, 4, {0}, 2));
    require(!grid_selector::shown(blocked, ro::GridPoint{0, 0}), "blocked cell: no selector");
    require(grid_selector::shown(blocked, ro::GridPoint{1, 0}), "walkable cell: selector");
    require(!grid_selector::shown(blocked, std::nullopt), "no ground: no selector");
    require(!grid_selector::shown(blocked, ro::GridPoint{4, 0}), "outside: no selector");
    const auto quad = grid_selector::quad(blocked, {1, 2}, 5);
    require(quad.size() == 6, "two triangles");
    // SW corner: x 5, z 10, height -(2 + 0) + 0.5; NE: x 10, z 15, -(2 + 3) + 0.5.
    require(quad[0][0] == 5 && quad[0][2] == 10 && std::fabs(quad[0][1] - (-2 + 0.5f)) < 1e-5f, "SW corner");
    require(quad[4][0] == 10 && quad[4][2] == 15 && std::fabs(quad[4][1] - (-5 + 0.5f)) < 1e-5f, "NE corner");
    require(quad[4][3] == 1 && quad[4][4] == 1 && quad[0][3] == 0 && quad[0][4] == 0, "uv");
    const auto tinted = grid_selector::tint({1, 2, {ro::Rgba{1, 2, 3, 255}, ro::Rgba{9, 9, 9, 0}}});
    require(tinted.pixels[0] == ro::Rgba{50, 240, 160, 153} && tinted.pixels[1][3] == 0, "grid.tga tint");
}

void script() {
    mouse_walk::WalkTest test;
    test.set_script("down 10,20; wait 500; move 30,40; up; quit");
    using Kind = mouse_walk::WalkTest::Step::Kind;
    auto s = test.next(0);
    require(s.kind == Kind::down && s.x == 10 && s.y == 20, "down step");
    require(test.next(0).kind == Kind::none, "wait step");
    require(test.next(499).kind == Kind::none, "still waiting");
    s = test.next(500);
    require(s.kind == Kind::move && s.x == 30 && s.y == 40, "move step");
    require(test.next(500).kind == Kind::up, "up step");
    require(test.next(500).kind == Kind::quit && !test.active(), "quit step");
}

} // namespace

int main() {
    hold_walk();
    goals();
    camera();
    walking();
    selector();
    script();
    if (failures) return EXIT_FAILURE;
    std::cout << "mouse_walk_test: ok\n";
    return EXIT_SUCCESS;
}
