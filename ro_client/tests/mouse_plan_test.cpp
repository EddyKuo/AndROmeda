// Control input mouse steps (control/mouse_plan.hpp): the button choice,
// motion with xrel/yrel for the right-drag camera turn, double clicks and
// Shift held around an action.

#include "control/mouse_plan.hpp"

#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

using control_mouse::Button;
using Kind = control_mouse::Step::Kind;

} // namespace

int main() {
    using namespace control_mouse;
    check(parse_button("") == Button::left, "no button is left");
    check(parse_button("left") == Button::left, "left");
    check(parse_button("right") == Button::right, "right");
    check(parse_button("middle") == Button::middle, "middle");
    check(!parse_button("Right"), "names are lower case");
    check(int(Button::right) == 3 && int(Button::middle) == 2, "SDL button numbers");
    check(parse_mod("shift") == shift && parse_mod("ctrl") == ctrl && parse_mod("alt") == alt, "mods");
    check(!parse_mod("meta"), "unknown mod");

    // A right drag: down at 400,300, move 112.5 px right, up. The motions
    // carry the relative part the camera turn reads (0.4 degrees a pixel).
    std::array<float, 2> cursor{100, 100};
    auto down = plan({"down", {400, 300}, Button::right}, cursor);
    check(down.size() == 2 && down[0].kind == Kind::motion && down[1].kind == Kind::down, "down: motion then press");
    check(down[0].xrel == 300 && down[0].yrel == 200, "motion relative to the last control cursor");
    check(down[1].button == Button::right && down[1].clicks == 1, "right press, one click");
    auto move = plan({"move", {512.5f, 300}}, cursor);
    check(move.size() == 1 && move[0].xrel == 112.5f && move[0].yrel == 0, "move carries xrel");
    auto up = plan({"up", {512.5f, 300}, Button::right}, cursor);
    check(up.size() == 2 && up[1].kind == Kind::up && up[1].button == Button::right && up[0].xrel == 0, "up: right release");

    // A right double click (the turn reset) and a clamp to two clicks.
    auto twice = plan({"click", {10, 10}, Button::right, 2}, cursor);
    check(twice.size() == 3 && twice[1].clicks == 2 && twice[2].clicks == 1, "double click press, single release");
    check(plan({"down", {10, 10}, Button::left, 7}, cursor)[1].clicks == 2, "clicks clamp to 2");

    // Shift held around a tilt drag step and a wheel notch.
    auto tilt = plan({"move", {10, 50}, Button::left, 1, 1, shift}, cursor);
    check(tilt.size() == 3 && tilt[0].kind == Kind::set_mods && tilt[0].mods == shift && tilt[2].kind == Kind::restore_mods,
          "mods set before, restored after");
    check(tilt[1].yrel == 40, "tilt drag 40 px down");
    auto wheel = plan({"wheel", {300, 300}, Button::left, 1, -1, shift | ctrl}, cursor);
    check(wheel.size() == 3 && wheel[1].kind == Kind::wheel && wheel[1].dy == -1 && wheel[0].mods == (shift | ctrl),
          "wheel with mods");
    check(cursor[0] == 10 && cursor[1] == 50, "a wheel does not move the control cursor");

    if (failures) return 1;
    std::puts("mouse_plan_test ok");
    return 0;
}
