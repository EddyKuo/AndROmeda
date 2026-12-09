// hd2d phase 2: ambient dust and sunbeams (weather/ambient.hpp).
#include "weather/ambient.hpp"

#include <algorithm>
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
bool inside(float v, float centre, float half) { return v >= centre - half - 1e-3f && v < centre + half + 1e-3f; }
} // namespace

int main() {
    using namespace ambient;
    // wrap: into [centre - half, centre + half), both directions, many boxes away.
    require(near(wrap(5, 0, 10), 5, 1e-5f), "wrap keeps a point inside");
    require(near(wrap(12, 0, 10), -8, 1e-5f), "wrap past the right edge comes in on the left");
    require(near(wrap(-12, 0, 10), 8, 1e-5f), "wrap past the left edge comes in on the right");
    require(near(wrap(10, 0, 10), -10, 1e-5f), "the right edge itself is the left edge");
    require(near(wrap(1005, 1000, 10), 1005, 1e-3f), "wrap round another centre");
    require(near(wrap(65, 0, 10), 5, 1e-4f), "wrap many boxes away");

    // Dust: the count, all inside the box; after the hero walks 500 units
    // they are all round him again, none lost.
    Dust dust;
    dust.start(7, {1000, 0, 2000});
    require(int(dust.motes().size()) == dust_count, "dust count");
    require(dust_count >= 80 && dust_count <= 120, "dust count in doc 27's 80..120");
    for (const auto& m : dust.motes()) {
        require(inside(m.pos[0], 1000, dust_half) && inside(m.pos[2], 2000, dust_half), "dust starts round the hero");
        require(m.pos[1] >= dust_low && m.pos[1] <= dust_high, "dust starts in the height band");
    }
    double now = 0;
    for (int i = 0; i < 100; ++i) dust.update(16, {1000 + float(i) * 5, 0, 2000}, now += 16);
    for (const auto& m : dust.motes()) {
        require(inside(m.pos[0], 1495, dust_half) && inside(m.pos[2], 2000, dust_half), "dust follows the hero");
        require(m.pos[1] >= dust_low - 1e-3f && m.pos[1] <= dust_high + 1e-3f, "dust stays in the height band");
    }
    require(int(dust.motes().size()) == dust_count, "no dust lost");
    // A stall does not throw the motes far (dt capped at 250 ms).
    const auto before = dust.motes();
    dust.update(10000, {1495, 0, 2000}, now += 10000);
    float moved = 0;
    for (std::size_t i = 0; i < before.size(); ++i) {
        const float d = std::abs(dust.motes()[i].pos[0] - before[i].pos[0]);
        if (d < dust_half) moved = std::max(moved, d);
    }
    require(moved < 2, "a stall moves dust at most 250 ms worth");
    for (const auto& m : dust.motes()) {
        const float t = Dust::twinkle(m, 1234);
        require(t >= 0.35f - 1e-5f && t <= 1 + 1e-5f, "twinkle in 0.35..1");
    }

    // Sunbeams: count, wrap, slant along the light, quad across the view.
    Sunbeams beams;
    beams.start(3, {0, 0, 0});
    require(int(beams.beams().size()) == beam_count && beam_count >= 6 && beam_count <= 10, "beam count in 6..10");
    for (int i = 0; i < 1000; ++i) beams.update(100, {0, 0, 0});
    for (const auto& b : beams.beams()) require(inside(b.foot[0], 0, beam_half), "beams drift and wrap");
    {
        // Visible motion (2026-12-09): a beam drifts about a cell in half a
        // second, and its brightness and width change over time within bounds.
        Sunbeams moving;
        moving.start(5, {0, 0, 0});
        const float x0 = moving.beams()[0].foot[0];
        for (int i = 0; i < 5; ++i) moving.update(100, {0, 0, 0});
        const float moved = std::abs(moving.beams()[0].foot[0] - x0);
        require(moved >= 2.5f && moved < beam_half, "a beam drifts about a cell in half a second");
        const auto& one = moving.beams()[0];
        float lo = 2, hi = -1, wlo = 2, whi = 0;
        for (int ms = 0; ms < 20000; ms += 50) {
            const float s = Sunbeams::shimmer(one, ms), w = Sunbeams::sway(one, ms);
            lo = std::min(lo, s), hi = std::max(hi, s), wlo = std::min(wlo, w), whi = std::max(whi, w);
        }
        require(lo >= 0.44f && hi <= 1.0001f && hi - lo > 0.3f, "beam brightness breathes within 0.45..1");
        require(wlo >= 0.79f && whi <= 1.21f && whi - wlo > 0.3f, "beam width sways within 0.8..1.2");
        Beam other = one;
        other.phase += 1.5f;
        require(std::abs(Sunbeams::shimmer(one, 1000) - Sunbeams::shimmer(other, 1000)) > 1e-3f, "beams do not pulse in step");
    }
    Beam b;
    b.foot = {0, 0, 0}, b.width = 10, b.height = 60;
    const Vec3 light = normalize({1, 1, 0}); // 45 degrees, towards +x
    const auto k = beam_corners(b, light, {0, 0, 1});
    const float top_x = (k[2][0] + k[3][0]) / 2, top_y = (k[2][1] + k[3][1]) / 2;
    require(near(top_y, 60, 1e-3f) && near(top_x, 60, 1e-3f), "the top leans towards the light");
    require(near(std::sqrt(dot(sub(k[1], k[0]), sub(k[1], k[0]))), 10, 1e-3f) && near(dot(sub(k[1], k[0]), {0, 0, 1}), 0, 1e-4f),
            "the width across the axis and the view");
    // Fades: near the eye and on the hero.
    require(beam_fade(10, 100) == 0, "a beam at the eye is gone");
    require(near(beam_fade(200, 100), 1, 1e-5f), "a beam far from both is full");
    require(near(beam_fade(200, 0), 0.25f, 1e-5f), "a beam over the hero is faint");

    // Colours: day warm white, night yellow-green.
    const auto day = dust_color(false), night = dust_color(true);
    require(day[0] >= day[1] && day[1] >= day[2] && day[2] > 0.7f, "day dust warm white");
    require(night[1] > night[0] && night[1] > night[2] && night[2] < 0.6f, "night dust yellow-green");

    // Textures: soft dot bright in the middle, empty at the rim.
    const auto dot = dot_texture();
    require(dot.width == 32 && dot.height == 32, "dot size");
    require(dot.pixels[16 * 32 + 16][3] > 200 && dot.pixels[0][3] == 0 && dot.pixels[16 * 32 + 0][3] < 10, "dot falloff");
    const auto beam = beam_texture();
    require(beam.pixels[32 * 16 + 8][3] > beam.pixels[32 * 16 + 0][3], "beam soft across");
    require(beam.pixels[0 * 16 + 8][3] < 20 && beam.pixels[63 * 16 + 8][3] < 20, "beam ends fade");

    // The map option.
    require(for_map("payon").dust && for_map("payon").beams, "payon gets both");
    require(for_map("prt_church").dust && !for_map("prt_church").beams, "a church gets dust");
    require(for_map("prt_in").dust, "an indoor map gets dust");
    require(!for_map("prontera").dust && !for_map("prontera").beams, "prontera gets none");

    if (failures) return EXIT_FAILURE;
    std::puts("ambient_test: ok");
    return EXIT_SUCCESS;
}
