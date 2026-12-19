// fx-proc group d test: numbers from rustnarok-client's own #[test]s (cited as rn).
#include "effects/fx_prims/group_d.hpp"

#include <cmath>
#include <cstdio>
#include <numbers>
#include <string>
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
float sind(float d) { return std::sin(d * std::numbers::pi_v<float> / 180); }

using namespace fx_proc;
constexpr double T = tick_ms;

struct Run {
    std::unique_ptr<Prim> prim = make_group_d();
    Vec3 feet{};
    bool known = true;
    PositionOf position_of = [this](std::uint32_t) -> std::optional<Vec3> {
        if (!known) return std::nullopt;
        return feet;
    };
    float yaw = 0;

    void start(int id, std::uint32_t unit, Vec3 at, std::optional<Vec3> target, std::function<std::uint32_t(std::uint32_t)> rand) {
        Start s;
        s.id = id;
        s.unit = unit;
        s.at = at;
        s.now_ms = 0;
        s.target = target;
        prim->start(s, rand);
    }
    Frame frame(double tick) {
        Frame f;
        f.now_ms = tick * T;
        f.position_of = &position_of;
        f.yaw = yaw;
        return f;
    }
    std::vector<Mesh> meshes(double tick) {
        prim->advance(tick * T, position_of);
        std::vector<Mesh> out;
        prim->meshes(frame(tick), out);
        return out;
    }
    std::vector<Square> squares(double tick) {
        prim->advance(tick * T, position_of);
        std::vector<Square> out;
        prim->squares(frame(tick), out);
        return out;
    }
    std::vector<SpriteDraw> sprites(double tick) {
        prim->advance(tick * T, position_of);
        std::vector<SpriteDraw> out;
        prim->sprites(frame(tick), out);
        return out;
    }
};
auto zero = [](std::uint32_t) -> std::uint32_t { return 0; };
auto top = [](std::uint32_t n) -> std::uint32_t { return n - 1; };
bool ends_with(const std::string& s, const std::string& end) { return s.size() >= end.size() && s.compare(s.size() - end.size(), end.size(), end) == 0; }
} // namespace

