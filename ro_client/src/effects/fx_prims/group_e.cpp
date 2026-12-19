#include "effects/fx_prims/group_e.hpp"

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
//   1231, 1233-1237, 1242: fx/world_fx/star.rs SPIRITS (line 39) and Spirit
//     (line 731): a sprite card at the owner, 4 ticks a frame, ending with its
//     animation. 1232 (book_of_creatingstar) is SJ_BOOKOFCREATINGSTAR's
//     ground caster effect (rn fx/effects.txt line 5310).
//   1202 / 1203 the nova globes: fx/world_fx/star.rs Nova (lines 472-546):
//     a globe of 6 x 12 quads in star_emperor/boom.tga and a ring of 10 on
//     the ground in ring_white.tga, swelling out (1202, SJ_NOVAEXPLOSING on
//     the target, 30 ticks) or collapsing in and out again (1203,
//     SJ_STAREMPEROR on the caster, 60 ticks). Its two fire pillar sounds are
//     not played here.
//   783 / 784 the ground units' bands (Neutral Barrier 226, Stealth Field
//     227): fx/prims/mechanic.rs keep_band (line 125) and Band::walls (line
//     236): a lens-shaped wall of 20 quads over 300 degrees round the cell,
//     radius 2-4 breathing over 360 ticks, height 25 + rand(10) wobbling
//     +-30 %, turning 3 degrees a tick, #FFFFAA at alpha 50 - rand(10), added
//     on; slash01.tga (783) or 썬더스톰파티클.tga (784); kept while the unit
//     stands, at most 29999 ticks (BAND_LIFE, line 20).
//   990 EF_GROUND_EXPLOSION: fx/world_fx/ninja.rs Flame (line 489): m_ef03 at
//     1.5 times its size on the target, 4 ticks a frame, 100 ticks.
//   1106 / 1112 the catnip meteors: fx/world_fx/summoner.rs Fall (line 222):
//     su_cn_meteor on the spot, 4 ticks a frame, stopping at its end; 1106 at
//     alpha 100, 1112 at 255. Not ported: the camera's shake on the impact
//     (IMPACT, ticks 48-51).
//   564 HOMUN_CASTING and 826 (Shadow's cast): fx/effects.rs Banded, a
//     blooming cast aura (bloom, line 1769; bloom_height, line 1799;
//     band_mesh, line 1444) in aura_look's texture and colour (line 1679):
//     564 ring_red #FF59B6 added on, 60 ticks; 826 ring_black #323232
//     blended, 56 ticks (aura_ticks, line 1624, with no cast time).
//   367 EF_AURABLADE (LK_AURABLADE, client batch 11): fx/effects.rs is_banded
//     and is_bloom (lines 1534, 1888): the same blooming bands, not a cast
//     aura (it leaves a cast aura alone), 60 ticks (banded_ticks, line 1585),
//     added on in #A4CDFE (aura_look, line 1681), set 0 in ring_white and
//     set 1 in ring_yellow (aura_set_texture, line 1733).
//   396 EF_PINKBODY: src/actor.rs status_body (line 2492): additive with the
//     outline in #FF59B6 while the status that plays it (121, 122, 1142;
//     fx/effects.txt lines 5476, 5477, 5583) is on.
//   419 EF_REFLECTBODY: src/actor.rs status_body (line 2494): GLOW_REFLECT
//     (Kaite's spreading copies, body_glow.cpp) while status 153 (EFST_KAITE,
//     fx/effects.txt line 5483) is on.

#include <algorithm>
#include <cmath>
#include <array>
#include <optional>
#include <string>
#include <vector>

