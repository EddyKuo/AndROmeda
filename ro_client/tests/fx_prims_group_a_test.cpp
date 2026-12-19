// fx-proc group a (fx_prims/group_a.hpp): the expected numbers are those of
// rustnarok-client's own tests in src/fx/prims/brawl.rs and kicks.rs where it
// has them.
#include "effects/fx_prims/group_a.hpp"

#include <cmath>
#include <cstdio>
#include <string>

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
constexpr double t0 = 1000;

using namespace fx_proc;

const auto zero = [](std::uint32_t) { return std::uint32_t(0); };

std::vector<Mesh> meshes(const Prim& prim, double now, const PositionOf& position_of) {
    std::vector<Mesh> out;
    const Frame frame{now, &position_of, {1, 0}, 0};
    prim.meshes(frame, out);
    return out;
}

std::size_t count(const std::vector<Mesh>& out, const std::string& texture) {
    std::size_t n = 0;
    for (const auto& mesh : out) n += mesh.texture == texture;
    return n;
}

Start start(int id, std::uint32_t unit, Vec3 at, double now = t0) {
    Start s;
    s.id = id;
    s.unit = unit;
    s.at = at;
    s.now_ms = now;
    return s;
}
} // namespace

int main() {
    const PositionOf nowhere = [](std::uint32_t) -> std::optional<Vec3> { return std::nullopt; };

    {
        const auto prim = make_group_a();
        for (const int id : {330, 429, 431, 435, 439, 442, 443, 460, 461, 548, 623, 894}) check(prim->handles(id), "handles");
        for (const int id : {458, 466, 744}) check(prim->handles(id), "handles (fx-rest)");
        for (const int id : {425, 886, 430}) check(!prim->handles(id), "not handled");
        check(prim->idle(), "idle at first");
    }
    // tanji.rs bearing; brawl.rs hop_state and the alphas.
    check(group_a::bearing(1, 0) == 0 && group_a::bearing(0, 1) == 91 && group_a::bearing(0, -1) == 269 &&
              group_a::bearing(-1, 0) == 180 && group_a::bearing(0, 0) == 180,
          "bearing");
    check(group_a::hop_state(23) == std::pair{4.0f, 1u} && group_a::hop_state(45) == std::pair{0.0f, 2u} &&
              group_a::hop_state(68) == std::pair{4.0f, 3u},
          "hop_state");
    check(group_a::tornado_alpha(1) == 1 && group_a::tornado_alpha(40) == 40 && group_a::tornado_alpha(60) == 40 &&
              group_a::tornado_alpha(61) == 39 && group_a::tornado_alpha(99) == 1,
          "tornado_alpha");
    check(group_a::wisp_alpha(11) == 11 && group_a::wisp_alpha(50) == 11 && group_a::wisp_alpha(51) == 10 &&
              group_a::wisp_alpha(61) == 0,
          "wisp_alpha");
    check(group_a::strip_alpha(10) == 120 && group_a::strip_alpha(20) == 120 && group_a::strip_alpha(21) == 116 &&
              group_a::strip_alpha(50) == 0,
          "strip_alpha");
    check(group_a::gold_alpha(1) == 20 && group_a::gold_alpha(10) == 200 && group_a::gold_alpha(21) == 198 &&
              group_a::gold_alpha(120) == 0,
          "gold_alpha");
    check(approx(group_a::disc_half(1), 0.9 * 15 * 1.07) && group_a::disc_alpha(6, 1) == 6 && group_a::disc_alpha(6, 10) == 60 &&
              group_a::disc_alpha(6, 11) == 59 && group_a::disc_alpha(6, 69) == 1 && group_a::disc_alpha(6, 70) == 0,
          "disc_alpha");
    check(group_a::line_alpha(245, 35) == 245 && group_a::line_alpha(245, 36) == 240 && group_a::line_alpha(245, 84) == 0,
          "line_alpha");
    check(group_a::print_alpha(1) == 149 && group_a::print_alpha(2) == 149 && group_a::print_alpha(3) == 148 &&
              group_a::print_alpha(299) == 0,
          "print_alpha");

    // 330 Storm Blast (brawl.rs storm_blast_hops_16_lines_away): white tubes
    // added on, the last prim gone at tick 62.
    {
        auto prim = make_group_a();
        prim->start(start(330, 1, {10, 1, 10}), zero);
        prim->advance(t0, nowhere);
        const auto first = meshes(*prim, t0, nowhere);
        bool all_white = !first.empty();
        for (const auto& mesh : first) all_white = all_white && mesh.texture == "data/texture/effect/white02.bmp" && mesh.additive;
        check(all_white, "330 white tubes");
        // Age 30: segment 3 at alpha 110 in (255, 200, 31).
        bool third = false;
        for (const auto& mesh : meshes(*prim, t0 + tick * 29, nowhere))
            third = third || (approx(mesh.color[1], 200.0 / 255) && approx(mesh.color[2], 31.0 / 255) && approx(mesh.color[3], 110.0 / 255) &&
                              mesh.corners.size() % 18 == 0);
        check(third, "330 segment 3");
        check(!meshes(*prim, t0 + tick * 58, nowhere).empty() && meshes(*prim, t0 + tick * 62, nowhere).empty(), "330 ends at 62");
        prim->advance(t0 + tick * 101, nowhere);
        check(prim->idle(), "330 idle");
    }

    // 431 Hit Line (kicks.rs each_segment_is_two_tubes_grey_and_blue).
    {
        auto prim = make_group_a();
        const PositionOf feet = [](std::uint32_t) -> std::optional<Vec3> { return Vec3{10, 1, 10}; };
        prim->start(start(431, 1, {10, 1, 10}), zero);
        for (int t = 0; t <= 10; ++t) prim->advance(t0 + tick * t, feet);
        check(meshes(*prim, t0 + tick * 10, feet).empty(), "431 waits 30 ticks");
        for (int t = 11; t <= 40; ++t) prim->advance(t0 + tick * t, feet);
        const auto out = meshes(*prim, t0 + tick * 40, feet);
        check(!out.empty() && out[0].additive && approx(out[0].color[0], 135.0 / 255) && approx(out[0].color[2], 135.0 / 255),
              "431 grey 105 + 30");
        bool blue = false;
        for (const auto& mesh : out)
            blue = blue || (mesh.color[0] == 0 && mesh.color[2] == 1 && approx(mesh.color[3] * 255, std::floor(out[0].color[3] * 255 / 2)));
        check(blue, "431 blue glow at half");
        bool inside = true;
        for (const auto& mesh : out)
            for (const auto& c : mesh.corners) inside = inside && c[0] < 40;
        check(inside, "431 over the target");
        prim->advance(t0 + tick * 300, feet);
        check(prim->idle(), "431 idle");
        // 429: nothing before tick 6.
        auto turn = make_group_a();
        turn->start(start(429, 1, {10, 1, 10}), zero);
        for (int t = 0; t <= 5; ++t) turn->advance(t0 + tick * t, feet);
        check(meshes(*turn, t0 + tick * 5, feet).empty(), "429 starts at 6");
        for (int t = 6; t <= 10; ++t) turn->advance(t0 + tick * t, feet);
        check(!meshes(*turn, t0 + tick * 10, feet).empty(), "429 drawn");
    }

    // 442 / 443 Running (kicks.rs running_leaves_footprints..., running_stops_with_eight_fins).
    {
        auto prim = make_group_a();
        double x = 0;
        const PositionOf moving = [&x](std::uint32_t) -> std::optional<Vec3> { return Vec3{float(x), 0, 0}; };
        prim->start(start(442, 1, {0, 0, 0}), zero);
        prim->start(start(442, 1, {0, 0, 0}), zero); // no second start
        for (int t = 0; t <= 40; ++t) {
            x = t;
            prim->advance(t0 + tick * t, moving);
        }
        const auto out = meshes(*prim, t0 + tick * 40, moving);
        std::string order;
        for (const auto& mesh : out) order += mesh.texture == "data/texture/effect/foot_r2.tga" ? 'R' : mesh.texture == "data/texture/effect/foot_l2.tga" ? 'L' : '?';
        check(order == "RLRLR", "442 prints 448, 447, 448, 447, 448");
        check(out.size() == 5 && out[0].corners.size() == 12 && !out[0].additive && approx(out[0].corners[0][1], 0.2), "442 print twice, 0.2 up");
        // The status on, then the use is the stop: eight fins.
        prim->start(start(443, 1, {0, 0, 0}, t0 + tick * 41), zero);
        const double stop = t0 + tick * 50;
        const PositionOf feet = [](std::uint32_t) -> std::optional<Vec3> { return Vec3{10, 1, 20}; };
        prim->start(start(442, 1, {10, 1, 20}, stop), zero);
        for (int t = 0; t <= 9; ++t) prim->advance(stop + tick * t, feet);
        std::size_t fins = 0;
        bool alphas = true;
        for (const auto& mesh : meshes(*prim, stop + tick * 9, feet)) {
            if (mesh.texture != "data/texture/effect/magic_blue.tga") continue;
            ++fins;
            alphas = alphas && mesh.additive &&
                     ((approx(mesh.color[3] * 255, 7) && mesh.corners.size() == 8 * 2 * 6) || (approx(mesh.color[3] * 255, 23) && mesh.corners.size() == 8 * 6));
        }
        check(fins == 2 && alphas, "442 stop fins 7, 23, 7");
        prim->advance(stop + tick * 400, feet);
        check(prim->idle(), "442 idle after the prints");
    }

    // 435 Windmill (brawl.rs windmill_spins_the_caster_in_a_tornado).
    {
        auto prim = make_group_a();
        prim->start(start(435, 1, {10, 1, 10}), zero);
        prim->advance(t0, nowhere);
        const auto out = meshes(*prim, t0, nowhere);
        check(count(out, "data/texture/effect/storm2.tga") == 1 && count(out, "data/texture/effect/cloud11.tga") == 8, "435 squares and wisps");
        bool additive = true;
        for (const auto& mesh : out) additive = additive && mesh.additive;
        check(additive && out[0].corners.size() == 60 && approx(out[0].color[2], 1) && approx(out[0].color[0], 50.0 / 255), "435 blue added on");
        check(count(meshes(*prim, t0 + tick * 60, nowhere), "data/texture/effect/cloud11.tga") == 0, "435 wisps gone at 60");
        check(count(meshes(*prim, t0 + tick * 98, nowhere), "data/texture/effect/storm2.tga") == 1 && meshes(*prim, t0 + tick * 99, nowhere).empty(),
              "435 ends at 99");
    }
    // 461 Seven Wind replaces the unit's last; 460 Hurricane Rage does not start twice.
    {
        auto prim = make_group_a();
        prim->start(start(461, 1, {0, 0, 0}), zero);
        prim->start(start(461, 1, {0, 0, 0}, t0 + tick), zero);
        auto out = meshes(*prim, t0 + tick, nowhere);
        check(count(out, "data/texture/effect/storm2.tga") == 1 && !out[0].additive && approx(out[0].color[0], 130.0 / 255), "461 one blended funnel");
        prim->clear();
        check(prim->idle(), "clear");
        prim->start(start(460, 2, {0, 0, 0}), zero);
        prim->start(start(460, 2, {0, 0, 0}, t0 + tick * 5), zero);
        out = meshes(*prim, t0 + tick * 5, nowhere);
        check(count(out, "data/texture/effect/storm2.tga") == 1 && !out[0].additive && out[0].color[0] == 1, "460 one white funnel");
        prim->start(start(460, 2, {0, 0, 0}, t0 + tick * 101), zero);
        prim->advance(t0 + tick * 101, nowhere);
        check(count(meshes(*prim, t0 + tick * 101, nowhere), "data/texture/effect/storm2.tga") == 1, "460 again after its life");
    }

    // 439 Dark Illusion (brawl.rs dark_illusion_races_32_pale_lines).
    {
        auto prim = make_group_a();
        auto s = start(439, 1, {10, 1, 10});
        s.target = Vec3{50, 1, 10};
        prim->start(s, zero);
        const auto out = meshes(*prim, t0, nowhere);
        check(out.size() == 1 && out[0].texture == "data/texture/effect/line3.tga" && !out[0].additive && out[0].corners.size() == 192,
              "439 one blended mesh");
        if (!out.empty()) {
            const auto& c = out[0].corners[0];
            check(approx(c[1], 7) && approx(c[0], 10 - 78.5) && approx(c[2], 25 - 0.3) && approx(out[0].color[3] * 255, 12), "439 first strip");
        }
        check(!meshes(*prim, t0 + tick * 48, nowhere).empty() && meshes(*prim, t0 + tick * 49, nowhere).empty(), "439 ends at 49");
        // No target: the facing (90, east) gives the same way.
        auto facing = make_group_a();
        auto f = start(439, 1, {10, 1, 10});
        f.facing = 90;
        facing->start(f, zero);
        const auto same = meshes(*facing, t0, nowhere);
        check(same.size() == 1 && approx(same[0].corners[0][0], 10 - 78.5) && approx(same[0].corners[0][2], 25 - 0.3), "439 by facing");
    }
    // 623 Piercing Shot (brawl.rs piercing_shot_sends_32_pale_green_lines_along_the_shot).
    {
        auto prim = make_group_a();
        auto s = start(623, 1, {10, 1, 10});
        s.target = Vec3{50, 1, 10};
        prim->start(s, zero);
        const auto out = meshes(*prim, t0, nowhere);
        check(out.size() == 1 && out[0].texture == "data/texture/effect/line3y.tga" && !out[0].additive &&
                  approx(out[0].color[0], 225.0 / 255) && out[0].color[1] == 1 && approx(out[0].color[3] * 255, 20),
              "623 pale green");
        check(!meshes(*prim, t0 + tick * 118, nowhere).empty() && meshes(*prim, t0 + tick * 120, nowhere).empty(), "623 ends at 119");
        prim->advance(t0 + tick * 122, nowhere);
        check(prim->idle(), "623 idle");
    }

    // 894 Hesperus Lit's disc under the unit.
    {
        auto prim = make_group_a();
        const PositionOf feet = [](std::uint32_t) -> std::optional<Vec3> { return Vec3{3, 2, 4}; };
        prim->start(start(894, 1, {0, 0, 0}), zero);
        prim->advance(t0, feet);
        const auto out = meshes(*prim, t0, feet);
        check(out.size() == 1 && out[0].additive && out[0].texture == "data/texture/effect/explosive_1_128.bmp" &&
                  approx(out[0].corners[0][0], 3 + group_a::disc_half(1)) && approx(out[0].corners[0][1], 7) &&
                  approx(out[0].color[3] * 255, 6),
              "894 disc");
        check(!meshes(*prim, t0 + tick * 68, feet).empty() && meshes(*prim, t0 + tick * 69, feet).empty(), "894 ends after 69");
        prim->advance(t0 + tick * 5, nowhere);
        check(prim->idle(), "894 goes with its unit");
    }

    // 548 Sky Net Blow's red flash (brawl.rs sky_net_blow_flashes_red...).
    {
        auto prim = make_group_a();
        prim->start(start(548, 1, {0, 0, 0}), zero);
        const int ticks[] = {0, 1, 3, 4, 6, 7, 10, 16};
        const std::uint32_t want[] = {0, 45, 135, 160, 160, 150, 105, 15};
        bool ok = true;
        for (int i = 0; i < 8; ++i) {
            const auto glow = prim->glow(1, t0 + tick * ticks[i]);
            ok = ok && glow.flags == body_glow::red && glow.param == want[i];
        }
        check(ok, "548 red alphas");
        check(prim->glow(1, t0 + tick * 17).flags == 0 && prim->glow(2, t0 + tick * 3).flags == 0, "548 ends at 17, own unit");
    }

    if (failures == 0) std::printf("fx_prims group a: all passed\n");
    return failures ? 1 : 0;
}
