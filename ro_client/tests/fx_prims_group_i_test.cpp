// fx-proc group i (client batch 11): the expected numbers follow
// rustnarok-client's own tests where it has them (src/fx/prims/first.rs
// sprinkle_sand_scatters_80_specks, line 1658).
#include "effects/fx_prims/group_a.hpp"
#include "effects/fx_prims/group_e.hpp"
#include "effects/fx_prims/group_i.hpp"
#include "effects/body_glow.hpp"
#include "effects/fx_procedural.hpp"

#include <cmath>
#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool close_to(double a, double b) { return std::abs(a - b) < 0.01; }
constexpr double tick = fx_proc::tick_ms;

using namespace fx_proc;

Start start_of(int id, std::uint32_t unit = 0) {
    Start s;
    s.id = id;
    s.unit = unit;
    s.now_ms = 0;
    return s;
}

void test_sprinkle_sand() {
    auto prim = make_group_i([](std::uint32_t) { return 0u; });
    check(prim->handles(310) && prim->handles(991) && prim->handles(1002) && !prim->handles(309), "handles");
    prim->start(start_of(310), [](std::uint32_t) { return 0u; });
    const PositionOf none = [](std::uint32_t) { return std::optional<Vec3>{}; };
    const auto at = [&](std::uint32_t e) {
        std::vector<Square> out;
        prim->squares(Frame{double(e) * tick, &none}, out);
        return out;
    };
    // Every draw 0: delay -10, so the first step is on tick 10; age 1 has alpha 0 and is not drawn.
    check(at(10).empty(), "tick 10: age 1, not drawn");
    check(at(11).size() == 80, "80 specks");
    check(close_to(at(11)[0].color[3] * 255, 15) && close_to(at(19)[0].color[3] * 255, 135) && close_to(at(20)[0].color[3] * 255, 132) &&
              close_to(at(63)[0].color[3] * 255, 3),
          "alpha 15, 135, 132, 3");
    check(at(64).empty(), "gone after age 54");
    // Height 0.2 x age; speed 0: nobody moves sideways (x, z 4 back from the feet with draw 0).
    check(close_to(at(19)[0].at[1], 2.0) && close_to(at(19)[0].at[0], -4.0) && close_to(at(19)[0].at[2], -4.0), "rise and place");
    check(at(11)[0].additive && close_to(at(11)[0].color[0], 0xFA / 255.0) && close_to(at(11)[0].color[2], 0x96 / 255.0), "tint");
    // Half-diagonal 0.1: corners 0.1 world units from the middle.
    const auto c = at(19)[0].corners.value();
    check(close_to(std::hypot(c[0][0], c[0][1]), 0.1), "half-diagonal");
    // With the draw 9 for the delay the first step is on tick 1.
    int n = 0;
    auto late = make_group_i([&n](std::uint32_t) { return std::uint32_t(n++ % 6 == 0 ? 9 : 0); });
    late->start(start_of(310), nullptr);
    std::vector<Square> out;
    late->squares(Frame{2 * tick, &none}, out);
    check(out.size() == 80, "delay 9: drawn from tick 2 (age 2)");
    check(close_to(group_i::sparkle_alpha(1), 0) && close_to(group_i::sparkle_alpha(10), 135) && close_to(group_i::sparkle_alpha(55), 0),
          "sparkle_alpha");
}

void test_square_and_petals() {
    auto prim = make_group_i([](std::uint32_t) { return 0u; });
    prim->start(start_of(991, 7), nullptr);
    prim->start(start_of(1002, 7), nullptr);
    const PositionOf feet = [](std::uint32_t unit) { return unit == 7 ? std::optional<Vec3>{Vec3{10, 0, 20}} : std::nullopt; };
    std::vector<Mesh> meshes;
    prim->meshes(Frame{0, &feet, {1, 0}}, meshes);
    check(meshes.size() == 1 && meshes[0].corners.size() == 6, "991: one quad");
    if (!meshes.empty() && meshes[0].corners.size() == 6) {
        const auto& q = meshes[0].corners;
        // Corner (-1, 1): left and forward 17.5 from the feet, 1 up, uv (0, 0).
        check(close_to(q[0][0], 10 - 17.5) && close_to(q[0][1], 1) && close_to(q[0][2], 20 + 17.5) && q[0][3] == 0 && q[0][4] == 0,
              "991: first corner");
        check(close_to(meshes[0].color[0], 92.0 / 255) && !meshes[0].additive, "991: #5C5C5C blended");
    }
    std::vector<SpriteDraw> sprites;
    prim->sprites(Frame{0, &feet}, sprites);
    check(sprites.size() == 50, "1002: 50 petals");
    if (!sprites.empty()) {
        // Draw 0: size 22 / 70, fall 0.3, heading 0: one update moves it 0.2 along x and 0.3 down from 40 up.
        check(close_to(sprites[0].scale, 22.0 / 70) && close_to(sprites[0].at[1], 40 - 0.3) && close_to(sprites[0].at[0], 10.2) &&
                  close_to(sprites[0].color[3] * 255, 247) && sprites[0].plain,
              "1002: first update");
    }
    prim->advance(301 * tick, feet);
    check(prim->idle(), "both gone after 300 ticks");
}

