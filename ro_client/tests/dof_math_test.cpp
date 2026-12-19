// hd2d phase 2: depth of field numbers (render/dof_math.hpp).
#include "render/dof_math.hpp"
#include "render/math.hpp"

#include <cmath>
#include <cstdio>
#include <cstdlib>

namespace {
int failures = 0;
void require(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(float a, float b, float eps) { return std::abs(a - b) <= eps; }
} // namespace

int main() {
    // Linearisation: the depth math.hpp perspective() writes comes back as
    // the eye distance, at the planes and in between.
    const Mat4 proj = perspective(0.4f, 1.6f, dof::near_plane, dof::far_plane);
    for (const float eye : {10.0f, 50.0f, 248.0f, 400.0f, 1200.0f, 5000.0f}) {
        const auto clip = transform(proj, {0, 0, -eye, 1});
        const float d = clip[2] / clip[3] * 0.5f + 0.5f;
        require(near(dof::linear_depth(d), eye, eye * 1e-3f), "linear_depth inverts perspective()");
        require(near(dof::buffer_depth(eye), d, 1e-5f), "buffer_depth matches perspective()");
    }
    require(near(dof::linear_depth(0), dof::near_plane, 1e-3f), "d 0 is the near plane");
    require(near(dof::linear_depth(1), dof::far_plane, 1.0f), "d 1 is the far plane");

    // CoC: sharp inside the band, growing over the range, full past it.
    dof::Params p;
    p.focus = 250, p.clear = 35, p.range = 160, p.tilt = 0, p.focus_y = 0.5f;
    require(dof::coc(250, 0.5f, p) == 0, "the focus is sharp");
    require(dof::coc(250 + 35, 0.5f, p) == 0, "the band's edge is sharp");
    require(dof::coc(250 - 30, 0.5f, p) == 0, "nearer inside the band is sharp");
    require(near(dof::coc(250 + 35 + 80, 0.5f, p), 0.5f, 1e-5f), "half the range is half blur");
    require(near(dof::coc(250 - 35 - 80, 0.5f, p), 0.5f, 1e-5f), "the same in front of the focus");
    require(dof::coc(250 + 35 + 160, 0.5f, p) == 1, "past the range is full blur");
    require(dof::coc(5000, 0.5f, p) == 1, "the sky is full blur");

    // Tilt-shift: nothing on the focus line, the tilt's most far above or below.
    p.tilt = 0.3f;
    require(dof::coc(250, 0.5f, p) == 0, "tilt: the focus line stays sharp");
    require(dof::coc(250, 0.65f, p) == 0, "tilt: 0.15 from the line stays sharp");
    require(near(dof::coc(250, 1.0f, p), 0.3f, 1e-5f), "tilt: the top edge gets the tilt");
    require(near(dof::coc(250, 0.0f, p), 0.3f, 1e-5f), "tilt: the bottom edge too");
    require(dof::coc(5000, 1.0f, p) == 1, "tilt never lowers the depth blur");

    // Options: doc 27's numbers at the middle settings.
    const auto mid = dof::params(0.5f, 0.5f, 0.0f, 800);
    require(near(mid.max_radius, 8, 1e-4f) && near(mid.range, 160, 1e-4f) && mid.clear == 35, "params middle");
    require(near(dof::params(0.5f, 0.5f, 0, 1600).max_radius, 16, 1e-4f), "radius scales with the scene height");
    require(near(dof::params(2, -1, 5, 800).max_radius, 16, 1e-4f) && near(dof::params(2, -1, 5, 800).range, 260, 1e-4f) &&
                dof::params(2, -1, 5, 800).tilt == 1,
            "params clamp");

    // Vogel disk: inside the unit disk, spread over it (the mean near the
    // centre, the last tap near the rim).
    float sx = 0, sy = 0;
    for (int i = 0; i < dof::taps; ++i) {
        const auto [x, y] = dof::vogel(i);
        require(x * x + y * y <= 1.0f + 1e-5f, "vogel inside the disk");
        sx += x, sy += y;
    }
    require(std::abs(sx / dof::taps) < 0.12f && std::abs(sy / dof::taps) < 0.12f, "vogel centred");
    const auto last = dof::vogel(dof::taps - 1);
    require(std::sqrt(last[0] * last[0] + last[1] * last[1]) > 0.95f, "vogel reaches the rim");

    // Anti-bleeding: a sharp tap in front adds nothing to a blurred pixel
    // behind it; a blurred tap in front adds as far as it reaches; taps at
    // or behind the pixel's depth count fully.
    require(dof::tap_weight(250, 600, 0, 5) == 0, "a sharp hero does not bleed onto the background");
    require(dof::tap_weight(250, 600, 10, 5) == 1, "a blurred foreground covers the pixel");
    require(near(dof::tap_weight(250, 600, 5.5f, 6), 0.5f, 1e-5f), "partly covered");
    require(dof::tap_weight(600, 250, 0, 5) == 1, "a tap behind counts");

    if (failures) return EXIT_FAILURE;
    std::puts("dof_math_test: ok");
    return EXIT_SUCCESS;
}
