#include "effects/fx_prims/group_g.hpp"

#include "effects/fx_procedural.hpp"

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
//   791 EF_COLDTHROW, NC_COLDSLOWER (skill 2260; rn fx/effects.txt line 5288
//     "ground 2260 caster 791", line 5659 length 200): rn fx/prims/snow.rs
//     Snow::cold_slower (line 196), launched on the caster and aimed at the
//     skill's cell (rn events.rs MapEvent::GroundSkill, game.rs cold_slower
//     line 2221). Three prims of four flakes of E9_snow03.tga, each thrown
//     from the caster's feet at that moment toward the cell, five trailing
//     copies a flake, added on (snow.rs quads, line 298); the caster flickers
//     blue and white on ticks 6-40 and its colour fades back after
//     (ColdSlower::glow / body_tint, lines 112-125). Not ported: the sound
//     (ice_titan_attack, effects.txt line 2006).

#include <algorithm>
#include <cmath>
#include <numbers>
#include <string>
#include <vector>

namespace fx_proc {

namespace group_g {

int bearing(float dx, float dz) {
    const double length = std::hypot(double(dx), double(dz));
    if (length == 0) return 180;
    const double x = double(dx) / length;
    int degrees = 180;
    for (int d = 0; d <= 180; ++d) {
        if (std::cos(double(d) * std::numbers::pi / 180) <= x) {
            degrees = d;
            break;
        }
    }
    return dz < 0 ? 360 - degrees : degrees;
}

int flake_alpha(std::uint32_t n) {
    if (n < 10) return int(25 * n);
    if (n <= 40) return 225;
    return std::max(225 - 5 * int(n - 40), 0);
}

std::array<std::array<float, 2>, 4> flake_corners(float r, float spin) {
    // rn snow.rs PIXELS_PER_UNIT (line 10): 7 sprite pixels a unit.
    constexpr float pixels_per_unit = 7;
    const auto corner = [&](float angle) {
        const float a = std::fmod(std::fmod(angle, 360.0f) + 360.0f, 360.0f) * std::numbers::pi_v<float> / 180;
        return std::array<float, 2>{r * pixels_per_unit * std::cos(a), r * pixels_per_unit * std::sin(a)};
    };
    // c0..c3 at spin, spin - 90, spin - 180, spin - 270; uv (0,0) at c2,
    // (1,0) at c3, (1,1) at c0, (0,1) at c1.
    return {corner(spin - 180), corner(spin - 270), corner(spin), corner(spin - 90)};
}

} // namespace group_g

namespace {

constexpr int cold_throw = 791;                                       // rn snow.rs (EF_COLDTHROW, effects.rs line 2541)
constexpr const char* snow_texture = "data/texture/effect/E9_snow03.tga"; // rn snow.rs SNOW_TEXTURE (line 12)
constexpr std::uint32_t life_ticks = 200;                             // rn snow.rs advance: kept while ticks <= 200
// rn snow.rs FLAKE_COLORS (line 23): #3737FF, #6969FF, #4B4BFF, #5555FF.
constexpr std::array<std::array<float, 3>, 4> flake_colors{{
    {55.0f / 255, 55.0f / 255, 1}, {105.0f / 255, 105.0f / 255, 1}, {75.0f / 255, 75.0f / 255, 1}, {85.0f / 255, 85.0f / 255, 1}}};
// rn world.rs EffectQuad corners are sprite pixels: 35 to a cell of 5 units
// (the same factor as fx_prims/group_c.cpp pixel).
constexpr float pixel = 5.0f / 35.0f;

struct Flake {
    float size, spin;
    int heading;
    std::uint32_t span;
};

struct Throw {
    std::uint32_t unit;
    Vec3 place;
    float distance;
    double start_ms;
    std::array<std::array<float, 3>, 3> colors{};
    std::array<std::array<Flake, 4>, 3> flakes{};
};

class Group final : public Prim {
public:
    bool handles(int id) const override { return id == cold_throw; }

