// fx-proc group g test (Cold Slower, 791): numbers from rustnarok-client's
// own #[test] cold_slower_prims_timing_and_draws (src/fx/prims/snow.rs line 362).
#include "effects/fx_prims/group_g.hpp"
#include "effects/fx_procedural.hpp"

#include <cmath>
#include <cstdio>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::printf("FAIL: %s\n", what);
        ++failures;
    }
}
bool approx(float got, float want, float eps = 1e-3f) { return std::fabs(got - want) < eps; }

using namespace fx_proc;
} // namespace

int main() {
    // rn: alpha at n = 1, 9, 10, 40, 41, 84, 85 is 25, 225, 225, 225, 220, 5, 0.
    check(group_g::flake_alpha(1) == 25, "alpha n 1");
    check(group_g::flake_alpha(9) == 225, "alpha n 9");
    check(group_g::flake_alpha(10) == 225, "alpha n 10");
    check(group_g::flake_alpha(40) == 225, "alpha n 40");
    check(group_g::flake_alpha(41) == 220, "alpha n 41");
    check(group_g::flake_alpha(84) == 5, "alpha n 84");
    check(group_g::flake_alpha(85) == 0, "alpha n 85");

    // tanji.rs bearing: along +x is 0, nothing 180; along +z 91 and -z 269,
    // as in rustnarok (cos 90 degrees in doubles is 6e-17, not <= 0).
    check(group_g::bearing(1, 0) == 0, "bearing +x");
    check(group_g::bearing(-1, 0) == 180, "bearing -x");
    check(group_g::bearing(0, 1) == 91, "bearing +z");
    check(group_g::bearing(0, -1) == 269, "bearing -z");
    check(group_g::bearing(0, 0) == 180, "bearing none");

    // flake_corners: uv (1,1) at c0 = (r 7 cos spin, r 7 sin spin).
    const auto c = group_g::flake_corners(1, 0);
    check(approx(c[2][0], 7) && approx(c[2][1], 0), "corner c0 at spin");
    check(approx(c[0][0], -7) && approx(c[0][1], 0, 1e-2f), "corner c2 opposite");

    // rn: 3 prims of 4 flakes, six draws a flake (21, 4, 360, 41, 360, 21): 72.
    auto prim = make_group_g();
    check(prim->handles(791), "handles 791");
    std::vector<std::uint32_t> draws;
    Start s;
    s.id = 791;
    s.unit = 1;
    s.at = {10, 0, 20};
    s.target = Vec3{30, 0, 40};
    s.now_ms = 0;
    prim->start(s, [&](std::uint32_t cap) {
        draws.push_back(cap);
        return 0u;
    });
    check(draws.size() == 72, "72 draws");
    bool order = true;
    for (std::size_t i = 0; i + 6 <= draws.size(); i += 6) {
        order = order && draws[i] == 21 && draws[i + 1] == 4 && draws[i + 2] == 360 && draws[i + 3] == 41 &&
                draws[i + 4] == 360 && draws[i + 5] == 21;
    }
    check(order, "draw order");

    // At n = 1 each flake is at alpha 25: only the first copy shows (25 - 120 < 0): 12 squares.
    Frame frame;
    frame.now_ms = 0;
    std::vector<Square> squares;
    prim->squares(frame, squares);
    check(squares.size() == 12, "12 squares on the first tick");
    // At n = 20 (alpha 225) five copies each: 60.
    squares.clear();
    frame.now_ms = 19 * tick_ms;
    prim->squares(frame, squares);
    check(squares.size() == 60, "60 squares at n 20");
    check(!squares.empty() && squares.front().additive && approx(squares.front().at[1], 12), "added on, 12 up");

    // The flicker: e 5 nothing, 6 outline + additive blue, 7 outline white, 41 a tint fading back.
    check(prim->glow(1, 5 * tick_ms).flags == 0, "no glow at e 5");
    const auto g6 = prim->glow(1, 6 * tick_ms);
    check(g6.flags == (body_glow::outline | body_glow::additive) && g6.tint && approx((*g6.tint)[2], 1) &&
              approx((*g6.tint)[0], 0),
          "blue at e 6");
    const auto g7 = prim->glow(1, 7 * tick_ms);
    check(g7.flags == body_glow::outline && g7.tint && approx((*g7.tint)[0], 1), "white at e 7");
    const auto g41 = prim->glow(1, 41 * tick_ms);
    check(g41.flags == 0 && g41.tint && approx((*g41.tint)[0], 8.0f / 255), "fading at e 41");

    // Gone after 200 ticks.
    prim->advance(201 * tick_ms, {});
    check(prim->idle(), "ends after 200 ticks");

    if (failures) return 1;
    std::printf("fx_prims_group_g_test: ok\n");
    return 0;
}