namespace fx_proc {

namespace {

enum : int {
    reflect_body = 419,      // rn effects.txt status 153 419
    pink_body = 396,         // rn effects.txt status 121 396
    ground_explosion = 990,  // rn world_fx/ninja.rs EXPLOSION
    meteor = 1106,           // rn world_fx/summoner.rs METEOR (line 17)
    meteor_2 = 1112,         // METEOR_2 (line 20)
    homun_casting = 564,     // rn effects.rs HOMUN_CASTING (line 2903)
    shadow_cast = 826,       // SHADOW_CAST (line 3012)
    aura_blade = 367,        // EF_AURABLADE (rn effects.rs line 1548), client batch 11
    barrier_cell = 783,      // rn effects.rs BARRIER_CELL (line 3053)
    stealth_cell = 784,      // STEALTH_CELL (line 3054)
    nova = 1202,             // rn world_fx/star.rs NOVA (line 30)
    advent = 1203,           // ADVENT (line 31)
};

// rn world_fx/star.rs SPIRITS (line 39): effect and sprite name.
constexpr std::array<std::pair<int, const char*>, 8> spirits{{
    {1231, "book_of_dimension"}, {1232, "book_of_creatingstar"}, {1233, "curse_explosion"}, {1234, "soul_reaper"}, {1235, "soul_shadow"},
    {1236, "soul_fairy"},        {1237, "soul_falcon"},     {1242, "soul_explosion"},
}};
constexpr const char* flame = "data/sprite/이팩트/m_ef03";                           // ninja.rs FLAME (line 30)
constexpr const char* meteor_sprite = "data/sprite/이팩트/su_cn_meteor/su_cn_meteor"; // summoner.rs (line 257)
constexpr std::uint32_t card_delay = 4;  // the cards' card.delay
constexpr std::uint32_t flame_ticks = 100; // ninja.rs Flame::begin fx.length
// With no sprite loaded (tests, a missing file) a card ending with its
// animation is given this many frames (inference: only so that it ends).
constexpr int unknown_frames = 1;

struct Card {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::string sprite;
    int frames;   // the action's frames (rn Card::frames)
    bool stops;   // End::Stop (else End::Loop for its life)
    std::uint32_t life; // ticks at most (0: till its end)
    bool counted_first; // Spirit counts e8 before it steps (+1)
    float scale = 1, alpha = 1;
};

struct Aura {
    int id;
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
};

struct Band {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    bool stealth;
    float h, turn, alpha, phase;
};

struct Nova {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    bool advent;
};

struct StatusBody {
    std::uint32_t unit;
    std::uint32_t status;
    bool reflect = false; // 419 Kaite, else 396 the pink body
};

class Group final : public Prim {
public:
    bool handles(int id) const override {
        if (id == nova || id == advent || id == barrier_cell || id == stealth_cell) return true;
        if (id == pink_body || id == reflect_body || id == ground_explosion || id == meteor || id == meteor_2 || id == homun_casting ||
            id == shadow_cast || id == aura_blade)
            return true;
        return std::ranges::any_of(spirits, [id](const auto& s) { return s.first == id; });
    }

