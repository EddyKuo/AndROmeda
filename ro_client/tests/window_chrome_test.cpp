// window-chrome geometry (ro_client/src/ui/window_chrome.hpp).
#include "ui/window_chrome.hpp"

#include <cmath>
#include <cstdlib>
#include <iostream>
#include <string>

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

    // glow-styles: the default is the original rainbow, vertex for vertex.
    const auto plain = neon_outline(10, 20, 120, 80, 1.7, Part::glow);
    const auto rainbow = neon_outline(10, 20, 120, 80, 1.7, Part::glow, Style::rainbow);
    bool same = plain.size() == rainbow.size();
    for (std::size_t i = 0; same && i < plain.size(); ++i) {
        for (int c = 0; c < 4; ++c) same = same && plain[i].rgba[std::size_t(c)] == rainbow[i].rgba[std::size_t(c)];
    }
    check(same, "default style is rainbow");
    // Every style: colours in 0..1 at many places and times, and they change
    // over time somewhere on the outline (none is frozen).
    for (int st = 0; st < style_count; ++st) {
        const auto style = Style(st);
        bool in_range = true, changes = false;
        for (int i = 0; i < 40; ++i) {
            const float share = float(i) / 40;
            for (double t : {0.0, 0.33, 1.1, 2.5, 5.9, 11.0, 13.4, 47.0, 100.25}) {
                const auto c = style_rgb(style, share, t);
                for (const float v : c) in_range = in_range && v >= -1e-4f && v <= 1.0001f;
                const auto later = style_rgb(style, share, t + 0.75);
                changes = changes || !near(c[0], later[0]) || !near(c[1], later[1]) || !near(c[2], later[2]);
            }
        }
        check(in_range, style_name(st));
        check(changes, "style changes with time");
    }
    // cycle: shows each style in turn, cycle_seconds each, then fades.
    for (int st = 0; st < style_count - 1; ++st) {
        const double t = st * cycle_seconds + 1.0;
        const auto a = style_rgb(Style::cycle, 0.3f, t), b = style_rgb(Style(st), 0.3f, t);
        check(near(a[0], b[0]) && near(a[1], b[1]) && near(a[2], b[2]), "cycle shows the styles in turn");
    }
    {
        const double end = cycle_seconds - 0.001; // fully faded into the next one
        const auto a = style_rgb(Style::cycle, 0.3f, end), b = style_rgb(Style::breathe, 0.3f, end);
        check(std::abs(a[0] - b[0]) < 0.02f && std::abs(a[1] - b[1]) < 0.02f, "cycle fades into the next");
    }
    // Names and range.
    check(style_from(-1) == Style::rainbow && style_from(style_count) == Style::rainbow && style_from(3) == Style::dual,
          "out of range is rainbow");
    check(std::string(style_name(0)) == "彩虹旋轉" && std::string(style_name(7)) == "輪替", "names");
    // The switch.
    check(glow_on() && glow_style() == Style::rainbow, "on and rainbow by default");
    set_glow(false, 6);
    check(!glow_on() && glow_style() == Style::fire, "switch off, fire kept");
    set_glow(true, 99);
    check(glow_on() && glow_style() == Style::rainbow, "bad style is rainbow");

    if (failures) return EXIT_FAILURE;
    std::cout << "window chrome ok\n";
    return EXIT_SUCCESS;
}
