#include "effects/fx_prims/group_f.hpp"

#include "effects/fx_procedural.hpp"

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
// Each look is started by the status that shows it (rn fx/effects.txt
// `status` rows, played by rn game.rs Game::status, around line 2440) and
// goes with Prim::forget_status (rn effects.rs forget_status, line 6361:
// worlds.remove_status).
//   1214-1217 the stance glyphs (SJ_SUNSTANCE / LUNARSTANCE / STARSTANCE /
//     UNIVERSESTANCE, EFST 1040 / 1038 / 1043 / 1039; effects.txt lines
//     5572-5576): fx/world_fx/star.rs Glyphs (line 548): three 6 x 6 cards
//     circling the unit 8 out and 10 up, 0.02 rad an update, added on; 1214
//     sun, 1215 lunar, 1216 star, 1217 all three. A status packet starts them
//     afresh (star.rs restarts_on_status, line 138).
//   1005 Moonlight Fantasy's fog (OB_OBOROGENSOU, EFST 659; line 5534):
//     fx/world_fx/ninja.rs Orbs (line 206) with the fog's look (line 131):
//     ten puffs of fog1.tga, each two blended squares, 4 out and 8 up, a
//     quarter degree an update, fading in by 1 an update to 201. Started
//     afresh by a status packet (ninja.rs restarts_on_status, line 70).
//   1097 Tuna Party's tuna (SU_TUNAPARTY, EFST 919; line 5570):
//     fx/world_fx/summoner.rs Orbit::tuna (line 175): su_tunaparty circling
//     10 out and 10 up, 0.05 rad an update, its frame of 8 by tuna_frame. A
//     status packet keeps the running copy (the launch is unique and the tuna
//     does not restart, effects.rs line 4014).
//   1003 Zangetsu (OB_ZANGETSU, EFST 657; line 5533): src/actor.rs
//     status_body (line 2488): GLOW_BLUE with alpha 160 while the status is on.
//   963 the dark grey (EFST 606, 655, 659; lines 5528-5535): fx/prims/guard.rs
//     grey (line 536): the body #696969 while on; once any of 606 / 655 / 659
//     goes off (effects.rs forget_status, line 6367) it drifts back to white
//     by 8 a tick (fade_back) and is gone after 19 ticks.

#include <algorithm>
#include <cmath>
#include <numbers>
#include <optional>
#include <string>
#include <vector>

namespace fx_proc {

namespace {

enum : int {
    zangetsu_body = 1003, // rn actor.rs status_body
    fog = 1005,           // rn world_fx/ninja.rs FOG (line 16)
    tuna = 1097,          // rn world_fx/summoner.rs TUNA (line 11)
    grey_body = 963,      // rn effects.rs GREY_BODY (line 2982)
    sun_stance = 1214,    // rn world_fx/star.rs STANCES (line 33)
    universe_stance = 1217,
};

// rn world_fx/star.rs STANCE_TEXTURES (line 64).
constexpr std::array<const char*, 3> stance_textures{
    "data/texture/effect/sun_stance/sun_stance.tga",
    "data/texture/effect/sun_stance/lunar_stance.tga",
    "data/texture/effect/sun_stance/star_stance.tga",
};
// rn star.rs Glyphs::begin: padded_ratio of the picture on its power-of-two
// surface. twRO's three stance pictures are 50 x 50 (data.grf), so 50 / 64;
// this client's textures are not padded, so the card is that share of 6.
constexpr float stance_fill = 50.0f / 64.0f;
constexpr const char* fog_texture = "data/texture/effect/fog1.tga";             // rn ninja.rs look (line 131)
constexpr const char* tuna_sprite = "data/sprite/이팩트/su_tunaparty/su_tunaparty"; // rn summoner.rs Orbit::tuna
// rn guard.rs GREY (line 184) and the 19 ticks ungrey keeps a fading grey (line 549).
constexpr std::array<int, 3> grey_rgb{105, 105, 105};
constexpr std::uint32_t grey_fade_ticks = 19;
constexpr int fog_puffs = 10; // rn ninja.rs Orbs::begin: n = 10 for the fog

constexpr float pi = std::numbers::pi_v<float>;

struct Look {
    int id;
    std::uint32_t unit;
    std::uint32_t status;
    Vec3 at;
    double start_ms;
    std::array<int, fog_puffs> phases{}; // the fog's p, drawn at its start
};

struct Grey {
    std::uint32_t unit;
    std::optional<double> ended_ms;
};

struct Body {
    std::uint32_t unit;
    std::uint32_t status;
};

bool is_stance(int id) { return id >= sun_stance && id <= universe_stance; }

class Group final : public Prim {
public:
    bool handles(int id) const override {
        return is_stance(id) || id == fog || id == tuna || id == zangetsu_body || id == grey_body;
    }