    void start(const Start& s, const std::function<std::uint32_t(std::uint32_t)>& rand) override {
        const auto frames_of = [&](const std::string& sprite) {
            const int n = s.frames ? s.frames(sprite, 0) : 0;
            return n > 0 ? n : unknown_frames;
        };
        if (s.id == pink_body || s.id == reflect_body) {
            // actor.rs glow (line 2816): only a status's effect colours the body.
            if (!s.status) return;
            std::erase_if(bodies_, [&](const StatusBody& b) { return b.unit == s.unit && b.status == s.status; });
            bodies_.push_back({s.unit, s.status, s.id == reflect_body});
            return;
        }
        if (s.id == barrier_cell || s.id == stealth_cell) {
            // keep_band: h, turn, alpha, phase drawn in this order.
            const float h = float(25 + rand(10));
            const float turn = float(rand(360));
            const float alpha = float(50 - int(rand(10)));
            const float phase = float(rand(360));
            bands_.push_back({s.unit, s.at, s.now_ms, s.id == stealth_cell, h, turn, alpha, phase});
            return;
        }
        if (s.id == nova || s.id == advent) {
            novas_.push_back({s.unit, s.at, s.now_ms, s.id == advent});
            return;
        }
        if (s.id == homun_casting || s.id == shadow_cast) {
            // rn effects.rs is_cast_aura (line 1495): one a caster has at a time.
            std::erase_if(auras_, [&](const Aura& a) { return s.unit && a.unit == s.unit; });
            auras_.push_back({s.id, s.unit, s.at, s.now_ms});
            return;
        }
        if (s.id == aura_blade) {
            auras_.push_back({s.id, s.unit, s.at, s.now_ms}); // a band effect, beside any cast aura
            return;
        }
        if (s.id == ground_explosion) {
            cards_.push_back({s.unit, s.at, s.now_ms, flame, frames_of(flame), false, flame_ticks, false, 1.5f, 1});
            return;
        }
        if (s.id == meteor || s.id == meteor_2) {
            // summoner.rs Fall::begin (line 254): on the spot, owned by no unit.
            cards_.push_back({0, s.at, s.now_ms, meteor_sprite, frames_of(meteor_sprite), true, 0, false, 1,
                              s.id == meteor ? 100.0f / 255 : 1.0f});
            return;
        }
        for (const auto& [id, name] : spirits) {
            if (id != s.id) continue;
            const std::string sprite = std::string("data/sprite/이팩트/") + name + "/" + name;
            cards_.push_back({s.unit, s.at, s.now_ms, sprite, frames_of(sprite), true, 0, true, 1, 1});
        }
    }

