// fx-proc group h test (Reverberation, 1569 and 1594): numbers from
// rustnarok-client's own tests: src/fx/prims/holes.rs line 459 and 476,
// notes.rs line 525 and 547, crowds.rs line 477.
#include "effects/fx_prims/group_h.hpp"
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
bool approx(float got, float want, float eps = 1e-4f) { return std::fabs(got - want) < eps; }

using namespace fx_proc;

std::size_t meshes_at(Prim& prim, double tick) {
    Frame frame;
    frame.now_ms = tick * tick_ms;
    std::vector<Mesh> out;
    prim.meshes(frame, out);
    return out.size();
}
} // namespace

int main() {
    // holes.rs line 459: band 0 at n = 1, 9, 10, 14, 15, 29.
    const auto first = [](std::uint32_t n) { return group_h::reverb_bands(n - 1)[0]; };
    const std::uint32_t ns[] = {1, 9, 10, 14, 15, 29};
    const int alphas[] = {24, 216, 216, 216, 201, 24};
    for (int i = 0; i < 6; ++i) check(first(ns[i]).alpha == alphas[i], "ring alpha");
    check(first(14).radius == 7.0f && first(15).radius == 7.5f && first(29).radius == 0.0f, "ring radius");
    const auto second = [](std::uint32_t n) { return group_h::reverb_bands(28 + n)[0]; };
    check(second(9).alpha == 240 && second(9).age == 9, "second cycle 240 at age 9");
    check(second(30).age == 30 && second(31).age == 0, "second cycle restarts at 31");
    check(group_h::reverb_bands(120)[0].active && !group_h::reverb_bands(121)[0].active, "band 0 ends at 121");
    check(group_h::reverb_bands(130)[1].active && !group_h::reverb_bands(131)[1].active, "band 1 ends at 131");
    check(group_h::reverb_bands(140)[2].active && !group_h::reverb_bands(141)[2].active, "band 2 ends at 141");

    // notes.rs line 465 (notes_steer_toward_random_targets).
    check(group_h::steer(10, 10, 2) == std::pair{8, true}, "steer 10 10");
    check(group_h::steer(0, 100, 2) == std::pair{2, false}, "steer 0 100");
    check(group_h::steer(359, 10, 2) == std::pair{361, true}, "steer 359 10");
    check(group_h::steer(100, 90, 2) == std::pair{98, false}, "steer 100 90");
    check(group_h::steer(10, 350, 2) == std::pair{8, false}, "steer 10 350");
    check(group_h::steer(-9, 350, 2) == std::pair{-11, true}, "steer -9 350");

    // crowds.rs: the note's spin and bob, 5 and 1 degrees a tick.
    const auto [sigma, tau] = group_h::note_phase(358, 3);
    check(approx(sigma, 15) && approx(tau, 1), "note phase");
    check(approx(group_h::note_half(90), 6.3f) && approx(group_h::note_height(90), 3), "note half and height");

    // holes.rs line 476: one ring mesh at tick 12, a second from tick 100;
    // the first ends at 141, the effect's end cuts the second at 150.
    auto prim = make_group_h([](std::uint32_t) { return 0u; });
    check(prim->handles(1569) && prim->handles(1594) && !prim->handles(1593), "handles 1569, 1594");
    Start s;
    s.id = 1569;
    s.unit = 0;
    s.at = {10, 1, 10};
    s.now_ms = 0;
    prim->start(s, [](std::uint32_t) { return 0u; });
    {
        Frame frame;
        frame.now_ms = 12 * tick_ms;
        std::vector<Mesh> out;
        prim->meshes(frame, out);
        check(out.size() == 1 && out[0].additive && out[0].texture == "data/texture/effect/ring_white.tga", "violet ring at 12");
        check(!out.empty() && !out[0].colors.empty() && approx(out[0].colors[0][0], 108.0f / 255) &&
                  approx(out[0].colors[0][1], 26.0f / 255) && approx(out[0].colors[0][2], 1),
              "#6C1AFF");
    }
    check(meshes_at(*prim, 99) == 1 && meshes_at(*prim, 100) == 2, "second triple at 100");
    prim->advance(120 * tick_ms, {});
    check(meshes_at(*prim, 140) == 2 && meshes_at(*prim, 141) == 1, "first triple ends at 141");
    check(meshes_at(*prim, 149) == 1 && meshes_at(*prim, 150) == 0, "cut at 150");

    // crowds.rs line 477: the white note, added on at 120 with four copies at
    // 60 (0.2 along x and z), lasting 150 ticks.
    {
        Frame frame;
        frame.now_ms = 10 * tick_ms;
        std::vector<Square> out;
        prim->squares(frame, out);
        check(out.size() == 5, "five note layers");
        check(out.size() == 5 && out[0].additive && approx(out[0].color[3], 120.0f / 255) && approx(out[1].color[3], 60.0f / 255) &&
                  approx(out[1].at[0] - out[0].at[0], 0.2f) && approx(out[3].at[2] - out[0].at[2], 0.2f),
              "note layers");
    }
    prim->advance(151 * tick_ms, {});
    check(prim->idle(), "all gone after 150");

    // notes.rs line 547: two prims of four bands at tick 0, six draws a band
    // (R(21), R(41), four R(360)); six prims after tick 20.
    std::vector<std::uint32_t> draws;
    auto notes = make_group_h([&](std::uint32_t n) {
        draws.push_back(n);
        return 0u;
    });
    Start n;
    n.id = 1594;
    n.unit = 2;
    n.at = {5, 1, 5};
    n.now_ms = 0;
    notes->start(n, [](std::uint32_t) { return 0u; });
    const PositionOf position_of = [](std::uint32_t) { return std::optional<Vec3>{Vec3{5, 1, 5}}; };
    notes->advance(0, position_of);
    bool order = draws.size() == 48;
    for (std::size_t i = 0; order && i < draws.size(); i += 6) {
        order = draws[i] == 21 && draws[i + 1] == 41 && draws[i + 2] == 360 && draws[i + 3] == 360 && draws[i + 4] == 360 &&
                draws[i + 5] == 360;
    }
    check(order, "48 draws in order");
    // notes.rs line 525: at n = 1 only note 1 of each band, white, added on,
    // alpha 25, mirrored (corner (0,0) on the right), half 1.0 x 7 px.
    notes->advance(1 * tick_ms, position_of);
    {
        Frame frame;
        frame.now_ms = 1 * tick_ms;
        std::vector<Square> out;
        notes->squares(frame, out);
        check(out.size() == 2 * 4, "eight notes drawn");
        bool all = !out.empty();
        for (const auto& sq : out) all = all && sq.additive && sq.on_top && approx(sq.color[3], 25.0f / 255) && sq.corners;
        check(all, "white, added on, alpha 25, over everything");
        check(!out.empty() && out[0].corners && (*out[0].corners)[0][0] > 0, "mirrored");
        check(!out.empty() && out[0].corners && approx((*out[0].corners)[0][0] - (*out[0].corners)[1][0], std::sqrt(2.0f)),
              "side sqrt 2 units at size 1");
        // yaw 0 steers to 358 first, pitch 180 to 179: x +0.4 cos 358, up 0.4 sin 179.
        check(!out.empty() && approx(out[0].at[0], 5 + 0.4f, 1e-3f) && approx(out[0].at[1], 1 + 5, 1e-2f), "drifted 0.4 along x");
    }
    notes->advance(20 * tick_ms, position_of);
    {
        Frame frame;
        frame.now_ms = 20 * tick_ms;
        std::vector<Square> out;
        notes->squares(frame, out);
        // Six prims; the third wave's (made at tick 20, not stepped yet, alpha 0) draws nothing.
        check(out.size() == 4 * 4, "six prims after tick 20, four drawn");
    }

    if (failures == 0) std::printf("fx_prims_group_h_test: ok\n");
    return failures == 0 ? 0 : 1;
}