void test_swing_and_aura_blade() {
    // 414: the swing glow, two steps a tick on ticks 0..17 (group_a.cpp).
    auto a = make_group_a();
    a->start(start_of(414, 5), [](std::uint32_t) { return 0u; });
    const auto g = a->glow(5, 3.5 * tick); // tick 3
    check(g.flags == body_glow::swing && g.param == 6, "414: param 2 x tick");
    check(a->glow(5, 18.5 * tick).flags == 0, "414: over after 18 ticks");
    check(a->glow(6, 3.5 * tick).flags == 0, "414: own unit only");
    // 367: Aura Blade's blooming bands, 60 ticks, ring_white / ring_yellow, #A4CDFE added on.
    auto e = make_group_e();
    e->start(start_of(564, 9), [](std::uint32_t) { return 0u; }); // a cast aura on the same unit
    e->start(start_of(367, 9), [](std::uint32_t) { return 0u; });
    const PositionOf feet = [](std::uint32_t) { return std::optional<Vec3>{Vec3{0, 0, 0}}; };
    bool white = false, yellow = false, red = false;
    for (int t = 1; t < 60; ++t) {
        std::vector<Mesh> meshes;
        e->meshes(Frame{double(t) * tick, &feet}, meshes);
        for (const auto& m : meshes) {
            if (m.texture == "data/texture/effect/ring_white.tga") white = white || (m.additive && close_to(m.color[0], 0xA4 / 255.0));
            if (m.texture == "data/texture/effect/ring_yellow.tga") yellow = true;
            if (m.texture == "data/texture/effect/ring_red.tga") red = true;
        }
    }
    check(white && yellow, "367: both sets");
    check(red, "367 leaves the cast aura on");
    check(group_e::aura_ticks(367) == 60, "367: 60 ticks");
}

void test_gi_explosion() {
    // 514 (open-midgard behaviour): band 0 on tick 90, start 0: foot 20 - 18 = 2,
    // 21 points 15 degrees apart (20 quads), the middle one 15 high at 50 degrees.
    const auto band = group_i::gi_band(0, 0, 90);
    check(band.size() == 120, "514: 20 quads");
    if (band.size() == 120) {
        check(close_to(band[0][0], 2) && close_to(band[0][1], 0) && close_to(band[0][2], 0), "514: first foot");
        // Quad 10 (points 9 and 10): its third corner is point 10's top.
        const auto& top = band[9 * 6 + 2];
        check(close_to(top[1], 15 * std::sin(50 * 3.14159265 / 180)), "514: full height");
    }
    const auto first = group_i::gi_band(3, 0, 1)[0];
    check(close_to(std::hypot(first[0], first[2]), 18.3), "514: band 3 foot 18.3 on tick 1");
    auto prim = make_group_i([](std::uint32_t) { return 0u; });
    prim->start(start_of(514, 4), nullptr);
    const PositionOf feet = [](std::uint32_t) { return std::optional<Vec3>{Vec3{0, 0, 0}}; };
    std::vector<Mesh> meshes;
    prim->meshes(Frame{9 * tick, &feet}, meshes); // the 10th tick
    check(meshes.size() == 4 && meshes[0].additive && close_to(meshes[0].color[3] * 255, 80) &&
              meshes[0].texture == "data/texture/effect/ring_blue.tga",
          "514: four bands, alpha 8 a tick");
    meshes.clear();
    prim->meshes(Frame{40.5 * tick, &feet}, meshes);
    check(!meshes.empty() && close_to(meshes[0].color[3] * 255, 160), "514: alpha held at 160");
    prim->advance(301 * tick, feet);
    check(prim->idle(), "514: 300 ticks");
}

void test_procedural_handles() {
    // Client batch 11: the IDs the effect table has no rows for that are drawn in code.
    for (const int id : {310, 367, 414, 514, 991, 1002, 417, 425, 431, 1233}) {
        char what[48];
        std::snprintf(what, sizeof what, "ProceduralFx::handles(%d)", id);
        check(ProceduralFx::handles(id), what);
    }
}
} // namespace

int main() {
    test_sprinkle_sand();
    test_square_and_petals();
    test_swing_and_aura_blade();
    test_gi_explosion();
    test_procedural_handles();
    if (failures) {
        std::fprintf(stderr, "%d failure(s)\n", failures);
        return 1;
    }
    std::puts("fx_prims_group_i_test: ok");
    return 0;
}