    void start(const Start& s, const std::function<std::uint32_t(std::uint32_t)>& rand) override {
        if (s.id == zangetsu_body) {
            // rn actor.rs glow (line 2816): only a status's effect changes the body; a second packet adds no copy.
            if (!s.status) return;
            std::erase_if(bodies_, [&](const Body& b) { return b.unit == s.unit && b.status == s.status; });
            bodies_.push_back({s.unit, s.status});
            return;
        }
        if (s.id == grey_body) {
            // rn effects.rs line 4841: a status plays it (guard.grey replaces the unit's copy).
            if (!s.status) return;
            std::erase_if(greys_, [&](const Grey& g) { return g.unit == s.unit; });
            greys_.push_back({s.unit, std::nullopt});
            return;
        }
        const bool same = [&] {
            return std::ranges::any_of(looks_, [&](const Look& l) { return l.id == s.id && l.unit == s.unit && s.unit; });
        }();
        if (s.id == tuna && same) return; // rn effects.rs line 4016: a unique launch keeps its copy
        // rn effects.rs line 4021: the stances and the fog start afresh.
        std::erase_if(looks_, [&](const Look& l) { return l.id == s.id && l.unit == s.unit && s.unit; });
        Look look{s.id, s.unit, s.status, s.at, s.now_ms};
        if (s.id == fog) {
            // rn ninja.rs set_count (line 194): each puff draws its phase, then its step (0 for the fog).
            for (auto& p : look.phases) {
                p = int(rand(360));
                (void)rand(3);
            }
        }
        looks_.push_back(look);
    }

    void advance(double now_ms, const PositionOf& position_of) override {
        const auto gone = [&](std::uint32_t unit) { return unit && position_of && !position_of(unit); };
        std::erase_if(looks_, [&](const Look& l) { return gone(l.unit); });
        std::erase_if(bodies_, [&](const Body& b) { return gone(b.unit); });
        std::erase_if(greys_, [&](const Grey& g) {
            return gone(g.unit) || (g.ended_ms && passes(*g.ended_ms, now_ms) > grey_fade_ticks);
        });
    }

    void squares(const Frame& frame, std::vector<Square>& out) const override {
        for (const auto& l : looks_) {
            if (l.id == tuna) continue;
            const auto n = passes(l.start_ms, frame.now_ms);
            if (n == 0) continue;
            Vec3 feet = l.at;
            if (l.unit && frame.position_of) {
                const auto now = (*frame.position_of)(l.unit);
                if (!now) continue;
                feet = *now;
            }
            if (is_stance(l.id)) {
                // rn star.rs Glyphs::draw (line 590): a 6 x 6 card from (-3, 3), its picture's share of it, added on.
                const float w = 6 * stance_fill;
                for (int i = 0; i < 3; ++i) {
                    Square sq;
                    sq.texture = l.id == universe_stance ? stance_textures[std::size_t(i)]
                                                         : stance_textures[std::size_t(l.id - sun_stance)];
                    sq.at = group_f::glyph_centre(feet, i, n);
                    sq.corners = {{{-3, 3}, {-3 + w, 3}, {-3, 3 - w}, {-3 + w, 3 - w}}};
                    sq.additive = true;
                    out.push_back(std::move(sq));
                }
                continue;
            }
            // rn ninja.rs Orbs::draw (line 224): the two quads of each puff, blended, white.
            for (int i = 0; i < fog_puffs; ++i) {
                for (int k = 0; k < 2; ++k) {
                    const auto puff = group_f::fog_puff(i, k, l.phases[std::size_t(i)], n);
                    if (puff.alpha <= 0) continue;
                    Square sq;
                    sq.texture = fog_texture;
                    sq.at = group_f::yawed(feet, puff.offset, frame.right);
                    const float h = puff.half;
                    sq.corners = {{{-h, h}, {h, h}, {-h, -h}, {h, -h}}};
                    sq.color = {1, 1, 1, puff.alpha / 255};
                    out.push_back(std::move(sq));
                }
            }
        }
    }

    void sprites(const Frame& frame, std::vector<SpriteDraw>& out) const override {
        for (const auto& l : looks_) {
            if (l.id != tuna) continue;
            const auto n = passes(l.start_ms, frame.now_ms);
            if (n == 0) continue;
            Vec3 feet = l.at;
            if (l.unit && frame.position_of) {
                const auto now = (*frame.position_of)(l.unit);
                if (!now) continue;
                feet = *now;
            }
            // rn summoner.rs Orbit::update (line 190) and offset (line 184): a += 0.05 an update, 10 out, 10 up.
            const float a = 0.05f * float(n);
            SpriteDraw d;
            d.sprite = tuna_sprite;
            d.frame = group_f::tuna_frame(a, frame.yaw);
            d.at = {feet[0] + 10 * std::sin(a), feet[1] + 10, feet[2] + 10 * std::cos(a)};
            out.push_back(std::move(d));
        }
    }