    void advance(double now_ms, const PositionOf& position_of) override {
        std::erase_if(cards_, [&](const Card& card) {
            if (card.unit && position_of && !position_of(card.unit)) return true;
            return !frame_now(card, now_ms) && passes(card.start_ms, now_ms) > 0;
        });
        std::erase_if(bodies_, [&](const StatusBody& b) { return b.unit && position_of && !position_of(b.unit); });
        std::erase_if(bands_, [&](const Band& b) {
            if (b.unit && position_of && !position_of(b.unit)) return true;
            return passes(b.start_ms, now_ms) > 29999;
        });
        std::erase_if(novas_, [&](const Nova& n) {
            if (n.unit && position_of && !position_of(n.unit)) return true;
            return passes(n.start_ms, now_ms) > (n.advent ? 60u : 30u);
        });
        std::erase_if(auras_, [&](const Aura& a) {
            if (a.unit && position_of && !position_of(a.unit)) return true;
            return passes(a.start_ms, now_ms) > group_e::aura_ticks(a.id);
        });
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        for (const auto& b : bands_) {
            const auto n = passes(b.start_ms, frame.now_ms);
            if (n == 0) continue;
            Mesh mesh;
            mesh.texture = b.stealth ? "data/texture/effect/썬더스톰파티클.tga" : "data/texture/effect/slash01.tga";
            mesh.color = {1, 1, 170.0f / 255, b.alpha / 255};
            mesh.additive = true;
            group_e::band_wall(b.at, b.h, b.turn, b.phase, n, mesh.corners);
            out.push_back(std::move(mesh));
        }
        for (const auto& n : novas_) {
            const auto p = passes(n.start_ms, frame.now_ms);
            const std::uint32_t length = n.advent ? 60 : 30;
            if (p == 0 || p > length) continue;
            Vec3 at = n.at;
            if (n.unit && frame.position_of) {
                const auto feet = (*frame.position_of)(n.unit);
                if (!feet) continue;
                at = *feet;
            }
            const auto look = group_e::nova_at(n.advent, p - 1, length);
            const float alpha = std::clamp(float(look.alpha), 0.0f, 255.0f) / 255;
            constexpr float deg = 3.14159265f / 180;
            const auto point = [&](int latitude, int longitude, float u, float v) {
                const float cp = std::cos(float(latitude) * deg), sp = std::sin(float(latitude) * deg);
                const float ss = std::sin(float(longitude + look.turn) * deg), cs = std::cos(float(longitude + look.turn) * deg);
                return std::array<float, 5>{at[0] - cp * ss * look.sphere, at[1] - sp * look.sphere,
                                            at[2] - cp * cs * look.sphere, u, v};
            };
            Mesh globe;
            globe.texture = "data/texture/effect/star_emperor/boom.tga";
            globe.color = {1, 1, 1, alpha};
            for (int i = 0; i < 6; ++i) {
                for (int j = 0; j < 12; ++j) {
                    const int p0 = 30 * i - 90, p1 = 30 * (i + 1) - 90, s0 = -30 * j, s1 = -30 * (j + 1);
                    const float u0 = float(j) / 12, u1 = float(j + 1) / 12, v0 = float(i) / 6, v1 = float(i + 1) / 6;
                    const auto a = point(p0, s0, u0, v0), b = point(p0, s1, u1, v0), c = point(p1, s0, u0, v1),
                               d = point(p1, s1, u1, v1);
                    globe.corners.insert(globe.corners.end(), {a, b, c, c, b, d});
                }
            }
            out.push_back(std::move(globe));
            Mesh ring;
            ring.texture = "data/texture/effect/star_emperor/ring_white.tga";
            ring.color = {1, 1, 1, alpha};
            ring.on_top = true; // star.rs: "over everything"
            const auto on_ground = [&](float radius, int segment, float u, float v) {
                return std::array<float, 5>{at[0] + radius * std::cos(float(36 * segment) * deg), at[1],
                                            at[2] + radius * std::sin(float(36 * segment) * deg), u, v};
            };
            for (int j = 0; j < 10; ++j) {
                const auto a = on_ground(look.outer, j, 0, 0), b = on_ground(look.outer, j + 1, 0.25f, 0),
                           c = on_ground(look.inner, j, 0, 1), d = on_ground(look.inner, j + 1, 0.25f, 1);
                ring.corners.insert(ring.corners.end(), {a, b, c, c, b, d});
            }
            out.push_back(std::move(ring));
        }
        for (const auto& a : auras_) {
            const auto p = passes(a.start_ms, frame.now_ms);
            if (p == 0 || p > group_e::aura_ticks(a.id)) continue;
            Vec3 at = a.at;
            if (a.unit && frame.position_of) {
                const auto feet = (*frame.position_of)(a.unit);
                if (!feet) continue;
                at = *feet;
            }
            // rn effects.rs auras (line 6598): age = whole ticks since it started.
            const auto age = p - 1;
            const bool homun = a.id == homun_casting, blade = a.id == aura_blade;
            for (std::size_t set = 0; set < 2; ++set) {
                for (std::size_t band = 0; band < 4; ++band) {
                    const auto shape = group_e::bloom(set, band, group_e::aura_ticks(a.id), age);
                    if (!shape) continue;
                    Mesh mesh;
                    mesh.texture = blade ? (set == 0 ? "data/texture/effect/ring_white.tga" : "data/texture/effect/ring_yellow.tga")
                                   : homun ? "data/texture/effect/ring_red.tga"
                                           : "data/texture/effect/ring_black.tga";
                    mesh.color = blade   ? std::array<float, 4>{0xA4 / 255.0f, 0xCD / 255.0f, 0xFE / 255.0f, shape->alpha / 255}
                                 : homun ? std::array<float, 4>{1, 0x59 / 255.0f, 0xB6 / 255.0f, shape->alpha / 255}
                                         : std::array<float, 4>{0x32 / 255.0f, 0x32 / 255.0f, 0x32 / 255.0f, shape->alpha / 255};
                    mesh.additive = homun || blade;
                    group_e::band_corners(at, *shape, band, age, mesh.corners);
                    out.push_back(std::move(mesh));
                }
            }
        }
    }

    void sprites(const Frame& frame, std::vector<SpriteDraw>& out) const override {
        for (const auto& card : cards_) {
            const auto shown = frame_now(card, frame.now_ms);
            if (!shown || passes(card.start_ms, frame.now_ms) == 0) continue;
            Vec3 at = card.at;
            if (card.unit && frame.position_of) {
                const auto feet = (*frame.position_of)(card.unit);
                if (!feet) continue;
                at = *feet;
            }
            SpriteDraw d;
            d.sprite = card.sprite;
            d.frame = *shown;
            d.at = at;
            d.scale = card.scale;
            d.color = {1, 1, 1, card.alpha};
            out.push_back(std::move(d));
        }
    }

