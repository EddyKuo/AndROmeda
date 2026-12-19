// window-chrome geometry (ro_client/src/ui/window_chrome.hpp).
#include "ui/window_chrome.hpp"

#include <cmath>
#include <cstdlib>
#include <iostream>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAIL: " << what << '\n';
        ++failures;
    }
}
bool near(float a, float b) { return std::abs(a - b) < 1e-3f; }
} // namespace

int main() {
    using namespace window_chrome;
    // Close box: 16 px, 4 in from the top-right corner.
    const auto box = close_box(100, 50, 200);
    check(near(box[0], 280) && near(box[1], 54) && near(box[2], 16), "close box place");
    check(on_close_box(100, 50, 200, 288, 60), "inside the box");
    check(!on_close_box(100, 50, 200, 278, 60) && !on_close_box(100, 50, 200, 288, 71), "outside the box");

    // Hues: red, green, blue at 0, 1/3, 2/3, and wrapping.
    const auto red = hue_rgb(0), green = hue_rgb(1.0f / 3), blue = hue_rgb(2.0f / 3), again = hue_rgb(1.25f);
    check(near(red[0], 1) && near(red[1], 0) && near(red[2], 0), "hue 0 red");
    check(near(green[0], 0) && near(green[1], 1) && near(green[2], 0), "hue 1/3 green");
    check(near(blue[0], 0) && near(blue[1], 0) && near(blue[2], 1), "hue 2/3 blue");
    const auto quarter = hue_rgb(0.25f);
    check(near(again[0], quarter[0]) && near(again[1], quarter[1]), "hue wraps");

    // Perimeter: clockwise from the top-left corner.
    check(near(perimeter_share(0, 0, 100, 50, 0, 0), 0), "top-left 0");
    check(near(perimeter_share(0, 0, 100, 50, 100, 0), 100.0f / 300), "top-right");
    check(near(perimeter_share(0, 0, 100, 50, 100, 50), 150.0f / 300), "bottom-right");
    check(near(perimeter_share(0, 0, 100, 50, 0, 25), 275.0f / 300), "left middle");

    // Outline: whole triangles, alpha 0 at the glow's outer edge, inside the
    // window only by core_in, and the colours move with time.
    const auto a = neon_outline(10, 20, 120, 80, 0, Part::glow), b = neon_outline(10, 20, 120, 80, turn_seconds / 4, Part::glow);
    check(!a.empty() && a.size() % 3 == 0 && a.size() == b.size(), "triangles");
    float lowest = 1;
    bool inside_ok = true;
    for (const auto& v : a) {
        lowest = std::min(lowest, v.rgba[3]);
        if (v.x > 10 + core_in + 0.01f && v.x < 130 - core_in - 0.01f && v.y > 20 + core_in + 0.01f &&
            v.y < 100 - core_in - 0.01f) {
            inside_ok = false;
        }
    }
    check(near(lowest, 0), "glow fades to 0");
    check(inside_ok, "no vertex deep inside the window");
    bool moved = false;
    for (std::size_t i = 0; i < a.size(); ++i) moved = moved || !near(a[i].rgba[0], b[i].rgba[0]);
    check(moved, "colours turn with time");
    check(neon_outline(0, 0, 0, 10, 0, Part::line).empty(), "empty window, no outline");
    bool opaque = true;
    for (const auto& v : neon_outline(10, 20, 120, 80, 0, Part::line)) opaque = opaque && near(v.rgba[3], 1);
    check(opaque, "the line is opaque");

    if (failures) return EXIT_FAILURE;
    std::cout << "window chrome ok\n";
    return EXIT_SUCCESS;
}