int main() {
    {
        const auto prim = make_group_d();
        for (int id : {172, 175, 179, 901, 941, 923, 921, 916, 918, 497, 223, 773, 2338, 518, 624, 751, 806, 935, 494, 1399, 944, 723})
            check(prim->handles(id), "handles the group's IDs");
        check(!prim->handles(171) && !prim->handles(180) && prim->handles(912) && prim->handles(929), "and no others");
        check(prim->idle(), "idle at first");
    }
    {
        // rn cells.rs an_element_change_raises_a_tall_coloured_sheet_at_the_monsters_feet.
        check(approx(group_d::sheet_profile(10, 90), 250) && approx(group_d::sheet_profile(10, 91), 250), "sheet profile");
        Run r;
        r.start(172, 0, {10, 2, 20}, {}, zero);
        auto walls = r.meshes(0);
        check(walls.size() == 1 && walls[0].corners.size() == 120 && ends_with(walls[0].texture, "ring_black.tga") &&
                  !walls[0].additive && approx(walls[0].color[3], 80.0f / 255),
              "sheet: one band of 20 quads, blended, alpha 80");
        check(approx(walls[0].corners[0][0], 14) && approx(walls[0].corners[0][1], 2) && approx(walls[0].corners[0][2], 20),
              "sheet foot 4 out");
        check(approx(walls[0].corners[2][3], 1.0f / 21) && walls[0].corners[2][4] == 0, "sheet uv");
        float high = 0;
        const auto at89 = r.meshes(89);
        for (const auto& c : at89[0].corners) high = std::max(high, c[1] - 2);
        check(approx(high, 250 * sind(89), 1e-2f), "sheet top at tick 89");
        if (!approx(high, 250 * sind(89), 1e-2f)) std::printf("high %f\n", high);
        check(!r.meshes(98).empty() && r.meshes(99).empty(), "sheet drawn on ticks 0..98");
        r.meshes(100);
        check(r.prim->idle(), "sheet gone at 100");
        Run v;
        v.start(179, 0, {}, {}, zero);
        check(ends_with(v.meshes(0)[0].texture, "ring_purple.tga"), "179 purple");
    }
    {
        // rn cells.rs poison_buster_throws_eight_blue_blasts_outward.
        Run r;
        r.feet = {10, 1, 20};
        r.start(923, 1, {}, {}, zero);
        check(r.sprites(0).size() == 8 && r.sprites(1).size() == 16, "blasts: 4 then 8, each with its halo (fx-rest)");
        Run r2;
        r2.feet = {10, 1, 20};
        r2.start(923, 1, {}, {}, zero);
        auto first = r2.sprites(0);
        check(first[0].at[1] == 6 && first[0].frame == 1 && approx(first[0].at[0], 15.3f) &&
                  approx(first[2].at[2], 20 + 5.3f * sind(45)) && first[0].action == 0 && first[0].additive &&
                  approx(first[0].color[0], 55.0f / 255) && first[0].sprite == "data/sprite/이팩트/m_ef03",
              "blast 0: 5.3 out, 5 up, frame 1, #3737FF");
        // fx-rest: rn effects.rs (line 7196): Poison Buster's colour replaces the layers', the halo
        // 4 pixels bigger at 0.5.
        check(first[0].plain && first[1].grow == 4 && approx(first[1].color[3], 0.5f) && first[1].plain, "blast halo");
        auto last = r2.sprites(91);
        check(approx(std::hypot(last[0].at[0] - 10, last[0].at[2] - 20), 32.6f) && last[0].frame == 23, "blast at 91");
        check(r2.sprites(92).size() == 8 && r2.sprites(93).empty(), "blasts end");
        r2.known = false;
        r2.sprites(93);
        check(r2.prim->idle(), "gone with the unit / at the end");
        // rn cells.rs fire_wave_and_water_screw_burst_eight_blasts_in_the_sprites_own_colours.
        Run w;
        w.feet = {10, 1, 20};
        w.start(941, 1, {}, {}, zero);
        auto end = w.sprites(31);
        check(approx(std::hypot(end[0].at[0] - 10, end[0].at[2] - 20), 14.6f) && end[0].frame == 8 &&
                  end[0].sprite == "data/sprite/이팩트/m_ef05" && end[0].color[0] == 1,
              "water screw at 31");
        check(w.sprites(32).size() == 8 && w.sprites(33).empty(), "water screw ends at 32");
        check(group_d::blast_ticks(901) == 92 && group_d::blast_ticks(941) == 32, "blast ticks");
    }
    {
        // rn cells.rs vacuum_extreme_stands_two_grey_whirlwinds.
        Run r;
        r.start(921, 0, {0, 0, 0}, {}, zero);
        auto d = r.sprites(6);
        check(d.size() == 2 && d[0].frame == 3 && d[1].frame == 4 && d[0].action == 0 && d[1].action == 4, "whirlwinds steps 3, 4");
        check(d[0].scale == 2.5f && approx(d[0].color[3], 205.0f / 255) && d[0].at[1] == 1 && d[0].additive &&
                  approx(d[0].color[0], 0x9B / 255.0f),
              "whirlwind look");
        check(!r.sprites(998).empty() && r.sprites(999).empty(), "drawn on ticks 0..998");
    }
    {
        // fx-rest: rn cells.rs looks_of (line 218): Wall of Thorns' tree.
        Run r;
        r.start(912, 0, {0, 0, 0}, {}, [](std::uint32_t n) { return n - 1; });
        auto d = r.sprites(30);
        check(d.size() == 1 && d[0].sprite == "data/sprite/몬스터/Ancient_tree" && d[0].frame == 30 / 10 + 1 &&
                  approx(d[0].color[3], 140.0f / 255) && approx(d[0].scale, 0.8f) && d[0].action == 7 && d[0].additive,
              "thorn tree");
        // rn cells.rs IMP_RING (line 99): Warmer's imps, 4 and 10 out, scale 1.5 / 2.0, 9999 ticks.
        Run w;
        w.start(929, 0, {10, 0, 10}, {}, zero);
        auto i = w.sprites(0);
        check(i.size() == 2 && i[0].sprite == "data/sprite/몬스터/imp" && approx(i[0].at[2], 14) && approx(i[0].scale, 1.5f) &&
                  i[0].action == 0,
              "first imp");
        check(!w.sprites(3000).empty(), "imps still there at 3000");
    }
    {
        // rn cells.rs demonic_fire_rings_a_cell_with_twenty_ifrits.
        Run r;
        std::vector<std::uint32_t> draws;
        r.start(916, 0, {10, 0, 10}, {}, [&](std::uint32_t n) {
            draws.push_back(n);
            return 0u;
        });
        check(draws.size() == 60 && draws[0] == 11 && draws[1] == 3 && draws[2] == 8, "ifrit draws R(11) R(3) R(8)");
        auto d0 = r.sprites(0);
        check(d0.size() == 2 && d0[1].grow == 1 && d0[1].additive && d0[0].color[3] == 5.0f / 255 && approx(d0[0].at[2], 16) && approx(d0[0].scale, 0.4f) &&
                  d0[0].action == 32,
              "first ifrit");
        check(r.sprites(19).size() == 40, "20 ifrits by 19 (each with its outline)");
        bool full = true;
        for (const auto& s : r.sprites(100)) full = full && s.color[3] == 150.0f / 255;
        check(full, "alpha 150 at 100");
        check(r.sprites(100)[0].frame == 25, "frame (n - 1) / 4");
        check(group_d::planted_alpha(1980, 2000) == 0 && group_d::planted_alpha(1951, 2000) < 150, "planted alpha fades");
    }
    {
        // rn ground.rs slim_pitcher_drops_a_potion_with_three_ghosts_and_flashes.
        Run r;
        r.start(497, 0, {5, 2, 5}, {}, [](std::uint32_t) { return 100u; });
        auto alphas = [&](double tick) {
            std::vector<float> a;
            for (const auto& s : r.squares(tick)) a.push_back(std::round(s.color[3] * 255));
            return a;
        };
        auto p0 = r.squares(0);
        check(p0.size() == 1 && p0[0].at[1] - 2 == 77 && approx(p0[0].color[3], 20.0f / 255) && !p0[0].additive &&
                  approx(p0[0].color[1], 135.0f / 255),
              "potion at tick 0");
        check(alphas(9) == std::vector<float>{200, 80, 35}, "potion ghosts at 9");
        check(alphas(12) == std::vector<float>{200, 100, 75, 50}, "potion ghosts at 12");
        check(r.squares(23)[0].at[1] - 2 == 8, "potion lands at 8");
        check(r.squares(75).empty(), "no potion after 74");
        check(group_d::potion_spin(100, 1) == 85 && group_d::potion_spin(100, 24) == 100, "potion spin");
        check(approx(group_d::flash_size(16)[0], 14.445f) && group_d::flash_size(25)[1] == 20, "flash size");
        Run f;
        f.start(497, 0, {5, 2, 5}, {}, zero);
        auto flash = f.meshes(25);
        check(flash.size() == 1 && flash[0].additive && flash[0].corners.size() == 12 && flash[0].corners[0][1] == 7 &&
                  flash[0].color[1] == 0 && approx(flash[0].color[3], 20.0f / 255),
              "flash twice, 5 up, red");
        check(f.meshes(15).empty() || f.meshes(15).size() == 0, "no flash at 15");
        check(f.meshes(45).empty(), "no flash at 45");
        // padded square: rn ground.rs a_padded_square_puts_the_picture_on_the_middle.
        const auto m = group_d::padded_square(0, 75, true);
        check(approx(m[1][0], 125, 0.01f) && approx(m[0][1], 100, 0.01f) && approx(m[3][0], -75, 0.01f), "padded square mirrored");
        const auto e = group_d::eye_corners(m);
        check(approx(e[0][0], m[0][0] / 7) && approx(e[0][1], -m[0][1] / 7) && approx(e[2][0], m[3][0] / 7) && approx(e[3][1], -m[2][1] / 7),
              "eye corners order and flip");
    }
    {
        // rn walls.rs ganbantein_spins_four_white_crescents_over_the_cell.
        Run r;
        r.start(223, 0, {10, 2, 20}, {}, zero);
        auto m = r.meshes(0);
        check(m.size() == 4 && m[0].corners.size() == 120 && ends_with(m[0].texture, "ring_white.tga") && !m[0].additive &&
                  approx(m[0].color[3], 20.0f / 255),
              "ganbantein: four white bands");
        check(r.meshes(33).size() == 4 && r.meshes(34).empty(), "ganbantein drawn on 0..33");
        // rn walls.rs the_one_fighter_rises_opens_four_slow_crescents.
        Run f;
        f.start(2338, 1, {}, {}, zero);
        auto fm = f.meshes(0);
        check(fm.size() == 4 && ends_with(fm[0].texture, "the_ring_00.tga") && !fm[0].additive, "fighter rises");
        check(f.meshes(58).size() == 4 && f.meshes(59).empty(), "fighter rises drawn on 0..58");
        // rn walls.rs phantom_menace_spins_four_purple_crescents.
        Run p;
        p.start(773, 1, {}, {}, zero);
        auto pm = p.meshes(0);
        check(pm.size() == 4 && ends_with(pm[0].texture, "ring_purple.tga") && approx(pm[0].color[3], 10.0f / 255), "phantom menace");
        check(p.meshes(58).size() == 4 && p.meshes(59).empty(), "phantom drawn on 0..58");
    }
    {
        // rn spray.rs cart_termination_sprays_48_dots_up_and_out (pitch 90: straight up).
        check(approx(std::round(group_d::dot_distance(27) * 10) / 10, 26.9f) && group_d::dot_alpha(26) == 224, "dot distance/alpha");
        Run r;
        r.feet = {0, 1, 0};
        r.start(518, 1, {}, {}, [](std::uint32_t n) { return n / 2; });
        check(r.squares(29).empty() && r.squares(30).empty(), "no dots before 31");
        auto d = r.squares(31);
        check(d.size() == 48 && d[0].additive && approx(d[0].at[1], 3) && d[0].corners.has_value(), "48 dots at 31");
        check(!r.squares(92).empty() && r.squares(93).empty(), "dots end at 93");
        Run flat;
        flat.start(518, 1, {}, {}, zero);
        bool none = true;
        for (int t = 30; t < 93; ++t) none = none && flat.squares(t).empty();
        check(none, "flat dots never show");
    }
    {
        // rn wheels.rs: five wheels, the first flying +x and fading.
        check(group_d::bearing(1, 0) == 0 && group_d::bearing(0, 1) == 91 && group_d::bearing(0, 0) == 180, "bearing");
        Run r;
        r.feet = {100, 3, 100};
        r.start(624, 1, {100, 3, 100}, Vec3{300, 3, 100}, zero);
        check(r.meshes(2).empty(), "no wheel shows at first");
        auto m = r.meshes(5); // first wheel: 6 steps, n = 3, alpha 12
        check(!m.empty() && m[0].additive && ends_with(m[0].texture, "270바람.tga") && approx(m[0].color[3], 12.0f / 255) &&
                  approx(m[0].color[1], 1),
              "first wheel alpha 12, green, added on");
        r.meshes(210);
        check(r.prim->idle(), "wheels gone after 200");
        Run none;
        none.start(624, 1, {}, std::nullopt, zero);
        check(none.prim->idle(), "no target: nothing (rn game.rs aimed)");
    }
    {
        // rn balls.rs release_throws_twelve_spheres_in_three_colours.
        Run r;
        r.start(751, 0, {0, 0, 0}, Vec3{0, 0, 100}, zero);
        std::vector<std::size_t> counts;
        for (int t : {0, 3, 5, 9, 11, 15, 16}) counts.push_back(r.sprites(t).size());
        check(counts == std::vector<std::size_t>{1, 4, 4, 8, 8, 12, 12}, "release: 4 a group");
        auto s = r.sprites(16);
        check(s[0].sprite == "data/sprite/이팩트/fireball" && approx(s[0].color[2], 1) && approx(s[0].color[0], 155.0f / 255) &&
                  !s[0].additive,
              "lilac orb");
        r.sprites(60);
        check(r.prim->idle(), "release gone");
        // rn balls.rs boost_knuckle_flies_a_fist_with_three_fading_ghosts.
        Run b;
        b.start(806, 0, {40, 0, 0}, Vec3{0, 0, 0}, zero);
        std::vector<std::size_t> made;
        for (int t : {0, 1, 2, 4, 6, 7}) made.push_back(b.sprites(t).size());
        check(made == std::vector<std::size_t>{1, 1, 2, 3, 4, 4}, "four fists on 0, 2, 4, 6");
        auto f = b.sprites(7);
        check(f[0].action == 0 && f[0].color[3] == 1 && approx(f[1].color[3], 60.0f / 255) && !f[0].additive &&
                  f[0].frame == 8 % 4,
              "lead fist and ghost");
        check(group_d::fist_action(200) == 4 && group_d::fist_action(100) == 6 && group_d::fist_action(40) == 0 &&
                  group_d::fist_action(300) == 2,
              "fist actions");
        b.sprites(40);
        check(b.prim->idle(), "fists gone");
        // rn balls.rs typhoon_missile_flies_a_fist_with_two_green_after_fists.
        Run ty;
        ty.start(935, 0, {0, 0, 0}, Vec3{0, 0, 100}, zero);
        auto g = ty.sprites(8);
        check(g.size() == 3 && g[0].additive && g[1].additive && approx(g[1].color[0], 105.0f / 255) && g[0].color[0] == 1 &&
                  approx(g[1].color[3], 120.0f / 255),
              "typhoon: three drawn, added on, green ghosts");
    }
    {
        // rn boomerang.rs flies_out_loops_and_fades_back (caster at the origin, target 50 along x).
        check(group_d::heading(1, 0) == 0 && group_d::heading(0, 1) == 91 && group_d::heading(0, -1) == 269 &&
                  group_d::heading(1, 1) == 46,
              "heading walks the cosine table");
        Run r;
        r.start(494, 0, {0, 0, 0}, Vec3{50, 0, 0}, zero);
        auto s = r.squares(0);
        check(s.size() == 1 && approx(s[0].at[0], 2) && approx(s[0].at[1], 8) && ends_with(s[0].texture, "토마.bmp"), "axe 2 out, 8 up");
        auto back = r.squares(72); // 73 steps
        check(approx(back[0].color[3], 243.0f / 255), "axe fades from 73");
        check(approx(std::hypot(s[0].corners->at(0)[0], s[0].corners->at(0)[1]), 7), "axe half-diagonal 7 units");
        r.squares(500);
        check(r.prim->idle(), "axe gone after 499");
    }
    {
        // rn stone.rs ground_drive_is_heaven_s_drive_s_field_cut_at_125_ticks (every draw 0: life 115).
        Run r;
        r.start(1399, 0, {0, 0, 0}, {}, zero);
        auto m = r.meshes(0);
        check(m.size() == 1 && m[0].corners.size() == 25 * 12 && ends_with(m[0].texture, "stone.bmp") && m[0].color[3] == 1,
              "25 stone spikes");
        r.meshes(84);
        auto standing = r.meshes(84);
        // A spike's base corner sits 10 under; the apex rises by 6.86 at age 14+.
        float apex = -100;
        for (const auto& c : standing[0].corners) apex = std::max(apex, c[1]);
        check(approx(apex, -10 + (6.86f + 9.1f) * std::sin(80 * std::numbers::pi_v<float> / 180), 0.05f), "standing at 6.86");
        check(!r.meshes(114).empty() && r.meshes(115).empty(), "drawn to 114");
        check(r.prim->idle(), "ground drive gone");
    }
    {
        // rn elemental.rs: ten prims of four stones every ten ticks.
        Run r;
        r.feet = {0, 0, 0};
        std::vector<std::uint32_t> draws;
        r.start(944, 1, {0, 0, 0}, {}, [&](std::uint32_t n) {
            draws.push_back(n);
            return 0u;
        });
        check(draws.size() == 240 && draws[0] == 51 && draws[1] == 31 && draws[2] == 360 && draws[3] == 33 && draws[4] == 21 &&
                  draws[5] == 3,
              "stone rain draws");
        check(r.squares(0).empty(), "nothing on the first tick");
        auto s = r.squares(1);
        check(s.size() == 8 && s[0].additive && approx(s[0].color[3], 25.0f / 255) && approx(s[1].color[1], 1.0f / 255) &&
                  approx(s[0].at[1], 80 - 2.5f),
              "four stones and their glows");
        check(r.squares(11).size() == 16, "a second prim at 10");
        r.squares(120);
        check(r.prim->idle(), "stone rain gone");
    }
    {
        // rn monk.rs hundred_spear_flashes_in_17_frames_at_the_target.
        Run r;
        r.yaw = 180;
        r.start(723, 0, {5, 0, 0}, Vec3{0, 0, 0}, zero);
        std::vector<int> frames;
        for (int t : {0, 5, 6, 95, 96, 98}) frames.push_back(r.sprites(t)[0].frame);
        check(frames == std::vector<int>{1, 1, 2, 16, 17, 17}, "spear frames");
        check(r.sprites(98)[0].action == 0 && r.sprites(98)[0].at == Vec3{0, 0, 0} &&
                  r.sprites(98)[0].sprite == "data/sprite/이팩트/헌드레드스피어",
              "spear at the target");
        check(r.sprites(99).empty(), "gone at 99");
        check(group_d::claw_action(200) == 0 && group_d::claw_action(100) == 1 && group_d::claw_action(40) == 2 &&
                  group_d::claw_action(300) == 3,
              "claw actions");
    }
    {
        Run r;
        r.start(172, 0, {}, {}, zero);
        r.start(944, 1, {}, {}, zero);
        r.prim->clear();
        check(r.prim->idle(), "clear");
    }
    if (failures == 0) std::printf("ok\n");
    return failures ? 1 : 0;
}
