// sit-turn: look_to.hpp, the ground click that turns a sitting hero
// (roBrowserLegacy MapEngine.js onRequestWalk, Entity.js lookTo).
#include "world/look_to.hpp"

#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
} // namespace

int main() {
    using namespace look_to;
    // The 8 directions from (100, 100); sprite directions 0 south, 1
    // south-west ... clockwise; +y is north.
    check(direction_to(0, -3) == 0, "south");
    check(direction_to(-2, -2) == 1, "south-west");
    check(direction_to(-5, 0) == 2, "west");
    check(direction_to(-1, 4) == 3, "north-west");
    check(direction_to(0, 7) == 4, "north");
    check(direction_to(3, 1) == 5, "north-east");
    check(direction_to(2, 0) == 6, "east");
    check(direction_to(6, -1) == 7, "south-east");
    check(direction_to(0, 0) == 0, "own cell: south, as lookTo");

    // A body facing straight at the clicked cell from a straight head: no
    // change (head straight). Each of the 8 targets from a body facing
    // south with the head straight:
    const Facing south{0, 0};
    check(toward(south, 100, 100, 100, 90) == Facing{0, 0}, "south again: unchanged");
    check(toward(south, 100, 100, 90, 90) == Facing{0, 1}, "south-west: head turns (1), body stays");
    check(toward(south, 100, 100, 90, 100) == Facing{1, 1}, "west: body one step, head 1");
    check(toward(south, 100, 100, 90, 110) == Facing{2, 1}, "north-west: body two steps, head 1");
    check(toward(south, 100, 100, 100, 110) == Facing{4, 0}, "north: right round, head straight");
    check(toward(south, 100, 100, 110, 110) == Facing{6, 2}, "north-east: body to east, head 2");
    check(toward(south, 100, 100, 110, 100) == Facing{7, 2}, "east: body one step, head 2");
    check(toward(south, 100, 100, 110, 90) == Facing{0, 2}, "south-east: head turns (2), body stays");

    // A second click to the same side with the head already turned turns
    // the body and straightens the head.
    check(turn({0, 1}, 1) == Facing{1, 0}, "head 1 then the same side: body turns");
    check(turn({0, 2}, 7) == Facing{7, 0}, "head 2 then the same side: body turns");
    // Facing the body's own direction straightens the head.
    check(turn({3, 2}, 3) == Facing{3, 0}, "own direction: head straight");
    // Right round with a turned head keeps it turned.
    check(turn({0, 2}, 4) == Facing{5, 2}, "right round, head 2");
    check(turn({0, 1}, 4) == Facing{3, 1}, "right round, head 1");
    // Every result is a valid sprite direction and head 0-2.
    for (unsigned body = 0; body < 8; ++body) {
        for (unsigned head = 0; head < 3; ++head) {
            for (unsigned target = 0; target < 8; ++target) {
                const auto f = turn({body, head}, target);
                check(f.direction < 8 && f.head < 3, "range");
                // The face ends up within one step of the target.
                const unsigned d = (f.direction + 8 - target) % 8;
                check(d == 0 || d == 1 || d == 7, "faces the target within one step");
            }
        }
    }

    // A sitting hero's (or Shift's) ground click turns and never walks.
    check(click_turns(true, false), "sitting: turn, no move");
    check(click_turns(false, true), "Shift: turn, no move");
    check(click_turns(true, true), "both: turn");
    check(!click_turns(false, false), "standing: walk");

    if (failures) return 1;
    std::puts("look_to_test: ok");
    return 0;
}
