#include "effects/fx_prims/group_i.hpp"

// fx-proc group i (client batch 11). Ported from rustnarok-client (MIT OR
// Apache-2.0), cited as rn with paths under its src/:
//   310 EF_SPRINKLESAND (TF_SPRINKLESAND): fx/prims/first.rs SPRINKLE_SAND
//     (line 58): 80 specks of thunder_center.bmp in #FAFA96, added on and
//     mirrored, scattered round the feet (start, lines 364-385), each rising
//     and drifting from its first step on, turning 5 degrees a tick back,
//     fading in and out (sparkle_alpha, line 178; squares, lines 768-786).
//     They stay where the effect started (not following, line 437); the
//     effect lasts 300 ticks (length, line 142).
//   991 Shadow Trampling's square (KG_KAGEHUMI): fx/world_fx/ninja.rs Frame
//     (lines 524-548): SquareRange.tga lying 1 unit over the feet, 17.5 units
//     to the half side along the camera's right and forward on the ground,
//     #5C5C5C blended, for 300 ticks.
//   1002 Swirling Petal's petals (KO_HUUMARANKA): ninja.rs Petals (lines
//     417-466): 50 sakura01 cards from 40 units over the point, each its own
//     size, fall, turn and heading, falling and drifting 0.2 a tick, alpha
//     250 less 3 a tick, for 300 ticks. rn steps a card's frame once a drawn
//     frame (delay 0, Petals::frame); here once a 16 ms tick (an inference:
//     the frame rate rn draws at is not fixed).
// rn draws these from their first update on (world_fx.rs WorldFx::drawn).
//   514 EF_GI_EXPLOSION (MO_BALKYOUNG, client batch 12): no rustnarok or
//     roBrowserLegacy drawing. From open-midgard (GPL; behaviour only, no
//     code taken) src/world/RagEffect.cpp: ApplyGiExplosion (line 24408) on
//     the first tick, UpdateGiExplosionPrimitive (each tick) and
//     RenderHealCasting (line 3772): four bands of ring_blue.tga round the
//     unit, 315 degrees from a random start, 4 degrees more a tick; foot
//     radius 20 - 0.5 x band, 0.2 less a tick; leaning out at 50 degrees, up
//     to 15 high (sin of the tick x 15 x sin(9 x point), held once full);
//     alpha 8 more a tick to 160; #6464FF added on (CastingSizeRgb /
//     CastingSizeBlend for size 4, lines 3572-3650); 300 ticks
//     (RagEffectDurationTable.generated.inc).

#include <algorithm>
#include <cmath>
#include <numbers>
#include <random>
#include <string>
#include <vector>