    body_glow::Glow glow(std::uint32_t unit, double now_ms) const override {
        body_glow::Glow out;
        for (const auto& b : bodies_) {
            if (b.unit != unit) continue;
            if (b.reflect) {
                out.flags = body_glow::reflect;
                out.param = std::uint32_t(body_glow::reflect_spread(now_ms) * 100);
                break;
            }
            out.flags = body_glow::additive | body_glow::outline;
            out.tint = body_glow::Rgb{1, 0x59 / 255.0f, 0xB6 / 255.0f};
            break;
        }
        return out;
    }

    void forget_status(std::uint32_t unit, std::uint32_t status, double) override {
        // rn actor.rs glow (line 2817): the status's colour goes with it.
        std::erase_if(bodies_, [&](const StatusBody& b) { return b.unit == unit && b.status == status; });
    }

    bool idle() const override { return cards_.empty() && auras_.empty() && novas_.empty(); } // bands last with their unit; the pink body lasts while its status does

    void clear() override {
        cards_.clear();
        bodies_.clear();
        auras_.clear();
        novas_.clear();
        bands_.clear();
    }

private:
    static std::optional<int> frame_now(const Card& card, double now_ms) {
        const auto p = passes(card.start_ms, now_ms);
        if (p == 0) return 0;
        if (card.life && p > card.life) return std::nullopt;
        // Spirit (star.rs line 750) counts its e8 up, then steps; Flame and Fall step, then count.
        const auto e = card.counted_first ? p : p - 1;
        return group_e::card_frame(e, card_delay, card.frames, card.stops);
    }

