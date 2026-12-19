// Right-button camera tilt (camera_tilt.hpp): Shift drag and Shift wheel tilt
// from 5 to 89 degrees (camera_tilt.hpp range).

#include "app/camera_tilt.hpp"

#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

} // namespace

int main() {
    using namespace camera_tilt;
    check(drag(50, 20, false) == 60, "dragging 20 px down tilts 10 degrees down");
    check(drag(60, -40, false) == 40, "dragging up goes below 50 without Ctrl");
    check(drag(30, -100, false) == 5, "low limit 5, almost level");
    check(drag(30, -100, true) == 5, "Ctrl makes no difference");
    check(drag(60, 100, false) == 89, "high limit 89, almost straight down");
    check(wheel(50, 1, false) == 55, "one wheel notch is 5 degrees");
    check(wheel(50, -1, false) == 45, "wheel goes flatter than 50");
    check(wheel(7, -1, false) == 5, "wheel stops at the low limit");
    check(wheel(52, 0, false) == 52, "no notch, no change");
    if (failures == 0) std::puts("camera_tilt_test: all passed");
    return failures == 0 ? 0 : 1;
}
