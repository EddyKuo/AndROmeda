// fx-proc: the effects drawn in code (fx_procedural.hpp, body_glow.hpp). The
// expected numbers are those of rustnarok-client's own tests (src/fx/prims/
// body.rs, soul.rs, shafts.rs, walls.rs, src/actor.rs) where it has them.
#include "effects/body_glow.hpp"
#include "effects/fx_procedural.hpp"
#include "effects/fx_prims/group_d.hpp"
#include "effects/fx_prims/group_e.hpp"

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
bool approx(double a, double b, double eps = 1e-3) { return std::abs(a - b) < eps; }
constexpr double tick = fx_proc::tick_ms;
} // namespace

int main() {
    using namespace fx_proc;
    // prims.rs passes: 0 before, 1 on the first tick.
    check(passes(100, 99) == 0 && passes(100, 100) == 1 && passes(100, 115.9) == 1 && passes(100, 116) == 2, "passes");
    // actor.rs copies_alpha / blue_alpha.
    check(body_glow::copies_alpha(0) == 0 && body_glow::copies_alpha(10) == 150 && body_glow::copies_alpha(20) == 160 &&
              body_glow::copies_alpha(21) == 150 && body_glow::copies_alpha(51) == 0,
          "copies_alpha");
    check(body_glow::blue_alpha(0) == 0 && body_glow::blue_alpha(100) == body_glow::copies_alpha(25) &&
              body_glow::blue_alpha(200) == 0,
          "blue_alpha");
    // walls.rs ribbon_alpha: 20 a tick to 200, then 5 less (the chi burst).
    check(ribbon_alpha(chi_crescents, 5) == 100 && ribbon_alpha(chi_crescents, 10) == 200 &&
              ribbon_alpha(chi_crescents, 20) == 150 && ribbon_alpha(chi_crescents, 60) == 0,
          "ribbon_alpha");
    const auto shape = ribbon_shape(chi_crescents, 1, 10);
    check(approx(shape[0], 5) && approx(shape[1], 70) && approx(shape[2], 140), "ribbon_shape");
    check(approx(ribbon_top(chi_crescents, 0, 0, 3), 0) && approx(ribbon_top(chi_crescents, 0, 10, 0), 25), "ribbon_top");
    // soul.rs tests: the cones' alpha at 1, 19, 20, 110, 111, 205; the outline.
    check(cone_alpha(1) == 5 && cone_alpha(19) == 95 && cone_alpha(110) == 95 && cone_alpha(111) == 94 &&
              cone_alpha(205) == 0,
          "cone_alpha");
    check(approx(cone_height(27, 0), 27) && approx(cone_height(27, 22), 27 + 2.5 * std::sin(88 * 3.14159265 / 180)), "cone_height");
    check(*comfort_outline(0) == 0 && *comfort_outline(199) == 199 && *comfort_outline(200) == 200 &&
              *comfort_outline(399) == 1 && !comfort_outline(400),
          "comfort_outline");
    // soul.rs mote: alpha 20 a tick to 200, 5 less from 171; theta n (n + 1) / 60.
    check(mote_alpha(1) == 20 && mote_alpha(10) == 200 && mote_alpha(170) == 200 && mote_alpha(171) == 195 &&
              mote_alpha(210) == 0,
          "mote_alpha");
    check(approx(mote_theta(59), 59) && mote_theta(1000) == 359, "mote_theta");
    const auto offset = mote_offset(90);
    check(approx(offset[0], -15) && approx(offset[1], 60), "mote_offset");
    // shafts.rs: the first three open 30 + a to 70, close from 141; the fourth 29 - p.
    check(*shaft_alpha(0, 0) == 31 && *shaft_alpha(0, 39) == 70 && *shaft_alpha(0, 140) == 69 && !shaft_alpha(0, 209) &&
              *shaft_alpha(3, 0) == 29 && !shaft_alpha(3, 29),
          "shaft_alpha");
    check(shaft_radius(0, 50) == 1 && shaft_radius(2, 50) == 2 && approx(shaft_radius(1, 180), 1.5 + 0.5 * std::sin(1.5707963)),
          "shaft_radius");
    // walls.rs arc / bar alphas.
    check(arc_alpha(9) == 90 && arc_alpha(10) == 89 && bar_alpha(9) == 81 && bar_alpha(100) == 0, "cross alphas");
    // guard.rs fade_back: 8 a channel a tick, none once white.
    const auto back = fade_back({0xFF, 0, 0xFF}, 2);
    check(back && approx((*back)[1], 16.0 / 255) && approx((*back)[0], 1), "fade_back");
    check(!fade_back({0, 0, 0}, 32), "fade_back white");

    // The effects: handles, glows and their lengths.
    check(ProceduralFx::handles(424) && ProceduralFx::handles(886) && ProceduralFx::handles(938) &&
              ProceduralFx::handles(719) && !ProceduralFx::handles(1),
          "handles");
    const auto here = [](std::uint32_t) -> std::optional<Vec3> { return Vec3{10, 0, 10}; };
    {
        // body.rs: Soul Link's glow alpha min(e, 200), a second one replaces the first.
        ProceduralFx fx;
        fx.start({424, 7, {}, 0});
        fx.start({424, 7, {}, 50 * tick});
        auto glow = fx.glow(7, 150 * tick);
        check(glow.flags == body_glow::soul && glow.param == 100, "soul glow");
        check(fx.glow(8, 150 * tick).flags == 0, "soul glow other unit");
        check(fx.idle(), "soul does not hold the test back");
        // Its copies: two blue ones 1 and 2 % bigger, players only.
        const auto look = body_glow::look(glow, 0, 1, true);
        check(look.copies.size() == 2 && approx(look.copies[1].scale, 1.02) && look.copies[0].additive, "soul copies");
        check(body_glow::look(glow, 0, 1, false).copies.empty(), "soul copies on monsters");
    }
    {
        // guard.rs Outlined (768): even ticks magenta added on with the
        // outline, odd ones white, to 30; then the magenta fades back.
        ProceduralFx fx;
        fx.start({768, 3, {}, 0});
        const auto even = fx.glow(3, 0);
        check(even.flags == (body_glow::outline | body_glow::additive) && even.tint && approx((*even.tint)[1], 0), "purple even");
        const auto odd = fx.glow(3, tick);
        check(odd.flags == body_glow::outline && odd.tint && approx((*odd.tint)[1], 1), "purple odd");
        const auto after = fx.glow(3, 32 * tick);
        check(after.flags == 0 && after.tint && approx((*after.tint)[1], 16.0 / 255), "purple fades back");
        fx.advance(302 * tick, here);
        check(fx.glow(3, 302 * tick).flags == 0 && !fx.glow(3, 302 * tick).tint && fx.idle(), "purple ends");
    }
    {
        // The chi burst: blue flash and the sliding copies (brawl.rs spread
        // takes over once guard.rs's flash is past), crescents for 49 ticks.
        ProceduralFx fx;
        fx.start({886, 4, {}, 0});
        check(fx.glow(4, 5 * tick).flags == (body_glow::outline | body_glow::additive), "chi flash first");
        check(!fx.idle(), "chi plays");
        const auto meshes = fx.meshes(5 * tick, here);
        check(meshes.size() == 4 && meshes[0].corners.size() == 20 * 6 && meshes[0].additive &&
                  approx(meshes[0].color[3], 120.0 / 255),
              "chi crescents");
        fx.advance(50 * tick, here);
        check(fx.meshes(50 * tick, here).empty(), "chi crescents end");
    }
    {
        // Soul Link: SOUL at tick 1, LINK at 21; the mote leaves at 210.
        ProceduralFx fx;
        fx.start({503, 9, {}, 0});
        fx.advance(30 * tick, here);
        const auto squares = fx.squares(here, {1, 0});
        check(!squares.empty() && squares[0].texture.find("whitelight") != std::string::npos, "soul link mote");
        // The soul lights (506, group C) it lets out live on after the mote.
        for (int t = 31; t <= 1000; ++t) fx.advance(t * tick, here);
        check(fx.idle(), "soul link ends");
    }
    {
        // Renovatio's shafts stay where they were cast; Comfort's cones.
        ProceduralFx fx;
        fx.start({719, 0, {50, 2, 60}, 0});
        const auto meshes = fx.meshes(0, here);
        check(meshes.size() == 4 && meshes[0].corners.size() == 30 && approx(meshes[0].corners[0][1], 2), "renovatio");
        check(approx(meshes[0].corners[2][1], 302) && approx(meshes[0].color[3], 31.0 / 255), "renovatio top and alpha");
        fx.start({488, 5, {}, 0});
        check(fx.glow(5, 100 * tick).flags == body_glow::soul && fx.glow(5, 100 * tick).param == 100, "comfort outline");
    }
    {
        // brawl.rs spread: four copies sliding 4 px a tick, alpha 5 (30 - n).
        const auto look = body_glow::look({body_glow::spread, 10, {}}, 0, 1, true);
        check(look.copies.size() == 4 && approx(look.copies[0].offset[0], 40) && approx(look.copies[0].color[3], 100.0 / 255),
              "spread copies");
    }
    {
        // fx-rest: rn effects.txt `status` rows that start effects drawn here.
        check(fx_proc::status_effects(330) == std::vector<int>{755} && fx_proc::status_effects(360) == std::vector<int>{744} &&
                  fx_proc::status_effects(133) == std::vector<int>{443} && fx_proc::status_effects(1).empty(),
              "status effects");
        // actor.rs swing_spin, draw.rs shake.
        check(approx(body_glow::swing_spin(0), 0) && approx(body_glow::swing_spin(36), 360), "swing spin");
        check(approx(body_glow::shake_edge(0, 5), -5) && approx(body_glow::shake_edge(10, 5), 5), "shake edge");
        // A status going off reaches the prims; the unit's spin adds up.
        ProceduralFx fx;
        auto cloak = fx_proc::Start{744, 7, {}, 0};
        cloak.status = 360;
        fx.start(cloak);
        check(fx.glow(7, 2 * tick).alpha.has_value(), "cloak through ProceduralFx");
        fx.forget_status(7, 360, 2 * tick);
        check(!fx.glow(7, 40 * tick).alpha, "uncloaked");
        fx.start({435, 8, {}, 0});
        check(approx(fx.turn(8, 10 * tick), 330), "windmill turn");
        check(approx(fx_proc::group_d::fire_ball_turn(90, 10), 80) && approx(fx_proc::group_d::fire_ball_turn(270, 0), 270),
              "fire ball turn");
    }
    {
        // fx-rest group e: rn world_fx.rs card_step (line 355), 4 ticks a frame.
        using fx_proc::group_e::card_frame;
        check(card_frame(0, 4, 3, true) == 0 && card_frame(4, 4, 3, true) == 1 && card_frame(11, 4, 3, true) == 2 &&
                  !card_frame(12, 4, 3, true) && card_frame(12, 4, 3, false) == 0, "card frames");
        ProceduralFx fx;
        auto soul = fx_proc::Start{1234, 3, {1, 2, 3}, 0};
        soul.frames = [](const std::string& sprite, int) { return sprite.ends_with("soul_reaper/soul_reaper") ? 18 : 0; };
        fx.start(soul);
        const auto at = [](std::uint32_t) -> std::optional<Vec3> { return Vec3{5, 0, 5}; };
        const fx_proc::PositionOf where = at;
        check(fx.sprites(where, 0).size() == 1 && fx.sprites(where, 4 * tick).at(0).frame == 1, "soul reaper card");
        fx.advance(72 * tick, where);
        check(fx.sprites(where, 72 * tick).empty() && fx.idle(), "soul reaper ends after 18 frames");
        // 1232 Book of Creating Star: the same card (rn star.rs SPIRITS).
        check(ProceduralFx::handles(1232) && ProceduralFx::handles(1202) && ProceduralFx::handles(1203) &&
                  ProceduralFx::handles(783) && ProceduralFx::handles(784),
              "1232, novas and bands drawn in code");
        // rn world_fx/star.rs Nova::at: swelling out (1202), in and out (1203).
        const auto nova = fx_proc::group_e::nova_at(false, 0, 30);
        check(approx(nova.sphere, 1.15 - 1.15 / 30 * 0.5) && nova.alpha == 17 && nova.turn == 3, "1202 first tick");
        const auto advent = fx_proc::group_e::nova_at(true, 0, 60);
        check(approx(advent.sphere, 34.5 - 1.15 / 60 * 0.5 * 465) && approx(advent.outer, 52.5 - 1.75 / 60 * 0.5 * 465) &&
                  approx(advent.inner, advent.outer - 12) && advent.alpha == 510 && advent.turn == 90,
              "1203 first tick");
        check(fx_proc::group_e::nova_at(true, 30, 60).sphere == 0 && fx_proc::group_e::nova_at(true, 30, 60).alpha == 0,
              "1203 collapsed at 30");
        // rn fx/prims/mechanic.rs Band::walls: 20 quads; the first foot at r = sin(n) + 3, turned 3n degrees.
        std::vector<std::array<float, 5>> wall;
        fx_proc::group_e::band_wall({10, 0, 10}, 25, 0, 0, 1, wall);
        const double r = std::sin(3.14159265 / 180) + 3;
        check(wall.size() == 120 && approx(wall[0][0], 10 + r * std::cos(3 * 3.14159265 / 180)) && wall[0][1] == 0 &&
                  approx(wall[2][1], 25 * std::sin(9 * 3.14159265 / 180) * (1 + 0.3 * std::sin(3.14159265 / 180))),
              "784 band wall");
        ProceduralFx field;
        bool stands = true;
        const fx_proc::PositionOf ground = [&](std::uint32_t) -> std::optional<Vec3> {
            return stands ? std::optional<Vec3>(Vec3{10, 0, 10}) : std::nullopt;
        };
        field.start({784, 77, {10, 0, 10}, 0});
        field.start({1202, 0, {10, 0, 10}, 0});
        const auto drawn = field.meshes(tick, ground);
        check(drawn.size() == 3 && drawn[0].additive && drawn[0].texture.ends_with("썬더스톰파티클.tga"), "784 band and 1202 globe");
        field.advance(31 * tick, ground);
        check(field.meshes(31 * tick, ground).size() == 1, "1202 ends after 30 ticks, the band stays");
        stands = false;
        field.advance(32 * tick, ground);
        check(field.meshes(32 * tick, ground).empty(), "784 goes with its unit");

        // Marionette's pink body while its status is on.
        auto pink = fx_proc::Start{396, 4, {}, 0};
        fx.start(pink);
        check(fx.glow(4, tick).flags == 0, "396 needs a status");
        pink.status = 121;
        fx.start(pink);
        const auto glow = fx.glow(4, tick);
        check(glow.flags == (body_glow::additive | body_glow::outline) && glow.tint && approx((*glow.tint)[1], 0x59 / 255.0),
              "396 pink");
        fx.forget_status(4, 121, tick);
        check(fx.glow(4, 2 * tick).flags == 0, "396 off with its status");
        // clientfix E: Kaite's 419 while EFST_KAITE (153) is on: the body at
        // alpha 150 and four blended copies grown by (spread + 5 k) % 20.
        check(fx_proc::status_effects(153) == std::vector<int>{419}, "status 153 plays 419");
        auto kaite = fx_proc::Start{419, 4, {}, 0};
        kaite.status = 153;
        fx.start(kaite);
        const auto reflect = fx.glow(4, 550); // 0.55 s: spread 10
        check(reflect.flags == body_glow::reflect && reflect.param >= 999 && reflect.param <= 1000, "419 reflect glow");
        const auto kaite_look = body_glow::look(reflect, 0, 1, true);
        check(kaite_look.copies.size() == 4 && !kaite_look.copies[0].additive && approx(kaite_look.copies[0].grow, 15) &&
                  approx(kaite_look.copies[0].color[3], 25.0 / 255) && approx(kaite_look.copies[1].grow, 0) &&
                  approx(kaite_look.body.color[3], 150.0 / 255),
              "419 copies");
        fx.forget_status(4, 153, tick);
        check(fx.glow(4, 2 * tick).flags == 0, "419 off with its status");
        // The Sage's looks: four ribbons at the cell, 110 ticks.
        fx.start({236, 0, {10, 0, 10}, 0});
        const auto ribbons = fx.meshes(5 * tick, where);
        check(ribbons.size() == 4 && ribbons[0].texture == "data/texture/effect/ring_blue.tga" && !ribbons[0].additive,
              "deluge look");
        check(fx.meshes(111 * tick, where).empty(), "look ends at 110");
        // rn effects.rs bloom (line 1769): a short aura starts band k 5k late at alpha 0, restarts at 3.37 / 74, +10 a tick.
        using fx_proc::group_e::bloom;
        check(!bloom(0, 0, 60, 0) && !bloom(0, 1, 60, 4), "bloom starts dark and late");
        const auto b = bloom(0, 0, 60, 1);
        check(b && approx(b->alpha, 10) && approx(b->radius, 3.44f) && approx(b->lean, 73),
              "bloom tick 1");
        ProceduralFx auras;
        auras.start({564, 0, {0, 0, 0}, 0});
        const auto m = auras.meshes(3 * tick, where);
        check(m.size() == 2 && m[0].additive && m[0].texture == "data/texture/effect/ring_red.tga" && m[0].corners.size() == 120,
              "homun casting bands");
        auras.advance(61 * tick, where);
        check(auras.idle(), "homun casting ends at 60");
    }
    {
        // EF_BUNSINJYUTSU 617 (open-midgard RagEffect.cpp ProcessMakeBlur2, behaviour only): the body turns
        // (155, 155, 255) until EFST_BUNSINJYUTSU 207 goes off; the status starts it too, once.
        ProceduralFx fx;
        check(ProceduralFx::handles(617), "617 handled");
        check(fx_proc::status_effects(207) == std::vector<int>{617}, "207 plays 617");
        fx.start({617, 9, {}, 0});
        fx.start({617, 9, {}, 2 * tick});
        const auto g = fx.glow(9, 5 * tick);
        check(g.tint && approx((*g.tint)[0], 155.0f / 255) && approx((*g.tint)[1], 155.0f / 255) && approx((*g.tint)[2], 1),
              "617 tint");
        check(!fx.glow(10, 5 * tick).tint, "617 other unit");
        check(fx.idle(), "617 does not hold the effect test");
        fx.forget_status(9, 207, 6 * tick);
        check(!fx.glow(9, 7 * tick).tint, "617 off with its status");
    }
    if (failures) std::fprintf(stderr, "%d failures\n", failures);
    return failures ? 1 : 0;
}