    std::vector<Card> cards_;
    std::vector<StatusBody> bodies_;
    std::vector<Aura> auras_;
    std::vector<Nova> novas_;
    std::vector<Band> bands_;
};

} // namespace

namespace group_e {
void band_wall(Vec3 at, float h, float turn0, float phase, std::uint32_t n, std::vector<std::array<float, 5>>& out) {
    // rn fx/prims/mechanic.rs Band::radius, Band::top, Band::walls (lines 225-260).
    constexpr float deg = 3.14159265f / 180;
    const float turn = std::fmod(turn0 + 3.0f * float(n), 360.0f);
    const float r = std::sin(std::fmod(phase + float(n), 360.0f) * deg) + 3;
    const auto top = [&](int s) {
        const float q = h * std::sin(9.0f * float(s) * deg);
        return 0.3f * q * std::sin(float(n % 360) * deg) + q;
    };
    const auto foot = [&](int s) {
        const float a = std::fmod(15.0f * float(s) + turn, 360.0f) * deg;
        return Vec3{at[0] + r * std::cos(a), at[1], at[2] + r * std::sin(a)};
    };
    for (int s = 1; s < 21; ++s) {
        const auto f0 = foot(s - 1), f1 = foot(s);
        const float j = float(s - 1);
        const std::array<float, 5> a{f0[0], f0[1], f0[2], j / 21, 1};
        const std::array<float, 5> b{f1[0], f1[1], f1[2], (j + 1) / 21, 1};
        const std::array<float, 5> c{f1[0], f1[1] + top(s), f1[2], (j + 1) / 21, 0};
        const std::array<float, 5> d{f0[0], f0[1] + top(s - 1), f0[2], j / 21, 0};
        out.insert(out.end(), {a, b, c, a, c, d});
    }
}

NovaLook nova_at(bool advent, std::uint32_t c, std::uint32_t length) {
    // rn world_fx/star.rs Nova::at (line 486).
    const int n = advent ? std::abs(int(c) - 30) : int(c) + 1;
    const float tri = float(n * (n + 1) / 2);
    const float len = float(length);
    NovaLook out;
    out.sphere = 1.15f * float(n) - (1.15f / len) * 0.5f * tri;
    out.outer = 1.75f * float(n) - (1.75f / len) * 0.5f * tri;
    out.inner = out.outer > 12 ? out.outer - 12 : 0;
    out.alpha = !advent ? (c < 15 ? n * 17 : (30 - n) * 17) : (n >= 15 ? (60 - n) * 17 : n * 17);
    out.turn = 3 * n;
    return out;
}

std::optional<int> card_frame(std::uint32_t e, std::uint32_t delay, int frames, bool stops) {
    // rn fx/world_fx.rs card_step (line 355): a frame on every `delay`th count from `delay`.
    if (frames <= 0) return std::nullopt;
    const auto index = int(delay ? e / delay : e);
    if (index < frames) return index;
    if (stops) return std::nullopt;
    return index % frames;
}

// rn effects.rs aura_ticks (line 1624); 367 banded_ticks (line 1585).
std::uint32_t aura_ticks(int id) { return id == homun_casting || id == aura_blade ? 60 : 56; }

std::optional<Band> bloom(std::size_t set, std::size_t band, std::uint32_t ticks, std::uint32_t age) {
    // rn effects.rs bloom (line 1769), BLOOM_ALPHAS / HEIGHTS / TURNS (lines 1748-1753).
    static constexpr int alphas[2][4]{{180, 135, 90, 45}, {160, 115, 70, 25}};
    static constexpr float heights[4]{20, 19, 18, 17};
    static constexpr float turns[4]{180, 270, 0, 90};
    const bool short_aura = ticks <= 60;
    const std::uint32_t late = short_aura ? 5 * std::uint32_t(band) : 0;
    if (age < late) return std::nullopt;
    const auto since = age - late;
    int radius = 410, lean = 80, alpha = short_aura ? 0 : alphas[set][band];
    for (std::uint32_t t = 0; t <= since; ++t) {
        alpha = radius < 400 ? alpha + 10 : std::max(alpha - 3, 0);
        radius += 7;
        lean -= 1;
        if (lean <= 10) alpha = 0;
        if (alpha == 0 && late + t + 30 < ticks) radius = 337, lean = 74;
    }
    if (alpha <= 0) return std::nullopt;
    return Band{turns[band], float(radius) / 100, float(lean), heights[band], float(alpha)};
}

void band_corners(Vec3 at, const Band& b, std::size_t band, std::uint32_t age, std::vector<std::array<float, 5>>& out) {
    // rn effects.rs band_points (line 1430) and band_mesh (line 1444): 20 quads round a full circle,
    // 0 degrees north (+z) turning east; u = s / 21, v 0 at the foot and 1 at the top;
    // bloom_height (line 1799) waves the top.
    constexpr float pi = 3.14159265358979f;
    const auto rad = [](float deg) { return deg * pi / 180; };
    const float k = float(band);
    const float theta = band < 2 ? float(age) + 90 * k : 2 * (float(age) + 45 * k);
    const float ls = std::sin(rad(b.lean)), lc = std::cos(rad(b.lean));
    const auto point = [&](int s, bool top) -> std::array<float, 5> {
        const float a = rad(b.turn + float(s) * 360.0f / 20);
        const float h = b.height * (1 + 0.3f * std::sin(rad(9.0f * float(s))) * std::sin(rad(theta)));
        const float out_r = top ? b.radius + h * lc : b.radius;
        const float up = top ? h * ls : 0;
        return {at[0] + std::sin(a) * out_r, at[1] + up, at[2] + std::cos(a) * out_r, float(s) / 21, top ? 1.0f : 0.0f};
    };
    for (int s = 0; s < 20; ++s) {
        const auto a = point(s, false), b2 = point(s, true), c = point(s + 1, false), d = point(s + 1, true);
        out.insert(out.end(), {a, b2, c, b2, c, d});
    }
}
} // namespace group_e

std::unique_ptr<Prim> make_group_e() { return std::make_unique<Group>(); }

} // namespace fx_proc
