// fx-proc group b: the expected numbers are those of rustnarok-client's own
// tests (src/fx/prims/guard.rs, circle.rs, radar.rs, mechanic.rs, walls.rs,
// first.rs) where it has them.
#include "effects/fx_prims/group_b.hpp"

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
// first.rs tests near (line 1149): 0.01.
bool approx_ring(double a, double b) { return std::abs(a - b) < 0.01; }
constexpr double tick = fx_proc::tick_ms;
const auto zero = [](std::uint32_t) { return 0u; };

using namespace fx_proc;

std::unique_ptr<Prim> group() { return make_group_b(zero); }

Start start_of(int id, std::uint32_t unit, Vec3 at = {}, float facing = 0) {
    Start s;
    s.id = id;
    s.unit = unit;
    s.at = at;
    s.now_ms = 0;
    s.facing = facing;
    return s;
}

std::vector<Mesh> meshes_at(const Prim& prim, double now, const PositionOf& position_of) {
    std::vector<Mesh> out;
    prim.meshes(Frame{now, &position_of}, out);
    return out;
}

std::vector<Square> squares_at(const Prim& prim, double now, const PositionOf& position_of) {
    std::vector<Square> out;
    prim.squares(Frame{now, &position_of}, out);
    return out;
}

std::size_t corners_of(const std::vector<Mesh>& meshes) {
    std::size_t n = 0;
    for (const auto& m : meshes) n += m.corners.size();
    return n;
}
} // namespace