namespace fx_proc {

namespace group_i {
float sparkle_alpha(std::uint32_t a) {
    if (a <= 1) return 0;
    if (a <= 10) return 15.0f * float(a - 1);
    return std::max(0.0f, 135.0f - 3.0f * float(a - 10));
}
std::vector<std::array<float, 5>> gi_band(int band, int rot_start, std::uint32_t process) {
    constexpr float deg = std::numbers::pi_v<float> / 180;
    // UpdateGiExplosionPrimitive: height of point j, held once it reaches its cap.
    const float max_height = 15, rise = 50 * deg;
    const auto height = [&](int j) {
        const float cap = max_height * std::sin(float(9 * j) * deg);
        const float grown = max_height * std::sin(float(std::min<std::uint32_t>(process, 90)) * deg) * std::sin(float(9 * j) * deg);
        return std::max(0.0f, std::min(cap, grown));
    };
    const float distance = 20.0f - 0.5f * float(band) - 0.2f * float(process);
    const int turn = (rot_start + 4 * int(process)) % 360;
    std::vector<std::array<float, 5>> out;
    std::array<float, 3> prev_base{}, prev_top{};
    for (int j = 0, count = 0; j < 21; ++j, count += 15) {
        const float angle = float((count + turn) % 360) * deg;
        const float c = std::cos(angle), s = std::sin(angle), h = height(j);
        const std::array<float, 3> base{c * distance, 0, s * distance};
        const std::array<float, 3> top{c * (distance + std::cos(rise) * h), std::sin(rise) * h,
                                       s * (distance + std::cos(rise) * h)};
        if (j > 0) {
            const float u0 = float(j - 1) / 21, u1 = float(j) / 21;
            const auto put = [&](const std::array<float, 3>& q, float u, float v) { out.push_back({q[0], q[1], q[2], u, v}); };
            put(prev_base, u0, 1);
            put(base, u1, 1);
            put(top, u1, 0);
            put(prev_top, u0, 0);
            put(top, u1, 0);
            put(prev_base, u0, 1);
        }
        prev_base = base;
        prev_top = top;
    }
    return out;
}
} // namespace group_i

namespace {
using Rand = std::function<std::uint32_t(std::uint32_t)>;

enum : int {
    sprinkle_sand = 310, // rn first.rs SPRINKLE_SAND (line 58)
    shadow_square = 991, // rn world_fx/ninja.rs SQUARE (line 22)
    petals_id = 1002,    // ninja.rs PETALS (line 20)
    gi_explosion = 514,  // EF_GI_EXPLOSION, client batch 12 (open-midgard behaviour)
};
constexpr std::uint32_t gi_ticks = 300;

constexpr float deg = std::numbers::pi_v<float> / 180;
constexpr std::uint32_t sprinkle_ticks = 300;       // first.rs length (line 142)
constexpr std::uint32_t square_ticks = 300;         // ninja.rs Frame::begin
constexpr std::uint32_t petal_ticks = 300;          // ninja.rs Petals::begin
constexpr float square_half = 17.5f, square_lift = 1.0f, square_colour = 92.0f / 255; // ninja.rs lines 526-528
constexpr const char* thunder_center = "data/texture/effect/thunder_center.bmp";    // first.rs THUNDER_CENTER (line 34)
constexpr const char* square_texture = "data/texture/effect/SquareRange.tga";       // ninja.rs FRAME (line 26)
constexpr const char* petal_sprite = "data/sprite/\xec\x9d\xb4\xed\x8c\xa9\xed\x8a\xb8/sakura01"; // ninja.rs PETAL (line 28), 이팩트

struct Speck {
    std::uint32_t born;
    float radius, x, z, speed, rise, direction;
};

struct Sprinkle {
    Vec3 at;
    double start_ms;
    std::vector<Speck> specks;
};

struct Square {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
};

struct GiBands {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::array<int, 4> rot_start;
};

struct Petal {
    float scale, fall, spin, heading;
};

struct Petals {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    int frames;
    std::vector<Petal> petals;
};

class Group final : public Prim {
public:
    explicit Group(Rand rand) : rand_(std::move(rand)) {}

    bool handles(int id) const override { return id == sprinkle_sand || id == shadow_square || id == petals_id || id == gi_explosion; }

    void start(const Start& s, const Rand& rand) override {
        const auto& draw = rand_ ? rand_ : rand;
        if (s.id == sprinkle_sand) {
            // rn first.rs start (lines 364-385): per speck its delay, half-diagonal, place round the
            // feet, speed and rise; then a direction each, in the order of their first steps.
            Sprinkle sprinkle{s.at, s.now_ms, {}};
            for (int i = 0; i < 80; ++i) {
                const int delay = int(draw(10)) - 10;
                const float radius = 0.1f + 0.03f * float(draw(16));
                const float x = s.at[0] + float(draw(9)) - 4.0f;
                const float z = s.at[2] + float(draw(9)) - 4.0f;
                const float speed = 0.01f * float(draw(10));
                const float rise = 0.2f + 0.01f * float(draw(40));
                sprinkle.specks.push_back({std::uint32_t(-delay), radius, x, z, speed, rise, 0});
            }
            std::vector<std::size_t> order(sprinkle.specks.size());
            for (std::size_t i = 0; i < order.size(); ++i) order[i] = i;
            std::stable_sort(order.begin(), order.end(), [&](std::size_t a, std::size_t b) {
                return sprinkle.specks[a].born < sprinkle.specks[b].born;
            });
            for (const auto index : order) sprinkle.specks[index].direction = float(draw(360));
            sprinkles_.push_back(std::move(sprinkle));
        } else if (s.id == gi_explosion) {
            GiBands g{s.unit, s.at, s.now_ms, {}};
            for (auto& r : g.rot_start) r = int(draw(360));
            gis_.push_back(g);
        } else if (s.id == shadow_square) {
            squares_.push_back({s.unit, s.at, s.now_ms});
        } else if (s.id == petals_id) {
            // rn ninja.rs Petals::begin (line 433): per petal its size, fall, turn and heading.
            Petals petals{s.unit, s.at, s.now_ms, 0, {}};
            const int n = s.frames ? s.frames(petal_sprite, 0) : 0;
            petals.frames = n > 0 ? n : 1;
            for (int i = 0; i < 50; ++i) {
                const float scale = float(draw(6) + 22) / 70.0f;
                const float fall = float(draw(3) + 2) * 0.15f;
                const float spin = float(draw(360));
                const float heading = float(draw(360));
                petals.petals.push_back({scale, fall, spin, heading});
            }
            petals_.push_back(std::move(petals));
        }
    }

