// fx-proc group c (fx_prims/group_c.hpp). The expected numbers are those of
// rustnarok-client's own tests (src/fx/prims/souls.rs, sphere.rs, petals.rs,
// songs.rs, transcend.rs, sniper.rs, spears.rs, linker.rs, knight.rs) where it
// has them.
#include "effects/fx_prims/group_c.hpp"

#include <cmath>
#include <cstdio>
#include <optional>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool approx(double a, double b, double eps = 1e-3) { return std::abs(a - b) < eps; }
constexpr double tick = fx_proc::tick_ms;
const auto zero = [](std::uint32_t) { return 0u; };
} // namespace

int main() {
    using namespace fx_proc;
    namespace c = fx_proc::group_c;

    // ---- pure pieces ----
    // tanji.rs bearing: the first whole degree whose cosine is at most x (cos 90 is 6e-17, so +z is 91).
    check(c::bearing(1, 0) == 0 && c::bearing(0, 1) == 91 && c::bearing(-1, 0) == 180 && c::bearing(0, -1) == 269 &&
              c::bearing(0, 0) == 180,
          "bearing");
    {
        const float want[] = {20, 180, 180, 180, 177, 0, 0};
        const std::uint32_t at[] = {1, 9, 10, 30, 31, 90, 91};
        bool ok = true;
        for (int i = 0; i < 7; ++i) ok = ok && c::soul_alpha(at[i]) == want[i];
        check(ok, "souls.rs soul_alpha");
    }
    {
        // souls.rs the_angles_wander_between_random_turning_points (every draw 7).
        std::vector<std::uint32_t> draws;
        const auto seven = [&](std::uint32_t n) { draws.push_back(n); return 7u; };
        const auto one = [&](int g, int t) { draws.clear(); return c::wander(g, t, seven); };
        check(one(0, 0) == std::array<int, 2>{0, 359} && draws.empty(), "wander 0 0");
        check(one(10, 50) == std::array<int, 2>{13, 50} && draws.empty(), "wander up");
        check(one(48, 50) == std::array<int, 2>{51, 7} && draws == std::vector<std::uint32_t>{51}, "wander crossed");
        check(one(358, 359) == std::array<int, 2>{359, 359}, "wander top");
        check(one(359, 359) == std::array<int, 2>{357, 352} && draws == std::vector<std::uint32_t>{357}, "wander back down");
        check(one(50, 10) == std::array<int, 2>{48, 10} && one(11, 10) == std::array<int, 2>{9, 352} &&
                  one(1, 0) == std::array<int, 2>{0, 359},
              "wander down");
    }
    check(c::ribbon_alpha(1) == 2 && c::ribbon_alpha(25) == 50 && c::ribbon_alpha(26) == 50 && c::ribbon_alpha(70) == 50 &&
              c::ribbon_alpha(71) == 48 && c::ribbon_alpha(95) == 0,
          "sphere.rs ribbon_alpha");
    check(c::mote_alpha(1) == 5 && c::mote_alpha(29) == 145 && c::mote_alpha(30) == 143 && c::mote_alpha(101) == 1 &&
              c::mote_alpha(102) == 0,
          "petals.rs mote_alpha");
    check(c::petal_alpha(25) == 50 && c::petal_alpha(70) == 50 && c::petal_alpha(120) == 0 && approx(c::petal_height(91), 4),
          "petals.rs petal_alpha / height");
    check(c::burst_alpha(0, 0, 10, 200, 30, 50) == 10 && c::burst_alpha(19, 0, 10, 200, 30, 50) == 200 &&
              c::burst_alpha(29, 0, 10, 200, 30, 50) == 200 && c::burst_alpha(30, 0, 10, 200, 30, 50) == 190 &&
              c::burst_alpha(48, 0, 10, 200, 30, 50) == 10 && c::burst_alpha(49, 0, 10, 200, 30, 50) == 0,
          "burst.rs alpha");
    check(approx(c::streak_travel(9), 0.825) && approx(c::streak_travel(49), 19.125) && approx(c::streak_travel(19), 3.15),
          "songs.rs streak_travel");
    {
        const float want[] = {47, 53, 51, 43, 45, 53, 51};
        const std::uint32_t at[] = {1, 4, 5, 9, 10, 14, 15};
        bool ok = true;
        for (int i = 0; i < 7; ++i) ok = ok && c::shadow_alpha(at[i]) == want[i];
        check(ok, "transcend.rs shadow_alpha");
    }
    check(approx(c::marionette_width(1), 0.70009, 1e-4) && approx(c::marionette_width(180), 1.273, 0.005) &&
              approx(c::marionette_width(360), 0.7, 1e-4) && c::marionette_alpha(81) == 80,
          "transcend.rs marionette");
    check(approx(c::tube_growth(1), 0.1045) && approx(c::tube_growth(14), 0.9945) && c::tube_growth(15) == 1,
          "transcend.rs tube_growth");
    check(c::elbow_alpha(5) == 40 && c::elbow_alpha(14) == 4 && c::elbow_alpha(15) == 0, "sniper.rs line_alpha elbow");
    check(c::chevron_alpha(1) == 13 && c::chevron_alpha(15) == 195 && c::chevron_alpha(20) == 195 &&
              c::chevron_alpha(21) == 192 && c::chevron_alpha(85) == 0 && c::chevron_alpha(86) == 0,
          "spears.rs chevron_alpha");
    check(c::slash_alpha(2) == 10 && c::slash_alpha(10) == 90 && c::slash_alpha(11) == 85 && c::slash_alpha(27) == 5 &&
              c::slash_alpha(28) == 0,
          "knight.rs slash_alpha");
    check(approx(c::slash_distance(1), 0.8) && approx(c::slash_distance(2), 1.616, 0.01) &&
              approx(c::slash_distance(10), 8.76, 0.01) && approx(c::slash_distance(27), 32.3, 0.1),
          "knight.rs slash_distance");

    // ---- linker.rs discs ----
    {
        const Vec3 feet{100, 3, 100};
        const std::optional<Vec3> target = Vec3{300, 3, 100};
        const auto run = [&](int sense, std::optional<Vec3> aim, int ticks) {
            auto disc = c::make_disc(feet, sense);
            for (int i = 0; i < ticks; ++i) c::disc_step(disc, aim);
            return disc;
        };
        const auto fresh = c::make_disc(feet, 0);
        check(fresh.elements[0].at == Vec3{100, 13, 100} && fresh.elements[3].spin == 3, "disc starts 10 up");
        const auto left = run(0, target, 1), right = run(1, target, 1);
        check(left.heading == 90 && right.heading == 270, "disc launches sideways");
        check(approx(left.elements[0].at[2], 102) && approx(right.elements[0].at[2], 98), "disc moves 2");
        check(run(0, target, 2).elements[0].alpha == 15 && run(0, target, 17).elements[0].alpha == 240 &&
                  run(0, target, 18).elements[0].alpha == 250,
              "disc alpha");
        check(run(0, Vec3{1000, 3, 100}, 6).heading == 85 && run(1, Vec3{1000, 3, 100}, 6).heading == 275, "disc steers");
        const auto a3 = run(0, target, 3), a6 = run(0, target, 6);
        check(a3.elements[0].alpha == 30 && a3.elements[1].alpha == 24 && a3.elements[2].alpha == 0, "disc trail 3");
        check(a6.elements[0].alpha == 75 && a6.elements[1].alpha == 60 && a6.elements[2].alpha == 19, "disc trail 6");
        check(run(0, target, 140).elements[0].alpha == 250 && run(0, target, 141).elements[0].alpha == 245 &&
                  run(0, target, 189).elements[0].alpha == 5 && run(0, target, 190).elements[0].alpha == 0,
              "disc fades");
        check(run(0, std::nullopt, 1).state == c::DiscState::home && run(0, std::nullopt, 50).state == c::DiscState::home &&
                  run(0, std::nullopt, 51).state == c::DiscState::fading,
              "disc goes home");
    }

    const auto no_one = PositionOf([](std::uint32_t) { return std::optional<Vec3>{}; });
    const auto everyone_at = [](Vec3 at) { return PositionOf([at](std::uint32_t) { return std::optional<Vec3>(at); }); };
    const auto meshes_at = [](Prim& prim, double now, const PositionOf& pos) {
        std::vector<Mesh> out;
        const Frame frame{now, &pos};
        prim.meshes(frame, out);
        return out;
    };
    const auto squares_at = [](Prim& prim, double now, const PositionOf& pos) {
        std::vector<Square> out;
        const Frame frame{now, &pos, {1, 0}, 0};
        prim.squares(frame, out);
        return out;
    };

    {
        auto prim = make_group_c(zero);
        for (const int id : {385, 395, 408, 411, 506, 599, 602, 819, 848, 863, 864, 892, 931, 1082, 1206, 1207, 1208, 1210}) {
            check(prim->handles(id), "handles");
        }
        check(!prim->handles(503) && prim->idle(), "not 503; idle at first");
    }

    // ---- 506: Soul Link's soul lights ----
    {
        auto prim = make_group_c(zero);
        const auto at = everyone_at({10, 1, 10});
        prim->start(Start{506, 1, {10, 1, 10}, 0}, zero);
        prim->advance(0, at);  // n = 1: one pair of bands at the mote's place (-30 across, 40 up)
        prim->advance(2 * tick, at);
        const auto dots = squares_at(*prim, 2 * tick, at);
        // Three launches so far (n = 1, 2, 3); the first ran two ticks (alpha 40).
        check(!dots.empty() && dots.size() <= 18, "506 dots");
        const auto& first = dots.front();
        check(approx(first.color[0], 80.0 / 255) && approx(first.color[2], 1) && approx(first.color[3], 40.0 / 255) &&
                  first.additive && first.texture == "data/texture/effect/whitelight.tga",
              "506 soul blue, added on");
        check(approx(first.at[0], 10 - 30, 0.2) && approx(first.at[1], 41, 0.5) && first.corners &&
                  approx((*first.corners)[0][0], -0.7071) && approx((*first.corners)[0][1], -0.7071) &&
                  approx((*first.corners)[3][0], 0.7071) && approx((*first.corners)[3][1], 0.7071),
              "506 at the mote, 1/sqrt2 world units half");
        for (int t = 3; t <= 179 + 101; ++t) prim->advance(t * tick, at);
        check(prim->idle(), "506 ends");
    }

    // ---- 931: Arrullo's pink lights ----
    {
        auto prim = make_group_c(zero);
        const auto at = everyone_at({50, 1, 50});
        prim->start(Start{931, 2, {50, 1, 50}, 0}, zero);
        prim->advance(0, at);
        prim->advance(2 * tick, at);
        const auto dots = squares_at(*prim, 2 * tick, at);
        check(!dots.empty() && approx(dots[0].color[0], 1) && approx(dots[0].color[1], 200.0 / 255), "931 pink dots");
        check(approx(dots[0].at[1], 1 + 25, 1.0), "931 at 25 up");
        for (int t = 3; t <= 501; ++t) prim->advance(t * tick, at);
        check(prim->idle(), "931 ends");
    }

    // ---- 408: Baby's ribbons ----
    {
        auto prim = make_group_c([](std::uint32_t) { return 1u; });
        const Vec3 feet{10, 1, 20};
        const auto at = everyone_at(feet);
        prim->start(Start{408, 1, feet, 0}, zero);
        for (int t = 0; t < 60; ++t) prim->advance(t * tick, at);
        const auto walls = meshes_at(*prim, 59 * tick, at);
        bool ok = walls.size() == 20;
        for (const auto& wall : walls) {
            ok = ok && wall.additive && wall.texture == "data/texture/effect/fire_ivy.bmp" && !wall.corners.empty() &&
                 approx(wall.color[1], 89.0 / 255);
            for (const auto& corner : wall.corners) ok = ok && corner[0] > 0 && corner[0] < 30;
        }
        check(ok, "408 twenty pink ribbons round the feet");
        const auto moved = meshes_at(*prim, 59 * tick, everyone_at({100, 1, 100}));
        check(!moved.empty() && moved[0].corners[0][0] > 80, "408 follows the unit");
        prim->advance(201 * tick, at);
        check(prim->idle(), "408 ends");
    }

    // ---- 411: Lope ----
    {
        auto prim = make_group_c(zero);
        prim->start(Start{411, 1, {10, 1, 20}, 0}, zero);
        prim->advance(34 * tick, no_one);
        check(squares_at(*prim, 34 * tick, no_one).empty(), "411 nothing before tick 35");
        prim->advance(35 * tick, no_one);
        check(squares_at(*prim, 35 * tick, no_one).empty(), "411 made, not yet run");
        prim->advance(36 * tick, no_one);
        const auto squares = squares_at(*prim, 36 * tick, no_one);
        // One tick: the 64 petals at alpha 2; the motes not yet half their size up.
        bool ok = squares.size() == 64;
        for (const auto& s : squares) ok = ok && !s.additive && approx(s.color[3], 2.0 / 255);
        check(ok, "411 64 petals");
        check(squares[0].texture == "data/texture/effect/peong1.tga" && squares[16].texture == "data/texture/effect/peong2.tga" &&
                  squares[32].texture == "data/texture/effect/peong3.tga",
              "411 petal pictures");
        prim->advance(301 * tick, no_one);
        check(prim->idle(), "411 ends");
    }

    // ---- 599 / 602: Shrink and Close Confine ----
    {
        auto prim = make_group_c(zero);
        prim->start(Start{599, 1, {}, 0}, zero);
        prim->start(Start{602, 2, {}, 0}, zero);
        std::vector<int> flashes;
        for (int e = 0; e < 60; ++e) {
            const auto g = prim->glow(1, e * tick);
            if (g.flags) flashes.push_back(e);
        }
        check(flashes == std::vector<int>{6, 8, 10, 12, 14, 16, 18, 20, 22, 24}, "599 flashes");
        const auto g6 = prim->glow(1, 6 * tick);
        check(g6.flags == body_glow::additive && g6.tint && approx((*g6.tint)[2], 0x64 / 255.0), "599 #FAFA64");
        check(prim->glow(2, 6 * tick).flags == 0, "599 only its unit");
        std::vector<int> blinks;
        for (int e = 0; e < 70; ++e) {
            if (prim->glow(2, e * tick).tint) blinks.push_back(e);
        }
        check(!blinks.empty() && blinks.front() == 22 && blinks.back() == 58 && !prim->glow(2, 23 * tick).tint, "602 blinks");
        check(approx((*prim->glow(2, 22 * tick).tint)[1], 0x32 / 255.0), "602 #FA3232");
        prim->advance(300 * tick, everyone_at({}));
        check(prim->idle(), "599 / 602 end");
    }

    // ---- 848 / 864: Adaptation, Eternal Chaos ----
    {
        auto prim = make_group_c(zero);
        const Vec3 feet{10, 1, 10};
        const auto at = everyone_at(feet);
        prim->start(Start{848, 1, feet, 0}, zero);
        const auto g4 = prim->glow(1, 4 * tick), g5 = prim->glow(1, 5 * tick);
        check(g4.flags == body_glow::additive && g4.tint && approx((*g4.tint)[0], 0xB6 / 255.0), "848 violet on 4");
        check(g5.flags == 0 && g5.tint && approx((*g5.tint)[1], 1), "848 white on 5");
        check(!prim->glow(1, 3 * tick).tint && !prim->glow(1, 90 * tick + tick).flags, "848 not on 3 / 91");
        const auto t91 = prim->glow(1, 91 * tick).tint;
        check(t91 && approx((*t91)[0], 0xBE / 255.0) && approx((*t91)[1], 0x61 / 255.0), "848 drifts back");
        check(!prim->glow(1, 120 * tick).tint, "848 white again");
        const auto first = meshes_at(*prim, 0, at);
        check(first.size() == 1 && first[0].corners.size() == 12 && !first[0].additive &&
                  first[0].texture == "data/texture/effect/ac_center2.tga" && approx(first[0].color[2], 1) &&
                  approx(first[0].color[0], 0),
              "848 one streak at tick 0");
        if (first.size() == 1) {
            const auto& v = first[0].corners;
            const double mx = (v[0][0] + v[1][0]) / 2, my = v[0][1] - 3, mz = v[0][2];
            check(approx(mx, 10, 0.01) && approx(mz, 13, 0.01) && approx(my, 1 + 5.015, 0.01), "848 streak place");
        }
        std::size_t ever = 0;
        for (int e = 0; e < 100; ++e) ever = std::max(ever, meshes_at(*prim, e * tick, at).size());
        check(ever <= 26 && ever > 20, "848 up to 26 streaks");
        auto chaos = make_group_c(zero);
        chaos->start(Start{864, 1, {}, 0}, zero);
        const auto top = meshes_at(*chaos, 0, everyone_at({}));
        float highest = -1;
        if (top.size() == 2) for (const auto& corner : top[1].corners) highest = std::max(highest, corner[1]);
        check(top.size() == 2 && highest > 19, "864 a rising and a falling streak");
        chaos->advance(101 * tick, everyone_at({}));
        check(chaos->idle(), "864 ends");
    }

    // ---- 1210 / 819 / 395: the tubes ----
    {
        auto prim = make_group_c(zero);
        // The caster (unit 4) at (100, 0, 0), the target at the origin.
        const auto at = everyone_at({100, 0, 0});
        prim->start(Start{1210, 4, {100, 0, 0}, 0, 0, Vec3{0, 0, 0}}, zero);
        const auto walls = meshes_at(*prim, 0, at);
        check(walls.size() == 2 && walls[0].corners.size() == 60 && walls[0].additive &&
                  walls[0].texture == "data/texture/effect/cloud11.tga",
              "1210 two tubes of 10 quads");
        check(walls.size() == 2 && approx(walls[0].color[0], 1) && approx(walls[0].color[2], 0) &&
                  approx(walls[0].color[3], 47.0 / 255) && approx(walls[1].color[2], 1) && approx(walls[1].color[3], 94.0 / 255),
              "1210 yellow core, blue edge");
        check(walls.size() == 2 && std::abs(walls[0].corners[0][1] - 8) <= 0.4 + 1e-4 && walls[0].corners[0][0] < 1,
              "1210 from the target, 8 up");
        check(meshes_at(*prim, 198 * tick, at).size() == 2 && meshes_at(*prim, 199 * tick, at).empty(), "1210 199 ticks");
        prim->advance(201 * tick, at);
        check(prim->idle(), "1210 ends");

        auto shadow = make_group_c(zero);
        const auto here = everyone_at({0, 0, 0});
        shadow->start(Start{819, 1, {0, 0, 0}, 0, 0, Vec3{20, 0, 0}}, zero);
        shadow->start(Start{819, 1, {0, 0, 0}, 0, 0, Vec3{20, 0, 0}}, zero);
        const auto alpha = [&](int t) { return std::round(meshes_at(*shadow, t * tick, here)[0].color[3] * 255); };
        check(meshes_at(*shadow, 0, here).size() == 2 && alpha(0) == 23 && alpha(3) == 26 && alpha(4) == 25 && alpha(8) == 21,
              "819 pulses, one tube a caster");
        const auto s20 = meshes_at(*shadow, 20 * tick, here);
        check(!s20[0].additive && approx(s20[0].color[0], 50.0 / 255), "819 dark grey, blended");
        check(meshes_at(*shadow, 5000 * tick, here).size() == 2, "819 stays");
        shadow->advance(5000 * tick, here);
        check(shadow->idle(), "819 does not hold the test back");
        group_c_forget_status(*shadow, 1, 121);
        check(meshes_at(*shadow, 5000 * tick, here).size() == 2, "819 not with 121");
        group_c_forget_status(*shadow, 1, 394);
        check(meshes_at(*shadow, 5000 * tick, here).empty(), "819 goes with 394");

        auto marionette = make_group_c(zero);
        marionette->start(Start{395, 1, {0, 0, 0}, 0, 0, Vec3{20, 0, 0}}, zero);
        const auto m = meshes_at(*marionette, 99 * tick, here);
        check(m.size() == 2 && m[0].additive && approx(m[0].color[1], 89.0 / 255) && std::round(m[0].color[3] * 255) == 80 &&
                  std::round(m[1].color[3] * 255) == 160 && m[0].texture == "data/texture/effect/alpha_center.tga",
              "395 pink tube");
        marionette->advance(10 * tick, no_one);
        check(meshes_at(*marionette, 11 * tick, here).empty(), "395 goes with its unit");
    }

    // ---- 1207 / 1208 Kaute (Indulge's glow), 385 Soul Change ----
    {
        auto prim = make_group_c(zero);
        prim->start(Start{1207, 2, {}, 0}, zero);
        const auto g50 = prim->glow(2, 50 * tick), g80 = prim->glow(2, 80 * tick);
        check(g50.flags == body_glow::outline && g50.tint && approx((*g50.tint)[0], 150.0 / 255) &&
                  approx((*g50.tint)[2], 250.0 / 255),
              "1207 outline 50");
        check(g80.tint && approx((*g80.tint)[0], 90.0 / 255) && !prim->glow(2, 49 * tick).flags && !prim->glow(2, 81 * tick).flags,
              "1207 outline 50 to 80");
        // prims.rs kaute_sparks: 5 waves of 3 sparks, 7 copies each, grey 200 (every draw 0), 60 ticks.
        const auto here = everyone_at({0, 0, 0});
        prim->advance(0, here); // lead 1: the first wave has made its first step at once
        std::vector<SpriteDraw> sparks;
        prim->sprites(Frame{0, &here}, sparks);
        check(sparks.size() == 21 && approx(sparks[0].color[0], 200.0 / 255) && approx(sparks[0].color[3], 254.0 / 255) &&
                  approx(sparks[6].scale, 1 - 6.0 / 14) && sparks[0].angle == -89 && sparks[0].sprite.ends_with("particle1"),
              "1207 first wave");
        // A spark on its first step: bulge -2 (out 2), slow 2 - 1/15 back along the line, 10 up.
        check(approx(sparks[0].at[1], 10 + 2 * std::cos(-89 * 3.14159265 / 180)), "1207 spark rises 10");
        prim->advance(10 * tick, here);
        sparks.clear();
        prim->sprites(Frame{10 * tick, &here}, sparks);
        check(sparks.size() == 15 * 7, "1207 all five waves");
        prim->advance(64 * tick, here);
        sparks.clear();
        prim->sprites(Frame{64 * tick, &here}, sparks);
        check(sparks.empty(), "1207 sparks end after 60 ticks");
        check(c::flight_direction(0, -1)[1] == -1 && approx(c::flight_direction(1, 0)[0], std::sin(89 * 3.14159265 / 180)),
              "prims.rs flight_direction");
        prim->start(Start{385, 3, {}, 0}, zero);
        const auto g40 = prim->glow(3, 40 * tick);
        check(g40.flags == body_glow::additive && g40.tint && approx((*g40.tint)[0], 0xC8 / 255.0), "385 gold 40");
        check(!prim->glow(3, 39 * tick).flags && prim->glow(3, 70 * tick).flags && !prim->glow(3, 71 * tick).flags, "385 40 to 70");
        const auto t71 = prim->glow(3, 71 * tick).tint;
        check(t71 && approx((*t71)[0], 0xD0 / 255.0) && approx((*t71)[1], 0x9E / 255.0), "385 fades back");
    }

    // ---- 892 Crescent Elbow ----
    {
        auto prim = make_group_c(zero);
        const auto at = everyone_at({0, 0, 0});
        prim->start(Start{892, 1, {0, 0, 0}, 0, 0, Vec3{100, 0, 0}}, zero);
        prim->advance(0, at);
        prim->advance(tick, at);
        // Every draw 0: no wait; the first prim's elements show from tick 0, the second's from tick 1.
        const auto walls = meshes_at(*prim, tick, at);
        check(walls.size() == 16 && walls[0].texture == "data/texture/effect/cloud11.tga" && !walls[0].additive &&
                  walls[1].additive && walls[0].corners.size() == 30,
              "892 eight lines of two tubes");
        check(approx(walls[0].color[2], 1) && approx(walls[0].color[0], 55.0 / 255) && approx(walls[0].color[3], 16.0 / 255),
              "892 blue, alpha 8 a tick");
        check(meshes_at(*prim, 14 * tick, at).size() == 8 && meshes_at(*prim, 15 * tick, at).empty(), "892 14 ticks");
        prim->advance(201 * tick, at);
        check(prim->idle(), "892 ends");
    }

    // ---- 863 Great Echo ----
    {
        auto prim = make_group_c(zero);
        prim->start(Start{863, 1, {10, 1, 10}, 0, 0, Vec3{110, 1, 10}}, zero);
        const auto walls = meshes_at(*prim, 14 * tick, no_one);
        check(walls.size() == 2 && !walls[0].additive && walls[1].additive && walls[0].corners.size() == 6 &&
                  walls[0].texture == "data/texture/effect/line3.tga",
              "863 two passes of two wedges");
        if (walls.size() == 2) {
            bool flat = true;
            for (const auto& corner : walls[0].corners) flat = flat && approx(corner[1], 7);
            const auto& tip = walls[1].corners[5];
            const auto& side = walls[1].corners[4];
            check(flat && approx(tip[0] - 10, 45.32, 0.05) && approx(tip[2] - 10, 21.13, 0.05) &&
                      approx(side[0] - 10, 47.4, 0.1) && approx(side[2] - 10, 16.6, 0.1),
                  "863 tip and side");
            check(std::round(walls[0].color[3] * 255) == 48 && std::round(walls[1].color[3] * 255) == 195, "863 alphas");
        }
        prim->advance(87 * tick, no_one);
        check(prim->idle(), "863 ends");
    }

    // ---- 1206 Eswhoo's discs ----
    {
        auto prim = make_group_c(zero);
        prim->start(Start{1206, 1, {100, 3, 100}, 0, 0, Vec3{300, 3, 100}}, zero);
        prim->advance(0, no_one);
        check(meshes_at(*prim, 0, no_one).empty(), "1206 nothing at first");
        prim->advance(30 * tick, no_one);
        const auto walls = meshes_at(*prim, 30 * tick, no_one);
        bool ok = !walls.empty();
        for (const auto& wall : walls) {
            ok = ok && !wall.additive && wall.corners.size() == 6 && approx(wall.color[0], 70.0 / 255) &&
                 wall.texture == "data/texture/effect/270바람.tga";
        }
        check(ok, "1206 dark grey blended squares");
        prim->advance(201 * tick, no_one);
        check(prim->idle(), "1206 ends");
    }

    // ---- 1082 Xeno Slasher ----
    {
        auto prim = make_group_c(zero);
        std::vector<std::uint32_t> draws{0, 1, 2, 4, 0, 0, 0, 0};
        std::size_t next = 0;
        prim->start(Start{1082, 2, {10, 1, 10}, 0, 0, Vec3{30, 1, 10}}, [&](std::uint32_t) { return draws[next++]; });
        const auto count = [&](int t) { return meshes_at(*prim, t * tick, no_one).size(); };
        check(count(25) == 0 && count(26) == 1 && count(29) == 4 && count(51) == 4 && count(54) == 1 && count(55) == 0,
              "1082 slashes seen on 29 - k to 54 - k");
        const auto wall = meshes_at(*prim, 29 * tick, no_one)[0];
        check(wall.texture == "data/texture/effect/purpleslash.tga" && !wall.additive && approx(wall.color[1], 1) &&
                  approx(wall.color[0], 0) && approx(wall.corners[0][1], 11) && approx(wall.corners[0][3], 0) &&
                  approx(wall.corners[0][4], 1),
              "1082 green flat square");
        const auto g = prim->glow(2, 10 * tick);
        check(g.flags == body_glow::additive && g.tint && approx((*g.tint)[1], 1) && !prim->glow(2, 11 * tick).flags,
              "1082 caster green 0 to 10");
        prim->advance(61 * tick, no_one);
        check(prim->idle(), "1082 ends");
    }

    {
        auto prim = make_group_c(zero);
        prim->start(Start{408, 1, {}, 0}, zero);
        prim->start(Start{863, 1, {}, 0}, zero);
        prim->clear();
        check(prim->idle(), "clear");
    }

    if (failures) std::fprintf(stderr, "%d failure(s)\n", failures);
    return failures ? 1 : 0;
}