int main() {
    using namespace fx_proc::group_b;
    const PositionOf origin = [](std::uint32_t) { return std::optional<Vec3>(Vec3{0, 0, 0}); };
    const PositionOf nowhere = [](std::uint32_t) { return std::optional<Vec3>(); };

    // Handles exactly the group's IDs.
    {
        auto g = group();
        for (int id : {495, 725, 755, 770, 777, 778, 779, 781, 782, 786, 788, 789, 794, 820, 940, 1032, 1600}) {
            check(g->handles(id), "handles");
        }
        check(!g->handles(538) && !g->handles(768) && !g->handles(505) && !g->handles(521), "not the flickers ported elsewhere");
        check(g->idle(), "idle at first");
    }

    // guard.rs preserve test: dome alpha, grow, turn.
    check(dome_alpha(1) == 20 && dome_alpha(5) == 100 && dome_alpha(26) == 100 && dome_alpha(27) == 94 &&
              dome_alpha(42) == 4 && dome_alpha(43) == 0,
          "dome_alpha");
    check(approx(dome_grow(27), 0.1) && approx(dome_grow(42), 1.6), "dome_grow");
    check(dome_turn(90.4f, 1) == 0 && dome_turn(90.4f, 2) == 10 && dome_turn(90.4f, 4) == 30, "dome_turn");

    // guard.rs max_pain_stands_anti_magic_s_dome_in_red_orange.
    {
        auto g = group();
        g->start(start_of(1032, 1, {}, 90.4f), zero);
        const auto first = meshes_at(*g, 0, origin);
        check(first.size() == 3 && first[0].texture == "data/texture/effect/guardK.tga" &&
                  first[1].texture == "data/texture/effect/guardK.tga" && first[2].texture == "data/texture/effect/guardK2.tga",
              "max pain textures");
        check(first.size() == 3 && first[0].additive && first[1].additive && !first[2].additive, "max pain additive");
        check(corners_of(first) == 45 * 6, "max pain 45 quads");
        bool red = true;
        for (const auto& m : first) red = red && m.color[0] == 1 && m.color[1] == 100.0f / 255 && m.color[2] == 0;
        check(red, "max pain #FF6400");
        const auto alpha = [&](int t) { return std::round(meshes_at(*g, t * tick, origin)[0].color[3] * 255); };
        check(alpha(0) == 20 && alpha(4) == 100 && alpha(25) == 100 && alpha(26) == 94 && alpha(41) == 4, "max pain alpha");
        check(meshes_at(*g, 42 * tick, origin).empty(), "max pain gone at 43");
        // No spin: the same tiles at ticks 1 and 20.
        const auto a = meshes_at(*g, 1 * tick, origin)[0].corners[0], b = meshes_at(*g, 20 * tick, origin)[0].corners[0];
        check(a[0] == b[0] && a[1] == b[1] && a[2] == b[2], "max pain does not spin");
        const PositionOf moved = [](std::uint32_t) { return std::optional<Vec3>(Vec3{5, 0, 5}); };
        check(approx(meshes_at(*g, 0, moved)[0].corners[0][0] - first[0].corners[0][0], 5), "max pain follows the unit");
        check(meshes_at(*g, 0, nowhere).empty(), "max pain without its unit");
        g->advance(0, nowhere);
        check(g->idle(), "max pain dropped with its unit");
    }

    // guard.rs relieve_stands_anti_magic_s_dome_in_blue_all_added_on.
    {
        auto g = group();
        g->start(start_of(1600, 1, {}, 90.4f), zero);
        const auto first = meshes_at(*g, 0, origin);
        bool ok = first.size() == 3;
        for (const auto& m : first) {
            ok = ok && m.texture == "data/texture/effect/guardK.tga" && m.additive && m.color[0] == 100.0f / 255 &&
                 m.color[2] == 1;
        }
        check(ok && corners_of(first) == 45 * 6, "relieve: guardK thrice, added on, #6464FF");
    }

    // guard.rs neutral_barrier_uses_a_holier_tile_and_a_yellow_strobe_and_analyze_strobes_white.
    {
        auto g = group();
        g->start(start_of(782, 1, {}, 90.4f), zero);
        g->start(start_of(786, 2), zero);
        const auto walls = meshes_at(*g, 0, origin);
        check(walls.size() == 3 && walls[0].texture == "data/texture/effect/성체강복.tga" &&
                  walls[1].texture == "data/texture/effect/성체강복.tga" && walls[2].texture == "data/texture/effect/a01.bmp",
              "neutral barrier tiles");
        check(walls.size() == 3 && walls[0].corners.size() == 90 && walls[2].corners.size() == 90, "15 tiles a shell");
        // Neutral Barrier's dome spins: tick 1 and 20 differ.
        check(meshes_at(*g, tick, origin)[0].corners[0] != meshes_at(*g, 20 * tick, origin)[0].corners[0], "preserve dome spins");
        const auto yellow = [&](int t) { return g->glow(1, t * tick); };
        check(yellow(9).flags == 0 && !yellow(9).tint, "yellow off on 9");
        check(yellow(10).flags == body_glow::additive && yellow(10).tint &&
                  approx((*yellow(10).tint)[0], 0xFA / 255.0) && (*yellow(10).tint)[2] == 0,
              "yellow on 10");
        check(yellow(11).flags == 0 && yellow(11).tint && (*yellow(11).tint)[2] == 1, "white on 11");
        const auto white = [&](int t) { return g->glow(2, t * tick); };
        check(white(9).flags == 0 && white(10).flags == body_glow::additive && white(90).flags == body_glow::additive &&
                  white(91).flags == 0,
              "analyze strobe 10 to 90");
    }

    // guard.rs acceleration_pulses_bluish_white_for_61_ticks and walls.rs pulse.
    {
        auto g = group();
        int draws = 0;
        g->start(start_of(777, 1), [&](std::uint32_t) { ++draws; return 0u; });
        check(draws == 26 * 5, "26 streaks of five draws");
        const auto glow = [&](int t) { return g->glow(1, t * tick); };
        check(glow(0).flags == (body_glow::outline | body_glow::additive) && approx((*glow(0).tint)[0], 0x9B / 255.0),
              "pulse on 0");
        check(glow(1).flags == body_glow::outline && (*glow(1).tint)[0] == 1, "pulse white on 1");
        check(glow(60).flags != 0 && glow(61).flags == 0, "pulse to 60");
        check(glow(61).tint && approx((*glow(61).tint)[0], 0xA3 / 255.0) && (*glow(61).tint)[2] == 1, "pulse fades back #A3A3FF");
        const auto drawn = [&](int t) {
            std::size_t n = 0;
            for (const auto& m : meshes_at(*g, t * tick, origin)) n += m.texture == "data/texture/effect/ac_center2.tga";
            return n;
        };
        check(drawn(0) == 1 && drawn(1) == 1 && drawn(2) == 2 && drawn(99) == 1 && drawn(100) == 0, "pulse streak counts");
        check(burst_alpha(0, 0, 3, 60, 30, 50) == 3 && burst_alpha(19, 0, 3, 60, 30, 50) == 60 &&
                  burst_alpha(30, 0, 3, 60, 30, 50) == 57 && burst_alpha(49, 0, 3, 60, 30, 50) == 0,
              "streak alpha");
        const auto blade = meshes_at(*g, 0, origin)[0];
        check(blade.corners.size() == 12 && !blade.additive && approx(blade.corners[0][1], 0.4f + 4.0f), "blade height");
    }

    // guard.rs full_strip_throws_16_shields_and_16_swords.
    {
        auto g = group();
        g->start(start_of(495, 0, {5, 1, 5}), zero);
        check(squares_at(*g, 17 * tick, nowhere).empty(), "strip nothing on 17");
        const auto first = squares_at(*g, 18 * tick, nowhere);
        check(first.size() == 32, "strip 32 on 18");
        check(first[0].texture == "data/texture/effect/shield.bmp" && first[4].texture == "data/texture/effect/sword.bmp",
              "shields then swords");
        check(std::round(first[0].color[3] * 255) == 25 && first[0].additive, "strip alpha 25");
        check(approx(std::hypot(first[0].at[0] - 5, first[0].at[2] - 5), 13) && approx(first[0].at[1], 1), "strip r 13");
        check(squares_at(*g, 77 * tick, nowhere).size() == 32 && squares_at(*g, 78 * tick, nowhere).empty(), "strip to 77");
        check(approx(std::hypot(squares_at(*g, 77 * tick, nowhere)[0].at[0] - 5, 0), 72), "strip r 72");
        check(coin_alpha(10) == 250 && coin_alpha(25) == 250 && coin_alpha(26) == 243 && coin_alpha(60) == 5 &&
                  coin_alpha(61) == 0,
              "coin_alpha");
        // A shield's half-diagonal 5 at spin 3 (t + 1 = 1 on tick 18 is spin 57): plain_square's first corner.
        const auto& c = *first[0].corners;
        check(approx(std::hypot(c[0][0], c[0][1]), 5) && approx(std::hypot(first[4].corners->at(0)[0], first[4].corners->at(0)[1]), 9),
              "strip half-diagonals");
        g->advance(301 * tick, nowhere);
        check(g->idle(), "strip ends at 300");
    }

    // guard.rs weapon crush: 32 icons of 8, the first shown on tick 18.
    {
        auto g = group();
        g->start(start_of(770, 0, {5, 1, 5}), zero);
        const auto first = squares_at(*g, 18 * tick, nowhere);
        check(first.size() == 32 && first[0].texture == "data/texture/유저인터페이스/item/루드라의활.bmp" &&
                  first[31].texture == "data/texture/유저인터페이스/item/배틀액스.bmp",
              "weapon crush icons");
        check(squares_at(*g, 17 * tick, nowhere).empty(), "weapon crush nothing on 17");
    }

    // guard.rs strip_accessory_bursts_32_icons_in_upright_planes.
    {
        auto g = group();
        g->start(start_of(820, 0, {5, 1, 5}), zero);
        check(squares_at(*g, 30 * tick, nowhere).empty(), "accessory no squares");
        check(meshes_at(*g, 17 * tick, nowhere).empty(), "accessory nothing on 17");
        const auto walls = meshes_at(*g, 18 * tick, nowhere);
        check(walls.size() == 32 && walls[0].additive && walls[0].corners.size() == 6, "accessory 32 upright quads");
        check(walls[0].texture == "data/texture/유저인터페이스/item/갈색반지.bmp" && std::round(walls[0].color[3] * 255) == 25,
              "accessory icon and alpha");
        const float s = std::sin(95 * 3.14159265f / 180), co = std::cos(95 * 3.14159265f / 180);
        const auto& v = walls[0].corners[0];
        check(approx(v[1], 1, 1e-4) && approx(v[0], 18 + 5 * co) && approx(v[2], 5 + 5 * s), "accessory plane turns 5 a tick");
        check(walls[24].texture == "data/texture/유저인터페이스/item/상자.bmp", "accessory seventh icon");
        check(!meshes_at(*g, 77 * tick, nowhere).empty() && meshes_at(*g, 78 * tick, nowhere).empty(), "accessory to 77");
    }

    // circle.rs oratio_turns_a_breathing_square_over_the_unit.
    {
        auto g = group();
        int draws = 0;
        g->start(start_of(755, 1), [&](std::uint32_t) { ++draws; return 0u; });
        check(draws == 2, "oratio two draws");
        g->start(start_of(755, 1), zero);
        check(squares_at(*g, 0, origin).size() == 1, "one circle to a unit");
        check(circle_turn(0, 1) == 0 && circle_turn(0, 2) == 1 && circle_turn(0, 3) == 1 && circle_turn(0, 4) == 2 &&
                  approx(circle_turn(359, 4), 1),
              "circle turn");
        check(approx(circle_half(1), 8.014) && approx(circle_half(45), 8.4) && approx(circle_half(135), 7.6), "circle half");
        // corners V1 (along -y on the screen: up), V0 (+x): as Square corners (0,0) up, (1,0) right.
        const auto sq = squares_at(*g, 0, origin)[0];
        const float h = circle_half(1);
        check(approx((*sq.corners)[0][0], 0) && approx((*sq.corners)[0][1], h) && approx((*sq.corners)[1][0], h) &&
                  approx((*sq.corners)[1][1], 0),
              "circle corners");
        check(sq.additive && approx(sq.color[3] * 255, 250) && approx(sq.at[1], 30), "circle tint and rise");
        check(g->idle(), "the circle stands for its status");
        g->advance(0, nowhere);
        check(squares_at(*g, 0, origin).empty(), "circle goes with its unit");
    }

    // circle.rs analyze_turns_a_mark_and_venom_impress_floats_an_icon.
    {
        auto g = group();
        g->start(start_of(786, 1), zero);
        g->start(start_of(788, 2), zero);
        g->start(start_of(788, 2), zero);
        g->start(start_of(789, 2), zero);
        const auto at = [&](int t) { return squares_at(*g, t * tick, origin); };
        check(at(0).size() == 3, "mark and two icons");
        check(venom_alpha(1) == 10 && venom_alpha(22) == 220 && venom_alpha(23) == 220 && approx(venom_half(45), 4.2, 1e-4),
              "venom alpha and half");
        const auto mark = at(0)[0];
        check(mark.texture == "data/texture/effect/target3.bmp" && approx((*mark.corners)[0][0], 24.04, 0.01) &&
                  approx(mark.at[1], 10),
              "mark diamond");
        const auto icon = at(0)[1];
        // Right-bottom first (mirrored), 48 px (6.857) over the 30.
        check(!icon.additive && (*icon.corners)[0][0] > 0 && approx(((*icon.corners)[0][1] + (*icon.corners)[3][1]) / 2, 48.0 / 7) &&
                  approx(icon.at[1], 30),
              "icon corners");
        check(at(98).size() == 3 && at(99).size() == 2, "mark 99 ticks");
    }

    // first.rs detecting_bursts_a_soft_ring_on_the_ground (Oratio's 725).
    {
        check(approx_ring(detecting_half(0), 1.607) && approx_ring(detecting_half(1), 3.321) && approx_ring(detecting_half(16), 41.893) &&
                  approx_ring(detecting_half(17), 42.0) && approx_ring(detecting_half(56), 48.63),
              "detecting_half");
        auto g = group();
        g->start(start_of(725, 1, {0, 0, 0}), zero);
        const auto mesh = [&](int e) { return meshes_at(*g, e * tick, origin); };
        bool all = true;
        for (int e = 0; e < 57; ++e) all = all && mesh(e).size() == 1;
        check(all && mesh(57).empty(), "ring 57 draws");
        const auto m = mesh(0)[0];
        check(m.texture == "data/texture/effect/fashasha.tga" && m.corners.size() == 6 && m.corners[0][1] == 5 && !m.additive,
              "ring square 5 up");
        const auto alpha = [&](int e) { return std::round(mesh(e)[0].color[3] * 255); };
        check(alpha(0) == 254 && alpha(39) == 254 && alpha(40) == 239 && alpha(48) == 119 && alpha(56) == 0, "ring alpha");
        check(approx(m.corners[0][0], 1.607) && approx(m.corners[0][2], 1.607) && m.corners[0][3] == 0 && m.corners[0][4] == 0,
              "ring corner");
        // It stays where it was played.
        const PositionOf away = [](std::uint32_t) { return std::optional<Vec3>(Vec3{9, 9, 9}); };
        check(approx(meshes_at(*g, 0, away)[0].corners[0][0], 1.607), "ring stays");
    }

    // first.rs side_slide test (line 1724): Hovering's and the Side Slides' 778.
    {
        check(approx_ring(ring_half(0, 10), 1.607) && approx_ring(ring_half(9, 10), 20.893) && approx_ring(ring_half(10, 10), 20.996) &&
                  approx_ring(ring_half(15, 10), 21.563) && approx_ring(ring_half(30, 10), 23.763) &&
                  approx_ring(ring_half(56, 10), 29.353),
              "ring_half slow 10");
        auto g = group();
        g->start(start_of(778, 1, {0, 0, 0}), zero);
        const auto mesh = [&](int e) { return meshes_at(*g, e * tick, origin); };
        bool all = true;
        for (int e = 0; e < 57; ++e) all = all && mesh(e).size() == 1;
        check(all && mesh(57).empty(), "side slide 57 draws");
        const auto alpha = [&](int e) { return std::trunc(mesh(e)[0].color[3] * 255 + 1e-3f); };
        check(alpha(0) == 254 && alpha(29) == 254 && alpha(30) == 244 && alpha(56) == 0, "side slide alpha");
    }

    // radar.rs tests.
    {
        check(radar_heading(90) == 0 && radar_heading(0) == 270 && radar_heading(45) == 315, "radar heading");
        auto g = group();
        int draws = 0;
        g->start(start_of(794, 1, {}, 90), [&](std::uint32_t n) { draws += n == 11; return 3u; });
        check(draws == 8, "eight arches");
        for (int t = 0; t < 25; ++t) g->advance(t * tick, origin);
        const auto walls = meshes_at(*g, 24 * tick, origin);
        check(corners_of(walls) == 2 * (18 * 3 + 3 * 18) * 6, "rays: tubes and sheets");
        bool elec = true;
        for (const auto& w : walls) elec = elec && w.additive && w.texture == "data/texture/effect/elec1.tga";
        check(elec, "rays on elec1, added on");
        check(walls[0].color[1] == 3.0f / 255 && approx(walls[0].color[3] * 255, 245), "first tube segment");
        check(walls[17].color[1] == 54.0f / 255 && approx(walls[17].color[3] * 255, 160), "last tube segment");
        check(walls[18].color[0] == 1 && walls[18].color[1] == 0 && approx(walls[18].color[3] * 255, 36), "sheet a third");
        check(meshes_at(*g, 24 * tick, nowhere).empty(), "no caster, no rays");
        g->advance(310 * tick, origin);
        check(g->idle(), "rays end at 300");
    }

    // mechanic.rs magnetic_field_throws_32_jittering_arcs.
    {
        check(profile(0) == 180 && profile(1) == 180 && profile(2) == 171 && profile(19) == 18 && profile(20) == 9, "profile");
        // tanji.rs test (line 297): 91, 180, 269, 0.
        check(bearing(0, 1) == 91 && bearing(0, 0) == 180 && bearing(0, -1) == 269 && bearing(1, 0) == 0, "bearing");
        auto g = group();
        const PositionOf feet = [](std::uint32_t) { return std::optional<Vec3>(Vec3{10, 1, 10}); };
        g->start(start_of(781, 1), zero);
        for (int t = 0; t < 140; ++t) g->advance(t * tick, feet);
        const auto early = meshes_at(*g, 25 * tick, feet);
        check(corners_of(early) == 32 * 18 * 3 * 6 && early[0].additive && early[0].texture == "data/texture/effect/elec1.tga",
              "32 arcs of 18 segments");
        // fx-rest: one mesh, a colour per corner.
        check(early.size() == 1 && early[0].colors.size() == early[0].corners.size() && early[0].colors[0][0] == 200.0f / 255 &&
                  early[0].colors[0][1] == 0 && early[0].colors[0][2] == 1, "arc colour (200, 0, 255)");
        check(meshes_at(*g, 139 * tick, feet).empty(), "arcs gone");
        g->advance(301 * tick, feet);
        check(g->idle(), "field ends at 300");
    }

    // clientfix E: EF_ELECTRIC (432, SG_FEEL) is the same 32 arcs, 20 ticks late.
    {
        auto g = group();
        const PositionOf feet = [](std::uint32_t) { return std::optional<Vec3>(Vec3{10, 1, 10}); };
        check(g->handles(432), "432 handled");
        g->start(start_of(432, 1), zero);
        for (int t = 0; t < 60; ++t) g->advance(t * tick, feet);
        check(meshes_at(*g, 10 * tick, feet).empty(), "432 waits 20 ticks");
        check(corners_of(meshes_at(*g, 45 * tick, feet)) == 32 * 18 * 3 * 6, "432 arcs");
    }

    // from_screen: QUAD_UV (0,0) (1,0) (1,1) (0,1) to (0,0) (1,0) (0,1) (1,1), y up, 7 px a unit.
    {
        const auto c = from_screen({{{-7, -7}, {7, -7}, {7, 7}, {-7, 7}}});
        check(c[0][0] == -1 && c[0][1] == 1 && c[1][0] == 1 && c[1][1] == 1 && c[2][0] == -1 && c[2][1] == -1 && c[3][0] == 1 &&
                  c[3][1] == -1,
              "from_screen");
    }

    // clear drops everything.
    {
        auto g = make_group_b();
        g->start(start_of(755, 1), zero);
        g->start(start_of(781, 1), zero);
        g->clear();
        check(g->idle() && squares_at(*g, 0, origin).empty(), "clear");
    }

    // fx-rest: rn effects.rs forget_status (lines 6378-6383): Oratio's status takes its circle,
    // the icon statuses their icons.
    {
        auto g = group();
        const PositionOf feet = [](std::uint32_t) { return std::optional<Vec3>(Vec3{10, 1, 10}); };
        g->start(start_of(755, 1), zero);
        g->start(start_of(788, 1), zero);
        g->start(start_of(789, 1), zero);
        const auto all = squares_at(*g, 10 * tick, feet).size();
        g->forget_status(1, 330, 10 * tick);
        const auto no_circle = squares_at(*g, 10 * tick, feet).size();
        g->forget_status(1, 328, 10 * tick);
        g->forget_status(1, 351, 10 * tick);
        check(all == 3 && no_circle == 2 && squares_at(*g, 10 * tick, feet).empty(), "status off takes circle and icons");
    }

    if (failures) std::fprintf(stderr, "%d failure(s)\n", failures);
    return failures ? 1 : 0;
}