    void start(const Start& s, const std::function<std::uint32_t(std::uint32_t)>& rand) override {
        // rn snow.rs cold_slower (line 196): P the feet, A the aim (the cell;
        // the feet again with none), D the distance, b the bearing of P - A.
        const Vec3 aim = s.target.value_or(s.at);
        Throw t{s.unit, s.at, std::hypot(s.at[0] - aim[0], s.at[2] - aim[2]), s.now_ms};
        const int b = group_g::bearing(s.at[0] - aim[0], s.at[2] - aim[2]);
        for (std::size_t i = 0; i < 3; ++i) {
            for (std::size_t k = 0; k < 4; ++k) {
                const float size = 2.5f + 0.08f * float(rand(21));
                const auto m = rand(4);
                if (k == 0) t.colors[i] = flake_colors[std::min<std::uint32_t>(m, 3)];
                const float spin = float(rand(360));
                int h = b + 160 + int(rand(41));
                if (h >= 360) h -= 360;
                (void)rand(360); // rn: a draw it does not use
                const std::uint32_t span = 60 - rand(21);
                t.flakes[i][k] = {size, spin, h, span};
            }
        }
        throws_.push_back(t);
    }

    void advance(double now_ms, const PositionOf&) override {
        std::erase_if(throws_, [&](const Throw& t) { return age(t, now_ms) > life_ticks; });
    }

    void squares(const Frame& frame, std::vector<Square>& out) const override {
        for (const auto& t : throws_) {
            const auto n = age(t, frame.now_ms);
            const int alpha = group_g::flake_alpha(n);
            if (alpha <= 0) continue;
            for (std::size_t i = 0; i < 3; ++i) {
                for (const auto& f : t.flakes[i]) {
                    // rn Flake::step: the spin goes up 1 a step.
                    const auto px = group_g::flake_corners(f.size, std::fmod(f.spin + float(n), 360.0f));
                    const auto world = [](std::array<float, 2> p) { return std::array<float, 2>{p[0] * pixel, -p[1] * pixel}; };
                    const float rad = float(f.heading) * std::numbers::pi_v<float> / 180;
                    for (int j = 0; j < 5; ++j) {
                        // rn snow.rs quads (line 315): five copies, the later ones fainter and 2 units back.
                        const int copy = j == 0 ? alpha : alpha - 100 - 20 * j;
                        if (copy <= 0) continue;
                        const float s = std::max(t.distance * float(n) / float(f.span) - 2.0f * float(j), 0.0f);
                        Square sq{snow_texture, {t.place[0] + s * std::cos(rad), t.place[1] + 12, t.place[2] + s * std::sin(rad)}, 0,
                                  {t.colors[i][0], t.colors[i][1], t.colors[i][2], float(copy) / 255}, true, std::nullopt};
                        sq.corners = std::array<std::array<float, 2>, 4>{world(px[0]), world(px[1]), world(px[3]), world(px[2])};
                        out.push_back(std::move(sq));
                    }
                }
            }
        }
    }

    body_glow::Glow glow(std::uint32_t unit, double now_ms) const override {
        body_glow::Glow out;
        for (const auto& t : throws_) {
            if (t.unit != unit || !unit) continue;
            // rn snow.rs ColdSlower::glow / body_tint: e the whole ticks since the start.
            const auto e = std::uint32_t(std::max(0.0, std::floor((now_ms - t.start_ms) / tick_ms)));
            if (e >= 6 && e <= 40) {
                out.flags = e % 2 == 0 ? body_glow::outline | body_glow::additive : body_glow::outline;
                out.tint = e % 2 == 0 ? body_glow::Rgb{0, 0, 1} : body_glow::Rgb{1, 1, 1};
            } else if (e > 40) {
                out.tint = fade_back({0, 0, 255}, e - 40);
            }
            break;
        }
        return out;
    }

    bool idle() const override { return throws_.empty(); }
    void clear() override { throws_.clear(); }

private:
    // rn snow.rs: made and stepped once on the first tick, then a step a tick
    // (advance: while ticks <= e), so n = e + 1 steps by now.
    static std::uint32_t age(const Throw& t, double now_ms) { return std::max<std::uint32_t>(1, passes(t.start_ms, now_ms)); }

    std::vector<Throw> throws_;
};

} // namespace

std::unique_ptr<Prim> make_group_g() { return std::make_unique<Group>(); }

} // namespace fx_proc