    void advance(double now_ms, const PositionOf& position_of) override {
        std::erase_if(sprinkles_, [&](const Sprinkle& e) { return passes(e.start_ms, now_ms) > sprinkle_ticks; });
        const auto gone = [&](std::uint32_t unit) { return unit && position_of && !position_of(unit); };
        std::erase_if(squares_, [&](const Square& e) { return passes(e.start_ms, now_ms) > square_ticks || gone(e.unit); });
        std::erase_if(gis_, [&](const GiBands& e) { return passes(e.start_ms, now_ms) > gi_ticks || gone(e.unit); });
        std::erase_if(petals_, [&](const Petals& e) { return passes(e.start_ms, now_ms) > petal_ticks || gone(e.unit); });
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        // rn ninja.rs Frame::draw and padded (line 91): corners (-1, 1), (1, 1), (-1, -1), (1, -1)
        // along the ground's right and forward at uv (0, 0), (1, 0), (0, 1), (1, 1); two triangles.
        const std::array<float, 2> right = frame.right, forward{-right[1], right[0]};
        for (const auto& e : squares_) {
            if (passes(e.start_ms, frame.now_ms) == 0) continue;
            Vec3 at = place(e.unit, e.at, frame);
            const Vec3 c{at[0], at[1] + square_lift, at[2]};
            const auto corner = [&](float cx, float cy, float u, float v) -> std::array<float, 5> {
                return {c[0] + (right[0] * cx + forward[0] * cy) * square_half, c[1],
                        c[2] + (right[1] * cx + forward[1] * cy) * square_half, u, v};
            };
            const std::array<std::array<float, 5>, 4> q{corner(-1, 1, 0, 0), corner(1, 1, 1, 0), corner(-1, -1, 0, 1),
                                                         corner(1, -1, 1, 1)};
            Mesh mesh;
            mesh.texture = square_texture;
            mesh.color = {square_colour, square_colour, square_colour, 1};
            for (const int k : {0, 1, 2, 2, 1, 3}) mesh.corners.push_back(q[std::size_t(k)]);
            out.push_back(std::move(mesh));
        }
        for (const auto& e : gis_) {
            const auto process = passes(e.start_ms, frame.now_ms);
            if (process == 0 || process > gi_ticks) continue;
            const Vec3 at = place(e.unit, e.at, frame);
            for (int band = 0; band < 4; ++band) {
                Mesh mesh;
                mesh.texture = "data/texture/effect/ring_blue.tga";
                const float alpha = float(std::min<std::uint32_t>(160, 8 * std::min<std::uint32_t>(process, 30)));
                mesh.color = {0x64 / 255.0f, 0x64 / 255.0f, 1, alpha / 255};
                mesh.additive = true;
                for (const auto& p : group_i::gi_band(band, e.rot_start[std::size_t(band)], process)) {
                    mesh.corners.push_back({at[0] + p[0], at[1] + p[1], at[2] + p[2], p[3], p[4]});
                }
                out.push_back(std::move(mesh));
            }
        }
    }

