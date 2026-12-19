// three_d_motion: values checked against roBrowserLegacy
// src/Renderer/Effects/ThreeDEffect.js (soulStrikePattern / drainPattern)
// and src/Renderer/Effects/ArrowFlight.js.
#include "world/three_d_motion.hpp"

#include <cmath>
#include <cstdio>
#include <cstdlib>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(double a, double b, double eps = 1e-3) { return std::abs(a - b) < eps; }
} // namespace

int main() {
    std::mt19937 random{1};
    check(!three_d_motion::soul_shape(false, false, 0, 0, 600, 3, 3, random), "no pattern");

    // soulStrikePattern, duplicate 0 at tick 750 with duration 250: (750 / 250) % 5 = 3.
    const auto soul = three_d_motion::soul_shape(true, false, 0, 750, 250, 4, 4, random);
    check(soul && near(soul->angle, 216), "soul angle 3 * 72");
    check(soul && near(soul->dx, 2 * std::cos(216 * 3.14159265358979 / 180)), "soul dx");
    check(soul && near(soul->dy, 2 * std::sin(216 * 3.14159265358979 / 180)), "soul dy");
    check(soul && near(soul->retreat, 4 * 1.6) && near(soul->arc, 4 * 1.3), "soul retreat / arc");
    // Later duplicates copy the first one.
    const auto copy = three_d_motion::soul_shape(true, false, 3, 810, 250, 4, 4, random);
    check(copy && near(copy->angle, soul->angle) && near(copy->retreat, soul->retreat), "soul copy");

    // drainPattern: hitIndex = duplicate + 1, retreat / arc plus 0..2.
    for (int d = 0; d < 5; ++d) {
        const auto drain = three_d_motion::soul_shape(false, true, d, 0, 600, 3, 3, random);
        const double base_retreat = 3 * (1 + (d + 1) * 0.2), base_arc = 3 * (1 + (d + 1) * 0.1);
        check(drain && near(drain->angle, (d + 1) * 72.0), "drain angle");
        check(drain && drain->retreat >= base_retreat - 1e-4 && drain->retreat <= base_retreat + 2 + 1e-4, "drain retreat");
        check(drain && drain->arc >= base_arc - 1e-4 && drain->arc <= base_arc + 2 + 1e-4, "drain arc");
    }

    // ArrowFlight.js: 192 ms from 8 cells on, 24 ms a cell below.
    check(near(three_d_motion::arrow_flight_ms(10), 192), "arrow 10 cells");
    check(near(three_d_motion::arrow_flight_ms(8), 192), "arrow 8 cells");
    check(near(three_d_motion::arrow_flight_ms(4), 96), "arrow 4 cells");
    check(near(three_d_motion::arrow_flight_between({0, 0, 0}), 1), "arrow at least 1 ms");
    check(near(three_d_motion::arrow_flight_between({3, 4, 0}), 120), "arrow 5 cells");

    if (failures) return EXIT_FAILURE;
    std::puts("three_d_motion_test: ok");
    return EXIT_SUCCESS;
}
