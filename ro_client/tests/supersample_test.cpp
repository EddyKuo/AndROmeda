// hd-render (supersample_plan.hpp): the render scale's choices, parsing and
// label, the offscreen size and filter for a window, when the buffers are
// made again or freed, and the area filter's weights.
#include "render/supersample_plan.hpp"

#include <cmath>
#include <iostream>
#include <vector>

namespace {

int failures = 0;

void require(bool condition, const char* message) {
    if (!condition) {
        std::cerr << "FAIL: " << message << '\n';
        ++failures;
    }
}

void test_choices() {
    using namespace supersample;
    require(next(100) == 150 && next(150) == 200 && next(200) == 300 && next(300) == 100, "the button cycles 1 1.5 2 3");
    require(next(123) == 100, "an unknown value goes back to off");
    require(label(100) == "關" && label(150) == "1.5x" && label(200) == "2x" && label(300) == "3x", "labels");
    require(parse("1") == 100 && parse("1.5") == 150 && parse("2") == 200 && parse("3") == 300, "--render-scale 1.5");
    require(parse("150") == 150 && parse("200") == 200, "percent form");
    require(!parse("") && !parse("2.5") && !parse("abc") && !parse("2x") && !parse("0") && !parse("-2"),
            "unknown values are refused");
}

void test_plan() {
    using namespace supersample;
    const auto off_plan = plan(1280, 800, 100, 16384);
    require(!off_plan.active, "100 is off");
    const auto two = plan(1280, 800, 200, 16384);
    require(two.active && two.width == 2560 && two.height == 1600 && two.filter == Filter::box2_linear,
            "2x: 2560x1600, the 2x2 box");
    const auto half = plan(1280, 800, 150, 16384);
    require(half.active && half.width == 1920 && half.height == 1200 && half.filter == Filter::area, "1.5x: area");
    const auto odd = plan(801, 601, 150, 16384);
    require(odd.width == 1202 && odd.height == 902, "round(w * s), half up");
    const auto three = plan(1280, 800, 300, 16384);
    require(three.width == 3840 && three.height == 2400 && three.filter == Filter::area, "3x: the 3x3 mean");
    require(!plan(1280, 800, 300, 2048).active, "too big for the GPU: off (korangar check_ssaa_requirements)");
    const auto big = plan(3840, 2160, 300, 32768);
    require(big.active && big.width == 7680 && big.height == 4320 && big.filter == Filter::box2_linear, "3x of a 4K window: 2x");
    require(plan(2560, 1440, 300, 32768).width == 7680, "3x of 2560 x 1440 is no more than that");
    require(plan(5120, 2880, 200, 32768).width == 7680, "2x of 5K: 1.5x");
    require(!plan(7680, 4320, 150, 32768).active, "an 8K window: off");
    require(!plan(0, 800, 200, 16384).active && !plan(1280, 0, 200, 16384).active, "a minimised window: off");
    require(!plan(1280, 800, 250, 16384).active, "an unknown scale: off");
    // A DPI change gives a new pixel size, so a new plan.
    const auto hidpi = plan(1600, 1000, 200, 16384);
    require(hidpi.width == 3200 && hidpi.height == 2000, "the plan follows the real pixel size");
}

void test_rebuild() {
    using namespace supersample;
    Built none;
    const auto two = plan(1280, 800, 200, 16384);
    require(needs_rebuild(none, two, 0), "first use makes the buffers");
    Built made{2560, 1600, 0, true};
    require(!needs_rebuild(made, two, 0), "same size: kept");
    require(needs_rebuild(made, plan(1300, 800, 200, 16384), 0), "a resize makes them again");
    require(needs_rebuild(made, two, 4), "a new MSAA count makes them again");
    require(!needs_rebuild(made, plan(1280, 800, 100, 16384), 0), "off: nothing to make");
    require(needs_release(made, plan(1280, 800, 100, 16384)), "back to 1: freed");
    require(!needs_release(none, plan(1280, 800, 100, 16384)), "never made: nothing to free");
}

void test_area() {
    using namespace supersample;
    for (const double ratio : {1.5, 2.0, 3.0, 1202.0 / 801.0}) {
        for (int i = 0; i < 40; ++i) {
            std::vector<Tap> taps;
            area_taps(i, ratio, [&](Tap t) { taps.push_back(t); });
            double sum = 0;
            for (const auto& t : taps) sum += t.weight;
            require(std::abs(sum - 1.0) < 1e-9, "the weights of a pixel sum to 1");
            require(taps.size() <= 5, "at most 5 texels per axis (the shader's loop)");
        }
    }
    std::vector<Tap> taps;
    area_taps(0, 1.5, [&](Tap t) { taps.push_back(t); });
    require(taps.size() == 2 && taps[0].texel == 0 && std::abs(taps[0].weight - 2.0 / 3) < 1e-9 &&
                taps[1].texel == 1 && std::abs(taps[1].weight - 1.0 / 3) < 1e-9,
            "1.5x, pixel 0: texel 0 whole, texel 1 half");
    taps.clear();
    area_taps(1, 1.5, [&](Tap t) { taps.push_back(t); });
    require(taps.size() == 2 && taps[0].texel == 1 && taps[1].texel == 2 && std::abs(taps[1].weight - 2.0 / 3) < 1e-9,
            "1.5x, pixel 1: texel 1 half, texel 2 whole");
    taps.clear();
    area_taps(3, 2.0, [&](Tap t) { taps.push_back(t); });
    require(taps.size() == 2 && taps[0].texel == 6 && taps[1].texel == 7 && std::abs(taps[0].weight - 0.5) < 1e-9,
            "2x: the plain 2-texel mean (box2_linear's single fetch gives the same)");
}

} // namespace

int main() {
    test_choices();
    test_plan();
    test_rebuild();
    test_area();
    if (failures) return 1;
    std::cout << "supersample ok\n";
    return 0;
}