    body_glow::Glow glow(std::uint32_t unit, double now_ms) const override {
        body_glow::Glow out;
        if (std::ranges::any_of(bodies_, [&](const Body& b) { return b.unit == unit; })) {
            // rn actor.rs status_body (line 2488): GLOW_BLUE | 160 << PARAM_SHIFT.
            out.flags = body_glow::blue;
            out.param = 160;
        }
        for (const auto& g : greys_) {
            if (g.unit != unit) continue;
            // rn guard.rs body_tint (line 636).
            if (!g.ended_ms) {
                out.tint = body_glow::Rgb{grey_rgb[0] / 255.0f, grey_rgb[1] / 255.0f, grey_rgb[2] / 255.0f};
            } else {
                const auto p = passes(*g.ended_ms, now_ms);
                out.tint = fade_back(grey_rgb, p ? p - 1 : 0);
            }
            break;
        }
        return out;
    }

    void forget_status(std::uint32_t unit, std::uint32_t status, double now_ms) override {
        std::erase_if(looks_, [&](const Look& l) { return l.unit == unit && l.status == status; });
        std::erase_if(bodies_, [&](const Body& b) { return b.unit == unit && b.status == status; });
        // rn effects.rs forget_status (line 6367): Granitic Armor, Kyomu or Gensou going off fades the grey.
        if (status == 606 || status == 655 || status == 659) {
            for (auto& g : greys_) {
                if (g.unit == unit && !g.ended_ms) g.ended_ms = now_ms;
            }
        }
    }

    bool idle() const override { return looks_.empty() && greys_.empty(); } // the blue copies last while their status does

    void clear() override {
        looks_.clear();
        bodies_.clear();
        greys_.clear();
    }

private:
    std::vector<Look> looks_;
    std::vector<Body> bodies_;
    std::vector<Grey> greys_;
};

} // namespace

namespace group_f {

Vec3 glyph_centre(Vec3 feet, int i, std::uint32_t n) {
    // rn star.rs Glyphs::begin (line 577): phi 0, 120, 240 degrees; update (line 585): + 0.02; centre (line 571).
    const float phi = float(i) * 2 * pi / 3 + 0.02f * float(n);
    return {feet[0] + 8 * std::sin(phi), feet[1] + 10, feet[2] + 8 * std::cos(phi)};
}

Puff fog_puff(int i, int k, int p, std::uint32_t n) {
    // rn ninja.rs set_count (line 194): theta 360 / 10 apart; Piece::step (line 160) run n times with b = 0,
    // so p stays and theta grows 5 x 0.05 degrees an update, less 360 past 360.
    float theta = float(36 * i);
    for (std::uint32_t t = 0; t < n; ++t) {
        theta += 5 * 0.05f;
        if (theta > 360) theta -= 360;
    }
    const float s = std::sin(float(p) * pi / 180);
    const float half = 6.0f * ((k == 0 ? 1.1f : 1.0f) + 0.1f * s);
    const float radius = 4.0f + 0.6f * s;
    const float alpha = float(std::min<std::uint32_t>(n, 201)); // + 1 while c <= 200
    const float th = theta * pi / 180;
    return {{radius * std::cos(th), 8.0f, radius * std::sin(th)}, half, alpha};
}

int tuna_frame(float a, float longitude) {
    // rn summoner.rs tuna_frame (line 133).
    float d = std::fmod(std::fmod(a * 180 / pi, 360.0f) + 360.0f, 360.0f) -
              std::fmod(std::fmod(longitude, 360.0f) + 360.0f, 360.0f);
    if (d < 0) d += 360;
    const int frame = int(std::trunc((d - 157.5f) / 45.0f));
    return frame < 0 ? frame + 8 : frame;
}

Vec3 yawed(Vec3 point, Vec3 offset, std::array<float, 2> right) {
    // rn world_fx.rs yawed (line 224) and Eye::ground_forward: the forward on the ground is right x up,
    // (-right.z, right.x) in this shared world frame (fx_proc_types.hpp).
    const std::array<float, 2> forward{-right[1], right[0]};
    return {point[0] + right[0] * offset[0] - forward[0] * offset[2], point[1] + offset[1],
            point[2] + right[1] * offset[0] - forward[1] * offset[2]};
}

} // namespace group_f

std::unique_ptr<Prim> make_group_f() { return std::make_unique<Group>(); }

} // namespace fx_proc
