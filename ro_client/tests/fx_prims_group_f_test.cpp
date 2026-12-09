// status-fx group f test: numbers from rustnarok-client's own #[test]s (cited as rn).
#include "effects/fx_prims/group_f.hpp"
#include "effects/fx_procedural.hpp"
#include "world/second_body.hpp"

#include <algorithm>
#include <cmath>
#include <cstdio>
#include <numbers>
#include <set>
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
float rad(float d) { return d * std::numbers::pi_v<float> / 180; }

using namespace fx_proc;
constexpr double T = tick_ms;

struct Run {
    std::unique_ptr<Prim> prim = make_group_f();
    Vec3 feet{10, 1, 20};
    bool known = true;
    PositionOf position_of = [this](std::uint32_t) -> std::optional<Vec3> {
        if (!known) return std::nullopt;
        return feet;
    };
    void start(int id, std::uint32_t status, double tick = 0) {
        Start s;
        s.id = id;
        s.unit = 1;
        s.at = feet;
        s.now_ms = tick * T;
        s.status = status;
        prim->start(s, [](std::uint32_t n) { return n ? n - 1 : 0; });
    }
    Frame frame(double tick) {
        Frame f;
        f.now_ms = tick * T;
        f.position_of = &position_of;
        return f;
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
bool ends_with(const std::string& s, const std::string& end) {
    return s.size() >= end.size() && s.compare(s.size() - end.size(), end.size(), end) == 0;
}
} // namespace

int main() {
    {
        const auto prim = make_group_f();
        for (int id : {963, 1003, 1005, 1097, 1214, 1215, 1216, 1217}) check(prim->handles(id), "handles the group's IDs");
        check(!prim->handles(1004) && !prim->handles(1213) && !prim->handles(1218), "and no others");
        check(prim->idle(), "idle at first");
    }
    {
        // The status rows of rn fx/effects.txt (lines 5528-5576) start them in code.
        const auto has = [](std::uint32_t efst, int id) {
            const auto ids = status_effects(efst);
            return std::ranges::find(ids, id) != ids.end();
        };
        check(has(1038, 1215) && has(1039, 1217) && has(1040, 1214) && has(1043, 1216), "stance rows");
        check(has(657, 1003) && has(659, 1005) && has(659, 963) && has(606, 963) && has(655, 963) && has(919, 1097),
              "Zangetsu, Oborogensou, grey and tuna rows");
    }
    {
        // rn star.rs a_glyph_circles_at_radius_8_chest_high_and_1217_has_three_pictures: centre 0 at feet + (0, 10, 8).
        const auto c = group_f::glyph_centre({1, 2, 3}, 0, 0);
        check(approx(c[0], 1) && approx(c[1], 12) && approx(c[2], 11), "glyph 0 at the start");
        const auto c1 = group_f::glyph_centre({0, 0, 0}, 1, 50);
        check(approx(std::hypot(c1[0], c1[2]), 8) && approx(std::atan2(c1[0], c1[2]), rad(120) + 1.0f), "glyph 1 after 50 updates");
        Run r;
        r.start(1217, 1039);
        auto cards = r.squares(0);
        check(cards.size() == 3 && ends_with(cards[0].texture, "sun_stance.tga") && ends_with(cards[1].texture, "lunar_stance.tga") &&
                  ends_with(cards[2].texture, "star_stance.tga") && cards[0].additive && cards[0].corners,
              "1217: three pictures, added on");
        check(approx((*cards[0].corners)[1][0], -3 + 6 * 50.0f / 64) && approx((*cards[0].corners)[0][1], 3), "6 x 6 card, 50/64 of it");
        Run sun;
        sun.start(1214, 1040);
        auto three = sun.squares(10);
        check(three.size() == 3 && std::ranges::all_of(three, [](const Square& s) { return ends_with(s.texture, "/sun_stance.tga"); }),
              "1214: three suns");
        sun.start(1214, 1040, 20);
        check(sun.squares(20).size() == 3, "a status packet starts it afresh: one set");
        sun.prim->forget_status(1, 1040, 30 * T);
        check(sun.squares(30).empty() && sun.prim->idle(), "gone with the status");
        Run gone;
        gone.start(1216, 1043);
        gone.known = false;
        check(gone.squares(1).empty() && gone.prim->idle(), "gone with the unit");
    }
    {
        // rn ninja.rs: the fog turns 0.25 degrees an update, 4 out and 8 up at p = 0, quad 0 a tenth larger,
        // alpha + 1 an update to 201.
        const auto p0 = group_f::fog_puff(0, 1, 0, 1);
        check(approx(p0.half, 6) && approx(group_f::fog_puff(0, 0, 0, 1).half, 6.6f) && approx(p0.offset[1], 8) &&
                  approx(std::hypot(p0.offset[0], p0.offset[2]), 4) && approx(p0.alpha, 1),
              "fog puff at p 0");
        const auto p90 = group_f::fog_puff(3, 1, 90, 300);
        check(approx(p90.half, 6.6f) && approx(std::hypot(p90.offset[0], p90.offset[2]), 4.6f) && approx(p90.alpha, 201),
              "fog puff at p 90, alpha held at 201");
        check(approx(std::atan2(group_f::fog_puff(1, 0, 0, 4).offset[2], group_f::fog_puff(1, 0, 0, 4).offset[0]), rad(37)),
              "puff 1 starts 36 degrees on, + 1 after 4 updates");
        Run r;
        r.start(1005, 659);
        auto puffs = r.squares(0);
        check(puffs.size() == 20 && !puffs[0].additive && ends_with(puffs[0].texture, "fog1.tga"), "ten puffs, two quads each, blended");
        const auto moved = group_f::yawed({0, 0, 0}, {1, 2, 3}, {1, 0});
        check(approx(moved[0], 1) && approx(moved[1], 2) && approx(moved[2], -3), "yawed: x right, z away");
        r.prim->forget_status(1, 659, 5 * T);
        check(r.squares(5).empty(), "fog goes with Oborogensou");
    }
    {
        // rn summoner.rs tuna_party_swims_round_its_unit.
        check(group_f::tuna_frame(0, 0) == 5 && group_f::tuna_frame(rad(160), 0) == 0 && group_f::tuna_frame(rad(300), 0) == 3 &&
                  group_f::tuna_frame(rad(10), 10) == 5 && group_f::tuna_frame(rad(10), -350) == 5,
              "tuna frames");
        Run r;
        r.start(1097, 919);
        auto tuna = r.sprites(125); // 126 updates: one turn
        check(tuna.size() == 1 && approx(tuna[0].at[1] - 1, 10) && approx(std::hypot(tuna[0].at[0] - 10, tuna[0].at[2] - 20), 10) &&
                  tuna[0].sprite == "data/sprite/이팩트/su_tunaparty/su_tunaparty" && tuna[0].frame == group_f::tuna_frame(6.3f, 0),
              "tuna 10 out, 10 up, a turn in 126 updates");
        r.start(1097, 919, 130);
        auto kept = r.sprites(130);
        check(kept.size() == 1 && kept[0].frame == group_f::tuna_frame(0.05f * 131, 0), "a status sent again keeps the tuna running");
        r.prim->forget_status(1, 919, 140 * T);
        check(r.sprites(140).empty(), "tuna goes with its status");
    }
    {
        // rn actor.rs zangetsu: GLOW_BLUE, alpha 160, while the status is on; a second packet adds nothing.
        Run r;
        r.start(1003, 657);
        r.start(1003, 657);
        auto glow = r.prim->glow(1, 0);
        check(glow.flags == body_glow::blue && glow.param == 160, "Zangetsu's blue copies");
        Run offline;
        offline.start(1003, 0);
        check(!offline.prim->glow(1, 0).flags, "only a status's effect colours the body");
        r.prim->forget_status(1, 657, 0);
        check(!r.prim->glow(1, 0).flags, "off with Zangetsu");
    }
    {
        // rn guard.rs the_grey_status_tints_dark_and_drifts_back_to_white_in_19_ticks.
        Run r;
        r.start(963, 659);
        auto glow = r.prim->glow(1, 5 * T);
        check(glow.tint && approx((*glow.tint)[0], 105.0f / 255), "dark grey while on");
        r.prim->forget_status(1, 659, 10 * T);
        auto fading = r.prim->glow(1, 10 * T + 2 * T);
        check(fading.tint && approx((*fading.tint)[0], (105.0f + 16) / 255), "drifting back 8 a tick");
        r.squares(10 + 18);
        check(!r.prim->idle(), "still fading 18 ticks on");
        r.squares(10 + 19);
        check(r.prim->idle() && !r.prim->glow(1, 29 * T).tint, "gone 19 ticks on");
    }
    {
        // rn actor.rs: Kagemusya's grey copies (shadow_alpha) and Warg Dash's blur (ghost_alpha, blur_colour).
        const std::set<std::uint32_t> both{656, 358};
        const auto kinds = second_body::ghosts(&both);
        check(kinds.size() == 2 && kinds[0] == second_body::Ghost::shadow, "656 and 358 leave copies");
        check(second_body::ghosts(nullptr).empty(), "none without statuses");
        check(approx(*second_body::ghost_alpha(second_body::Ghost::shadow, 0), 84.0f / 255) &&
                  approx(*second_body::ghost_alpha(second_body::Ghost::shadow, 4 * 16), 20.0f / 255) &&
                  approx(*second_body::ghost_alpha(second_body::Ghost::shadow, 5 * 16), 4.0f / 255) && !second_body::ghost_alpha(second_body::Ghost::shadow, 6 * 16),
              "shadow alpha 100 - 16 (t + 1)");
        check(approx(*second_body::ghost_alpha(second_body::Ghost::dash, 0), 172.0f / 255) &&
                  second_body::ghost_alpha(second_body::Ghost::dash, 21 * 16) && !second_body::ghost_alpha(second_body::Ghost::dash, 22 * 16),
              "dash alpha 180 - 8 (t + 1)");
        const auto south = second_body::ghost_offset(second_body::Ghost::shadow, 0);
        const auto west = second_body::ghost_offset(second_body::Ghost::shadow, 2);
        check(approx(south[0], 0) && approx(south[1], 5) && approx(west[0], 5) && approx(west[1], 0, 1e-3f),
              "the copy stands 5 behind the facing");
        check(second_body::ghost_rule(second_body::Ghost::dash).every_ticks == 10 &&
                  approx(second_body::ghost_rule(second_body::Ghost::dash).tint[0], 225.0f / 255) &&
                  approx(second_body::ghost_rule(second_body::Ghost::shadow).tint[0], 192.0f / 255),
              "copy rules");
    }
    if (failures) {
        std::printf("%d failures\n", failures);
        return 1;
    }
    std::puts("fx_prims_group_f_test ok");
    return 0;
}