    void squares(const Frame& frame, std::vector<fx_proc::Square>& out) const override {
        // rn first.rs squares (lines 768-786) and effects.rs (line 7349): a square of half-diagonal
        // radius x 7 px turned by spin, its corners in QUAD_UV order, mirrored: 2, 3, 0, 1.
        for (const auto& e : sprinkles_) {
            const auto p = passes(e.start_ms, frame.now_ms);
            if (p == 0) continue;
            const auto tick = p - 1;
            for (const auto& speck : e.specks) {
                if (tick < speck.born) continue;
                const auto a = tick - speck.born + 1;
                if (a < 2 || a > 54) continue;
                const float steps = float(a);
                const float sn = std::sin(speck.direction * deg), cs = std::cos(speck.direction * deg);
                const float spin = std::fmod(std::fmod(-5.0f * steps, 360.0f) + 360.0f, 360.0f);
                const float px = speck.radius * 7.0f;
                const auto corner = [&](int j) {
                    const float t = (spin + 90.0f * float(j)) * deg;
                    return std::array<float, 2>{px * std::cos(t), px * std::sin(t)};
                };
                const std::array<std::array<float, 2>, 4> screen{corner(2), corner(3), corner(0), corner(1)};
                fx_proc::Square sq;
                sq.texture = thunder_center;
                sq.at = {speck.x + speck.speed * cs * steps, e.at[1] + speck.rise * steps, speck.z + speck.speed * sn * steps};
                sq.color = {0xFA / 255.0f, 0xFA / 255.0f, 0x96 / 255.0f, std::trunc(group_i::sparkle_alpha(a)) / 255.0f};
                sq.additive = true;
                // group_b.hpp from_screen: screen px (y down) to eye-space world units.
                const auto w = [](std::array<float, 2> q) { return std::array<float, 2>{q[0] / 7.0f, -q[1] / 7.0f}; };
                sq.corners = std::array<std::array<float, 2>, 4>{w(screen[0]), w(screen[1]), w(screen[3]), w(screen[2])};
                out.push_back(std::move(sq));
            }
        }
    }

    void sprites(const Frame& frame, std::vector<SpriteDraw>& out) const override {
        // rn ninja.rs Petals::update (line 452) run once a tick (u updates so far) and draw (line 465):
        // at the point, 40 up less the fall, alpha 250 less 3 a tick, the card's own colour.
        for (const auto& e : petals_) {
            const auto u = std::min(passes(e.start_ms, frame.now_ms), petal_ticks);
            if (u == 0) continue;
            const Vec3 at = place(e.unit, e.at, frame);
            const float alpha = std::max(0.0f, 250.0f - 3.0f * float(u));
            if (alpha <= 0) continue;
            for (const auto& petal : e.petals) {
                const float h = petal.heading * deg;
                SpriteDraw d;
                d.sprite = petal_sprite;
                d.frame = int(u % std::uint32_t(e.frames));
                d.at = {at[0] + 0.2f * std::cos(h) * float(u), at[1] + 40.0f - petal.fall * float(u),
                        at[2] + 0.2f * std::sin(h) * float(u)};
                d.scale = petal.scale;
                d.angle = petal.spin;
                d.plain = true; // card.layer_colours = false
                d.color = {1, 1, 1, alpha / 255.0f};
                out.push_back(std::move(d));
            }
        }
    }

    bool idle() const override { return sprinkles_.empty() && squares_.empty() && petals_.empty() && gis_.empty(); }
    void clear() override {
        sprinkles_.clear();
        squares_.clear();
        petals_.clear();
        gis_.clear();
    }

private:
    static Vec3 place(std::uint32_t unit, Vec3 at, const Frame& frame) {
        if (unit && frame.position_of) {
            if (const auto feet = (*frame.position_of)(unit)) return *feet;
        }
        return at;
    }

    Rand rand_;
    std::vector<Sprinkle> sprinkles_;
    std::vector<Square> squares_;
    std::vector<Petals> petals_;
    std::vector<GiBands> gis_;
};
} // namespace

std::unique_ptr<Prim> make_group_i() { return std::make_unique<Group>(nullptr); }
std::unique_ptr<Prim> make_group_i(std::function<std::uint32_t(std::uint32_t)> rand) {
    return std::make_unique<Group>(std::move(rand));
}

} // namespace fx_proc
