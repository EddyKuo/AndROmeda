#include "effects/fx_procedural.hpp"

#include "effects/fx_prims/all.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>
#include <tuple>
#include <utility>

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.

namespace fx_proc {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }

// Effect IDs (rn fx/effects.rs consts).
enum : int {
    grand_darkness = 450,   // GRAND_DARKNESS (line 2864)
    soul_body = 424,        // SOUL_BODY (line 2878)
    four_way_body = 425,    // FOUR_WAY_BODY (line 3120)
    soul_body_monster = 427, // SOUL_BODY_MONSTER
    hit_body = 417,         // HIT_BODY
    pressed_body = 413,     // PRESSED_BODY: Down Kick's squash
    land_body = 446,        // LAND_BODY: High Jump's landing
    comfort = 488,          // COMFORT
    chemical_body = 500,    // CHEMICAL_BODY (line 3172)
    soul_link_fx = 503,     // SOUL_LINK_FX (line 2967)
    memorize = 505,         // MEMORIZE (line 2747)
    double_cast = 521,      // DOUBLE_CAST (line 2750)
    green_body = 538,       // GREEN_BODY (line 3107)
    bunsinjyutsu = 617,     // EF_BUNSINJYUTSU: Mirror Image's blue body (not in rustnarok; see Body::mirror)
    madness_blue = 625,     // MADNESS_BLUE
    madness_red = 626,      // MADNESS_RED
    renovatio = 719,        // RENOVATIO (line 3093)
    purple_body = 768,      // PURPLE_BODY (line 3086)
    chi_burst = 886,        // CHI_BURST (line 2792)
    fire_burst_id = 936,       // FIRE_BURST; 937 wind, 938 earth (ELEMENTAL_BURSTS, line 2796)
};

// rn fx/prims/walls.rs, sage.rs, soul.rs, shafts.rs textures.
constexpr const char* ring_blue = "data/texture/effect/ring_blue.tga";
constexpr const char* ring_white = "data/texture/effect/ring_white.tga";
constexpr const char* ring_red = "data/texture/effect/ring_red.tga";
constexpr const char* ring_yellow = "data/texture/effect/ring_yellow.tga";
constexpr const char* ring_brown = "data/texture/effect/ring_brown.tga";
constexpr const char* ring_black = "data/texture/effect/ring_black.tga";
constexpr const char* cloud = "data/texture/effect/cloud11.tga"; // sniper.rs CLOUD
constexpr const char* mote = "data/texture/effect/whitelight.tga"; // spray.rs DOT
constexpr const char* letters[7] = {
    // soul.rs LETTERS: l, u, o, s, k, n, i.
    "data/texture/effect/soul_l.tga", "data/texture/effect/soul_u.tga", "data/texture/effect/soul_o.tga",
    "data/texture/effect/soul_s.tga", "data/texture/effect/soul_k.tga", "data/texture/effect/soul_n.tga",
    "data/texture/effect/soul_i.tga",
};

using Corner = std::array<float, 6>; // x, y, z, u, v, alpha

// rn fx/prims/sage.rs ring_point (line 108): a point radius out at angle
// (0 east, 90 north) and its top height along a lean from the ground.
std::array<Vec3, 2> ring_point(Vec3 at, float angle, float radius, float height, float lean) {
    const float sin = sind(angle), cos = cosd(angle);
    const float out = radius + height * cosd(lean);
    return {Vec3{at[0] + radius * cos, at[1], at[2] + radius * sin},
            Vec3{at[0] + out * cos, at[1] + height * sind(lean), at[2] + out * sin}};
}

// rn fx/prims/sage.rs ring_quads (line 116): quads round a ring, u a 21st
// each, v 1 at the foot and 0 at the top.
void ring_quads(const std::vector<std::array<Vec3, 2>>& points, std::vector<std::array<float, 5>>& out) {
    for (std::size_t quad = 0; quad + 1 < points.size(); ++quad) {
        const auto& [foot, top] = points[quad];
        const auto& [next_foot, next_top] = points[quad + 1];
        const float u0 = float(quad) / 21, u1 = float(quad + 1) / 21;
        const std::array<float, 5> a{foot[0], foot[1], foot[2], u0, 1}, b{top[0], top[1], top[2], u0, 0},
            c{next_foot[0], next_foot[1], next_foot[2], u1, 1}, d{next_top[0], next_top[1], next_top[2], u1, 0};
        out.insert(out.end(), {a, b, c, b, c, d});
    }
}

// rn fx/prims/walls.rs tint (line 286): the alpha as a whole number of 255.
float whole_alpha(float alpha255) { return std::clamp(std::trunc(alpha255), 0.0f, 255.0f) / 255; }

} // namespace

std::uint32_t passes(double start_ms, double now_ms) {
    // rn fx/prims.rs passes (line 72).
    if (now_ms < start_ms) return 0;
    return std::uint32_t((now_ms - start_ms) / tick_ms) + 1;
}

// rn fx/prims/walls.rs CHI_CRESCENTS (line 138), FIRE_BURST, WIND_BURST,
// EARTH_BURST (lines 153-157: ELEMENTAL_CRESCENTS in red, yellow, brown).
const RibbonLook chi_crescents{ring_blue, {0, 0, 1}, true, 200, 25, 5, 0.3f, 80, 40, 5, 49};
const RibbonLook fire_burst{ring_red, {1, 1, 1}, false, 200, 25, 5, 0.3f, 80, 40, 5, 49};
const RibbonLook wind_burst{ring_yellow, {1, 1, 1}, false, 200, 25, 5, 0.3f, 80, 40, 5, 49};
const RibbonLook earth_burst{ring_brown, {1, 1, 1}, false, 200, 25, 5, 0.3f, 80, 40, 5, 49};
// fx-rest: rn fx/prims/sage.rs LOOKS (line 12) and ribbons (line 130): in to
// 200 over 10 ticks, out 2 a tick, radius k + 1 + 0.3 t, lean 80 - t to 40,
// 5 degrees a tick, 25 high, blended, shown 110 ticks (LOOK_TICKS).
const RibbonLook sage_looks[4]{
    {ring_red, {1, 1, 1}, false, 200, 25, 2, 0.3f, 80, 40, 5, 110},
    {ring_blue, {1, 1, 1}, false, 200, 25, 2, 0.3f, 80, 40, 5, 110},
    {"data/texture/effect/magic_green.tga", {1, 1, 1}, false, 200, 25, 2, 0.3f, 80, 40, 5, 110},
    {ring_white, {1, 1, 1}, false, 200, 25, 2, 0.3f, 80, 40, 5, 110},
};

float ribbon_alpha(const RibbonLook& look, std::uint32_t t) {
    // rn fx/prims/walls.rs ribbon_alpha (line 386).
    if (t <= 10) return look.peak / 10 * float(t);
    return std::max(0.0f, look.peak - look.fall * float(t - 10));
}

std::array<float, 3> ribbon_shape(const RibbonLook& look, int k, std::uint32_t t) {
    // rn fx/prims/walls.rs ribbon_shape (line 391).
    return {float(k + 1) + look.grow * float(t), std::max(look.lean_from - float(t), look.lean_floor),
            std::fmod(90.0f * float(k) + look.turn * float(t), 360.0f)};
}

float ribbon_top(const RibbonLook& look, int k, std::uint32_t s, std::uint32_t t) {
    // rn fx/prims/walls.rs ribbon_top (line 396).
    const float wave = look.height * sind(9.0f * float(s));
    return wave + wave * 0.15f * sind(float((t + 90 * std::uint32_t(k)) % 360));
}

float cone_alpha(std::uint32_t n) {
    // rn fx/prims/soul.rs cone_alpha (line 113).
    if (n == 0) return 0;
    if (n <= 19) return 5.0f * float(n);
    if (n <= 110) return 95;
    return std::max(0.0f, 95.0f - float(n - 110));
}

float cone_height(float base, std::uint32_t n) {
    // rn fx/prims/soul.rs cone_height (line 123).
    return base + 2.5f * sind(4.0f * float(n % 90));
}

float cone_profile(float height, std::uint32_t s, std::uint32_t n) {
    // rn fx/prims/soul.rs cone_profile (line 128).
    const float grow = n <= 90 ? sind(float(n)) : 1;
    return std::max(0.0f, height * sind(9.0f * float(s)) * grow);
}

std::optional<std::uint32_t> comfort_outline(std::uint32_t e) {
    // rn fx/prims/soul.rs comfort_outline (line 134).
    if (e <= 199) return e;
    if (e <= 399) return 400 - e;
    return std::nullopt;
}

int mote_alpha(std::uint32_t n) {
    // rn fx/prims/soul.rs mote_alpha (line 143).
    if (n == 0) return 0;
    if (n <= 10) return 20 * int(n);
    if (n <= 170) return 200;
    return std::max(0, 200 - 5 * (int(n) - 170));
}

float mote_theta(std::uint32_t n) {
    // rn fx/prims/soul.rs mote_theta (line 153).
    return std::min(float(n * (n + 1)) / 60.0f, 359.0f);
}

std::array<float, 2> mote_offset(float theta) {
    // rn fx/prims/soul.rs mote_offset (line 158).
    const float whole = std::floor(theta);
    return {whole / 6 - 30, 40 + 20 * sind(whole)};
}

std::optional<float> shaft_alpha(int k, std::uint32_t p) {
    // rn fx/prims/shafts.rs alpha (line 59): LONG 209, SHORT 29.
    const std::uint32_t a = p + 1;
    if (k == 3) return p < 29 ? std::optional<float>(float(29 - p)) : std::nullopt;
    if (p >= 209) return std::nullopt;
    if (a <= 40) return 30.0f + float(a);
    if (a <= 140) return 70.0f;
    return 70.0f - float(a - 140);
}

float shaft_radius(int k, std::uint32_t p) {
    // rn fx/prims/shafts.rs radius (line 74).
    switch (k) {
    case 0: return 1;
    case 2: return 2;
    case 1: return 1.5f + 0.5f * sind(float((p + 1) / 2));
    default: return 1 + 0.5f * sind(float((p + 181) / 2));
    }
}

float arc_alpha(std::uint32_t a) {
    // rn fx/prims/walls.rs arc_alpha (line 481).
    return a <= 9 ? 10.0f * float(a) : std::max(0.0f, 90.0f - float(a - 9));
}

float bar_alpha(std::uint32_t a) {
    // rn fx/prims/walls.rs bar_alpha (line 486).
    return a <= 9 ? 9.0f * float(a) : std::max(0.0f, 81.0f - float(a - 9));
}

std::optional<body_glow::Rgb> fade_back(std::array<int, 3> from, std::uint32_t ticks) {
    // rn fx/prims/guard.rs fade_back (line 245): 8 a channel a tick.
    const int drift = int(ticks) * 8;
    std::array<int, 3> tint{};
    for (int c = 0; c < 3; ++c) tint[std::size_t(c)] = std::min(255, from[std::size_t(c)] + drift);
    if (tint == std::array<int, 3>{255, 255, 255}) return std::nullopt;
    return body_glow::Rgb{float(tint[0]) / 255, float(tint[1]) / 255, float(tint[2]) / 255};
}

std::vector<int> status_effects(std::uint32_t efst) {
    // rn fx/effects.txt `status <EFST> <effect>` (lines 5455-5633).
    // status-fx: the rows of the looks fx_prims/group_f.cpp draws (lines
    // 5528-5576): Kyomu / Gensou's grey 963, Zangetsu 1003, Moonlight
    // Fantasy's fog 1005, Tuna Party 1097 and the four stances 1214-1217.
    static constexpr std::array<std::pair<std::uint32_t, int>, 30> rows{{
        {79, 864}, {82, 864}, {121, 396}, {122, 396}, {133, 443}, {153, 419}, {328, 788}, {330, 755}, {351, 789},
        {360, 744}, {379, 744}, {437, 940}, {448, 864}, {674, 1012}, {675, 1013}, {676, 1019}, {1142, 396},
        {1230, 2052}, {1301, 744},
        {606, 963}, {655, 963}, {657, 1003}, {659, 1005}, {659, 963}, {919, 1097},
        {1038, 1215}, {1039, 1217}, {1040, 1214}, {1043, 1216},
        {207, 617}, // effects.txt line 5494: EFST_BUNSINJYUTSU plays 617 (drawn here as Body::mirror)
    }};
    std::vector<int> out;
    for (const auto& [status, id] : rows) {
        if (status == efst && ProceduralFx::handles(id)) out.push_back(id);
    }
    return out;
}

} // namespace fx_proc

using namespace fx_proc;

ProceduralFx::ProceduralFx() : prims_(fx_proc::make_prims()) {}
ProceduralFx::~ProceduralFx() = default;
ProceduralFx::ProceduralFx(ProceduralFx&&) noexcept = default;
ProceduralFx& ProceduralFx::operator=(ProceduralFx&&) noexcept = default;

bool ProceduralFx::handles(int id) {
    if (fx_proc::prims_handle(id)) return true;
    switch (id) {
    case soul_body: case four_way_body: case soul_body_monster: case hit_body: case pressed_body: case land_body: case grand_darkness: case comfort:
    case chemical_body: case soul_link_fx: case memorize: case double_cast: case green_body: case madness_blue:
    case madness_red: case bunsinjyutsu: case renovatio: case purple_body: case chi_burst: case fire_burst_id: case fire_burst_id + 1:
    case fire_burst_id + 2: case 225: case 236: case 237: case 238:
        return true;
    default: return false;
    }
}

void ProceduralFx::start(const Start& start) {
    ++started;
    for (auto& prim : prims_) {
        if (prim->handles(start.id)) {
            prim->start(start, [this](std::uint32_t n) { return n ? std::uint32_t(rng_() % n) : 0u; });
        }
        // rn fx/prims/soul.rs Soul::advance (line 248), effects.rs line 6031:
        // Soul Link's mote lets out the soul lights (506) as it goes.
        if (start.id == 503 && prim->handles(506)) {
            auto lights = start;
            lights.id = 506;
            prim->start(lights, [this](std::uint32_t n) { return n ? std::uint32_t(rng_() % n) : 0u; });
        }
    }
    const auto body = [&](Body kind, std::array<int, 3> rgb = {255, 255, 255}, std::uint32_t first = 0,
                          std::uint32_t last = 0, std::uint32_t length = 0) {
        // rn fx/prims/body.rs Bodies::start (line 136): a new Soul Link
        // replaces the old one on the unit.
        if (kind == Body::soul || kind == Body::drop || kind == Body::mirror) {
            std::erase_if(bodies_, [&](const BodyPlay& play) { return play.unit == start.unit && play.kind == kind; });
        }
        bodies_.push_back({start.unit, kind, start.now_ms, rgb, first, last, length});
    };
    // rn fx/effects.rs show (lines 4380-5020): what each ID starts.
    switch (start.id) {
    case soul_body: body(Body::soul, {}, 0, 0, 99'999'999); break;          // line 4661, body.rs Change::Soul
    case soul_body_monster: body(Body::stack, {}, 0, 0, 99'999'999); break; // line 4662, Change::Stack
    case hit_body: body(Body::flash, {}, 0, 0, 100); break;                  // HIT_BODY, Change::Flash
    case pressed_body: body(Body::squash, {}, 0, 0, 50); break;              // line 4664, Change::Squash
    case land_body: body(Body::drop, {}, 0, 0, 35); break;                   // line 4663, Change::Drop
    case madness_blue: body(Body::blue_blink, {}, 0, 0, 60); break;          // line 4482, Change::BlueBlink
    case madness_red: body(Body::red_blink, {}, 0, 0, 60); break;            // line 4483, Change::RedBlink
    // EF_BUNSINJYUTSU: behaviour after open-midgard (GPL-3.0, behaviour only,
    // no code taken) src/world/RagEffect.cpp ProcessMakeBlur2 (line 17945):
    // the body is coloured (155, 155, 255) for as long as the effect runs;
    // here until SC_BUNSINJYUTSU (EFST 207) goes off (forget_status). Its
    // after-images (a copy every 20 frames there) are left to EFST 207's
    // trail (second_body.hpp, blur type 5), so the unit gets one trail.
    case bunsinjyutsu: body(Body::mirror, {155, 155, 255}, 0, 0, 99'999'999); break;
    case comfort:                                                            // line 4617
        comforts_.push_back({start.unit, start.now_ms});
        body(Body::comfort, {}, 0, 0, 400);
        break;
    case soul_link_fx: links_.push_back({start.unit, start.now_ms}); break;  // line 4623, soul.rs link
    case green_body: body(Body::outlined, {0, 0xFF, 0}, 0, 30, 300); break;  // line 4853, guard.rs green
    case purple_body: body(Body::outlined, {0xFF, 0, 0xFF}, 0, 30, 300); break; // line 4821, guard.rs purple
    case memorize: body(Body::memorize, {}, 0, 0, 300); break;              // line 4867, guard.rs memorize
    case double_cast: body(Body::double_cast, {}, 0, 0, 300); break;         // line 4868, guard.rs double_cast
    case chemical_body: body(Body::chemical, {0, 0, 255}, 0, 31, 71); break; // line 5019, ground.rs chemical
    case four_way_body: body(Body::spread, {}, 30, 99, 100); break;          // line 4431, brawl.rs spread
    case chi_burst:                                                          // line 4516
        ribbons_.push_back({&chi_crescents, start.unit, start.now_ms});      // walls.rs chi_burst
        body(Body::chi, {0, 0, 0xFF}, 0, 30, 300);                           // guard.rs chi_burst
        body(Body::spread, {}, 0, 29, 100);                                  // brawl.rs chi_spread
        break;
    case fire_burst_id: case fire_burst_id + 1: case fire_burst_id + 2: {             // line 4526
        static const std::array<std::pair<const RibbonLook*, std::array<int, 3>>, 3> bursts{{
            {&fx_proc::fire_burst, {0xFF, 0, 0}}, {&wind_burst, {0xFF, 0xFF, 0}}, {&earth_burst, {0x50, 0x28, 0}}}};
        const auto& [look, rgb] = bursts[std::size_t(start.id - fire_burst_id)];
        ribbons_.push_back({look, start.unit, start.now_ms});
        body(Body::chi, rgb, 0, 30, 300);
        body(Body::spread, {}, 0, 29, 100);
        break;
    }
    case 225: case 236: case 237: case 238: // fx-rest: rn effects.rs line 4294, sage.rs look (line 249), at the cell
        ribbons_.push_back({&sage_looks[start.id == 225 ? 0 : start.id - 235], 0, start.now_ms, start.at});
        break;
    case renovatio: shafts_.push_back({start.at, start.now_ms, false}); break;   // line 4438, shafts.rs play
    case grand_darkness: crosses_.push_back({start.at, start.now_ms, true}); break; // line 4571, walls.rs grand_darkness
    default: --started; break;
    }
}

void ProceduralFx::Letter::step() {
    // rn fx/prims/soul.rs Letter::step (line 166); LETTER_CAPS 33 + 23 i.
    ++age;
    if (age <= 0) return;
    if (age < 20) {
        for (int i = 0; i < 10; ++i) alphas[std::size_t(i)] = std::min(alphas[std::size_t(i)] + 13, 33 + 23 * i);
    } else {
        for (int i = 0; i < 8; ++i) alphas[std::size_t(i)] = std::max(alphas[std::size_t(i)] - 2, 0);
        if (age > 100) {
            for (int i = 8; i < 10; ++i) {
                alphas[std::size_t(i)] = std::max(alphas[std::size_t(i)] - 5, 0);
                if (alphas[std::size_t(i)] > 0) size *= 1.005f;
            }
        }
    }
}

void ProceduralFx::advance(double now_ms, const PositionOf& position_of) {
    // rn fx/prims/soul.rs Soul::advance (line 263): the mote and the letters
    // a tick at a time; SOUL at tick 1, LINK at 21 (SOUL_LETTERS, LINK_LETTERS).
    // Not ported: the soul lights (506) the mote lets out (souls.rs).
    static constexpr std::array<std::tuple<int, float, int>, 4> soul_letters{{{0, -4.0f, -60}, {1, -10.0f, -40}, {2, -16.0f, -20}, {3, -22.0f, 0}}};
    static constexpr std::array<std::tuple<int, float, int>, 4> link_letters{{{4, 22.0f, -120}, {5, 16.0f, -100}, {6, 10.0f, -80}, {0, 4.0f, -60}}};
    for (auto& link : links_) {
        while (link.done < std::min<std::uint32_t>(passes(link.start_ms, now_ms), 500)) {
            const auto e = link.done++;
            if (e == 1) for (const auto& [picture, sideways, age] : soul_letters) link.letters.push_back(Letter{picture, sideways, age});
            if (e == 21) for (const auto& [picture, sideways, age] : link_letters) link.letters.push_back(Letter{picture, sideways, age});
            link.mote_alpha = mote_alpha(e + 1);
            link.theta = mote_theta(e + 1);
            for (auto& letter : link.letters) letter.step();
        }
    }
    const auto gone = [&](std::uint32_t unit) { return unit && !position_of(unit); };
    std::erase_if(links_, [&](const Link& link) { return passes(link.start_ms, now_ms) > 500 || gone(link.unit); });
    std::erase_if(comforts_, [&](const Comfort& c) { return passes(c.start_ms, now_ms) > 400 || gone(c.unit); });
    std::erase_if(ribbons_, [&](const Ribbons& r) { return passes(r.start_ms, now_ms) > r.look->ticks || gone(r.unit); });
    std::erase_if(bodies_, [&](const BodyPlay& b) { return passes(b.start_ms, now_ms) > b.length || gone(b.unit); });
    std::erase_if(shafts_, [&](const Placed& p) { return passes(p.start_ms, now_ms) > 210; });
    std::erase_if(crosses_, [&](const Placed& p) { return passes(p.start_ms, now_ms) > 98; });
    for (auto& prim : prims_) prim->advance(now_ms, position_of);
}

std::vector<Mesh> ProceduralFx::meshes(double now_ms, const PositionOf& position_of) const {
    std::vector<Mesh> out;
    const auto feet_of = [&](std::uint32_t unit, Vec3 fallback) -> std::optional<Vec3> {
        return unit ? position_of(unit) : std::optional<Vec3>(fallback);
    };
    // rn fx/prims/walls.rs Walls::meshes ribbons (line 811) and ribbon (line 401).
    for (const auto& ribbons : ribbons_) {
        const auto feet = feet_of(ribbons.unit, ribbons.at);
        const auto p = passes(ribbons.start_ms, now_ms);
        if (!feet || p == 0 || p - 1 >= ribbons.look->ticks) continue;
        const auto t = p;
        const auto& look = *ribbons.look;
        for (int k = 0; k < 4; ++k) {
            const auto [radius, lean, turn] = ribbon_shape(look, k, t);
            std::vector<std::array<Vec3, 2>> points;
            for (std::uint32_t s = 0; s <= 20; ++s) {
                points.push_back(ring_point(*feet, turn + 18.0f * float(s), radius, ribbon_top(look, k, s, t), lean));
            }
            Mesh mesh{look.texture, {}, {look.rgb[0], look.rgb[1], look.rgb[2], whole_alpha(ribbon_alpha(look, t))},
                      look.additive};
            ring_quads(points, mesh.corners);
            out.push_back(std::move(mesh));
        }
    }
    // rn fx/prims/soul.rs Soul::meshes (line 290): Comfort's eight cones.
    static constexpr std::array<std::array<std::array<float, 4>, 4>, 2> cones{{
        {{{4.5f, 85, 27, 0}, {5.0f, 80, 28, 90}, {5.5f, 70, 29, 180}, {5.0f, 75, 30, 270}}},
        {{{5.5f, 50, 30, 90}, {6.0f, 55, 29, 180}, {6.5f, 65, 28, 270}, {6.0f, 60, 27, 0}}},
    }};
    for (const auto& c : comforts_) {
        const auto feet = feet_of(c.unit, {});
        const auto n = passes(c.start_ms, now_ms);
        if (!feet || n == 0) continue;
        const float alpha = cone_alpha(n);
        if (alpha <= 0) continue;
        Mesh mesh{ring_blue, {}, {100.0f / 255, 100.0f / 255, 1, alpha / 255}, true};
        for (const auto& prim : cones) {
            for (const auto& [radius, lean, base, turn] : prim) {
                const float height = cone_height(base, n);
                const auto corner = [&](std::uint32_t s, bool top, float u, float v) {
                    const float angle = std::fmod(turn + 15.0f * float(s), 360.0f);
                    float reach = radius, up = 0;
                    if (top) {
                        const float profile = cone_profile(height, s, n);
                        reach = radius + profile * cosd(lean);
                        up = profile * sind(lean);
                    }
                    return std::array<float, 5>{(*feet)[0] + reach * cosd(angle), (*feet)[1] + up,
                                                (*feet)[2] + reach * sind(angle), u, v};
                };
                for (std::uint32_t s = 1; s <= 20; ++s) {
                    const float u0 = float(s - 1) / 21, u1 = float(s) / 21;
                    const auto a = corner(s - 1, false, u0, 1), b = corner(s, false, u1, 1), cc = corner(s, true, u1, 0),
                               d = corner(s - 1, true, u0, 0);
                    mesh.corners.insert(mesh.corners.end(), {a, b, cc, a, cc, d});
                }
            }
        }
        out.push_back(std::move(mesh));
    }
    // rn fx/prims/shafts.rs Shafts::meshes (line 133) and tube (line 112):
    // four pentagonal tubes slanting to (-70, 300 up, -70), added on.
    for (const auto& shaft : shafts_) {
        const auto p1 = passes(shaft.start_ms, now_ms);
        if (p1 == 0) continue;
        const auto p = p1 - 1;
        for (int k = 0; k < 4; ++k) {
            const auto alpha = shaft_alpha(k, p);
            if (!alpha) continue;
            const float r = shaft_radius(k, p);
            Mesh mesh{cloud, {}, {230.0f / 255, 1, 230.0f / 255, *alpha / 255}, true};
            const auto ring = [&](int j, bool top, float u, float v) {
                const float angle = float(72 * j) + 25.0f * float(k);
                const Vec3 up = top ? Vec3{-70, 300, -70} : Vec3{0, 0, 0};
                return std::array<float, 5>{shaft.at[0] + up[0] + r * cosd(angle), shaft.at[1] + up[1],
                                            shaft.at[2] + up[2] + r * sind(angle), u, v};
            };
            for (int j = 1; j <= 5; ++j) {
                const auto a = ring(j - 1, false, 0, 1), b = ring(j, false, 1, 1), c = ring(j, true, 1, 0),
                           d = ring(j - 1, true, 0, 0);
                mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
            }
            out.push_back(std::move(mesh));
        }
    }
    // rn fx/prims/walls.rs Cross::walls (line 500): Grand Darkness's four
    // black arcs (ages 1-98) and two bars (1-89) where it was cast.
    static constexpr std::array<std::pair<std::array<float, 2>, float>, 4> arcs{{
        {{23, 23}, 180}, {{23, -23}, 90}, {{-23, -23}, 0}, {{-23, 23}, 270}}};
    for (const auto& cross : crosses_) {
        const auto a = passes(cross.start_ms, now_ms);
        if (a == 0) continue;
        if (a <= 98) {
            const float radius = 19.9f - 0.01f * float(a), height = 120 * sind(float(a));
            const float alpha = arc_alpha(a) / 255;
            for (const auto& [d, turn] : arcs) {
                const Vec3 centre{cross.at[0] + d[0], cross.at[1], cross.at[2] + d[1]};
                std::vector<std::array<Vec3, 2>> points;
                for (int m = 0; m <= 8; ++m) points.push_back(ring_point(centre, turn + 10.0f * float(m), radius, height, 90));
                Mesh mesh = cross.dark ? Mesh{ring_black, {}, {50.0f / 255, 50.0f / 255, 50.0f / 255, alpha}, false}
                                       : Mesh{ring_white, {}, {1, 175.0f / 255, 175.0f / 255, alpha}, true};
                ring_quads(points, mesh.corners);
                out.push_back(std::move(mesh));
            }
        }
        if (a <= 89) {
            const float length = 24 + 0.005f * float(a), width = 3.2f + 0.005f * float(a), height = 60 * sind(float(a));
            const float alpha = whole_alpha(bar_alpha(a));
            const float y = cross.at[1] + 1;
            const char* texture = cross.dark ? ring_black : ring_yellow;
            for (const bool along_x : {true, false}) {
                const auto place = [&](float across, float along, float up, float u, float v) {
                    const float x = along_x ? along : across, z = along_x ? across : along;
                    return std::array<float, 5>{cross.at[0] + x, y + up, cross.at[2] + z, u, v};
                };
                const std::array<std::array<float, 2>, 4> corners{{{-width, -length}, {width, -length}, {width, length}, {-width, length}}};
                Mesh curtain{texture, {}, {1, 1, 1, alpha}, false};
                for (int edge = 0; edge < 4; ++edge) {
                    const auto [a0, l0] = corners[std::size_t(edge)];
                    const auto [a1, l1] = corners[std::size_t((edge + 1) % 4)];
                    const auto foot0 = place(a0, l0, 0, 0, 1), top0 = place(a0, l0, height, 0, 0),
                               foot1 = place(a1, l1, 0, 1, 1), top1 = place(a1, l1, height, 1, 0);
                    curtain.corners.insert(curtain.corners.end(), {foot0, top0, foot1, top0, foot1, top1});
                }
                out.push_back(std::move(curtain));
                // The floor twice at half the alpha, v flipped the second time.
                for (const bool flip : {false, true}) {
                    const auto v = [&](float end) { return (end > 0) != flip ? 1.0f : 0.0f; };
                    const auto p0 = place(-width, -length, 0, 0, v(-1)), p1 = place(width, -length, 0, 1, v(-1)),
                               p2 = place(width, length, 0, 1, v(1)), p3 = place(-width, length, 0, 0, v(1));
                    out.push_back(Mesh{texture, {p0, p1, p2, p0, p2, p3}, {1, 1, 1, whole_alpha(bar_alpha(a) / 2)}, true});
                }
            }
        }
    }
    const Frame frame{now_ms, &position_of};
    for (const auto& prim : prims_) prim->meshes(frame, out);
    return out;
}

std::vector<Square> ProceduralFx::squares(const PositionOf& position_of, std::array<float, 2> right, double now_ms,
                                          float yaw) const {
    // rn fx/prims/soul.rs Soul::squares (line 341): the mote and the letters
    // over the unit, sideways along the camera's right.
    std::vector<Square> out;
    for (const auto& link : links_) {
        const auto feet = link.unit ? position_of(link.unit) : std::optional<Vec3>(Vec3{});
        if (!feet) continue;
        if (link.mote_alpha > 0) {
            const auto [across, height] = mote_offset(link.theta);
            out.push_back({mote, {(*feet)[0] + across * right[0], (*feet)[1] + height, (*feet)[2] + across * right[1]}, 2.5f,
                           {125.0f / 255, 125.0f / 255, 1, float(link.mote_alpha) / 255}, true});
        }
        for (const auto& letter : link.letters) {
            if (letter.age <= 0) continue;
            const Vec3 at{(*feet)[0] + letter.sideways * right[0], (*feet)[1] + 40, (*feet)[2] + letter.sideways * right[1]};
            for (int j = 0; j < 10; ++j) {
                const int alpha = letter.alphas[std::size_t(9 - j)];
                if (alpha > 0) out.push_back({letters[letter.picture], at, letter.size + float(j), {1, 1, 1, float(alpha) / 255}, false});
            }
        }
    }
    const Frame frame{now_ms, &position_of, right, yaw};
    for (const auto& prim : prims_) prim->squares(frame, out);
    return out;
}

body_glow::Glow ProceduralFx::glow(std::uint32_t unit, double now_ms) const {
    using namespace body_glow;
    Glow out;
    bool found = false;
    std::optional<Rgb> tint;
    const auto tick = [&](const BodyPlay& play) -> std::optional<std::uint32_t> {
        const auto p = passes(play.start_ms, now_ms);
        if (p == 0) return std::nullopt;
        return p - 1;
    };
    const auto take = [&](std::uint32_t flags, std::uint32_t param, std::optional<Rgb> rgb = std::nullopt) {
        if (found) return;
        found = true;
        out.flags = flags;
        out.param = param;
        out.tint = rgb;
    };
    const auto rgb_of = [](std::array<int, 3> rgb) { return Rgb{float(rgb[0]) / 255, float(rgb[1]) / 255, float(rgb[2]) / 255}; };
    // The order rn fx/effects.rs body_glow (line 6456) asks them in: ground,
    // guard, brawl, then the body changes.
    // rn fx/prims/ground.rs glow (line 361) and body_tint (line 369).
    for (const auto& play : bodies_) {
        if (play.unit != unit || play.kind != Body::chemical) continue;
        const auto e = tick(play);
        if (!e) continue;
        if (*e < 31) take(*e % 2 == 0 ? outline | additive : outline, 0, *e % 2 == 0 ? std::optional<Rgb>(Rgb{0, 0, 1}) : std::nullopt);
        else {
            const float drift = std::min(255.0f, float(*e - 31 + 1) * 8) / 255;
            if (drift < 1) tint = mix(tint, Rgb{drift, drift, 1});
        }
    }
    // rn fx/prims/guard.rs flicker_at (line 223) and body_tint (line 640).
    for (const auto& play : bodies_) {
        if (play.unit != unit) continue;
        const auto e = tick(play);
        if (!e) continue;
        const bool even = *e % 2 == 0;
        switch (play.kind) {
        case Body::outlined:
            if (*e <= play.last) take(even ? outline | additive : outline, 0, even ? rgb_of(play.rgb) : Rgb{1, 1, 1});
            else tint = mix(tint, fade_back(play.rgb, *e - play.last));
            break;
        case Body::chi:
            if (*e <= 30) take(outline | additive, 0, rgb_of(play.rgb));
            else tint = mix(tint, fade_back(play.rgb, *e - 30));
            break;
        case Body::memorize:
            if (*e >= 10 && *e <= 35) take(even ? additive : 0, 0, even ? Rgb{0xFA / 255.0f, 0xFA / 255.0f, 0x64 / 255.0f} : Rgb{1, 1, 1});
            break;
        case Body::double_cast:
            if (*e >= 10 && *e <= 50) take(even ? outline | additive : outline, 0, even ? Rgb{1, 0, 0} : Rgb{1, 1, 1});
            break;
        default: break;
        }
    }
    // rn fx/prims/brawl.rs glow (line 906): the sliding copies.
    for (const auto& play : bodies_) {
        if (play.unit != unit || play.kind != Body::spread) continue;
        const auto t = tick(play);
        if (t && *t >= play.first && *t <= play.last) take(spread, *t - play.first);
    }
    // rn fx/prims/body.rs Bodies::glow (line 166), the oldest copy of each.
    const auto oldest = [&](Body kind) -> std::optional<std::uint32_t> {
        const BodyPlay* best = nullptr;
        for (const auto& play : bodies_) {
            if (play.unit == unit && play.kind == kind && (!best || play.start_ms < best->start_ms)) best = &play;
        }
        if (!best) return std::nullopt;
        const auto e = tick(*best);
        if (!e || *e >= best->length) return std::nullopt;
        return e;
    };
    // body.rs Bodies::reshape (line 211): squashed from tick 17; the shudder
    // past f 3 is rustnarok's rand(6) each frame, here a hash of the tick.
    if (const auto e = oldest(Body::squash); e && *e >= 17) {
        const auto f = *e - 17;
        out.squash = squash_scale(f, f >= 4 ? (f * 2654435761u >> 16) % 6 : 0);
    }
    if (const auto e = oldest(Body::drop)) take(drop, *e); // body.rs glow (line 168): the landing first
    if (const auto e = oldest(Body::flash)) {
        // body.rs flash_alpha (line 87), counted to 14.
        const auto f = std::min<std::uint32_t>(*e, 14);
        const float alpha = f <= 5 ? 50.0f * float(f) : f <= 8 ? 255.0f : f <= 11 ? 895.0f - 80.0f * float(f) : -1.0f;
        if (alpha >= 0) take(white, std::uint32_t(alpha));
    }
    if (const auto e = oldest(Body::soul)) take(soul, std::min<std::uint32_t>(*e, 200)); // soul_alpha
    if (const auto e = oldest(Body::comfort)) {
        if (const auto f = comfort_outline(*e)) take(soul, *f);
    }
    if (const auto e = oldest(Body::stack)) take(stack, *e < 150 ? *e + 50 : 199); // stack_counter
    for (const auto& play : bodies_) { // EF_BUNSINJYUTSU (one per unit: start replaces it)
        if (play.unit == unit && play.kind == Body::mirror && tick(play)) tint = mix(tint, rgb_of(play.rgb));
    }
    for (const auto& [kind, flag] : {std::pair{Body::blue_blink, blue}, std::pair{Body::red_blink, red}}) {
        if (const auto e = oldest(kind); e && *e % 4 == 0 && *e <= 56) take(flag, std::uint32_t(copies_alpha(20)));
    }
    // The fx_prims groups after these (rustnarok asks its prims in a fixed
    // order, the first flags win; the tints multiply).
    for (const auto& prim : prims_) {
        const auto more = prim->glow(unit, now_ms);
        if (!out.flags && more.flags) {
            out.flags = more.flags;
            out.param = more.param;
        }
        tint = mix(tint, more.tint);
        // fx-rest: the cloak (brawl.rs cloak_tint) and the shakes (effects.rs shakes, line 6508).
        if (!out.alpha) out.alpha = more.alpha;
        out.shaking = out.shaking || more.shaking;
    }
    out.tint = mix(out.tint, tint);
    return out;
}

bool ProceduralFx::idle() const {
    // The endless body changes (Soul Link's 99 999 999 ticks) do not hold the
    // effect test back.
    return links_.empty() && comforts_.empty() && ribbons_.empty() && shafts_.empty() && crosses_.empty() &&
           std::ranges::all_of(bodies_, [](const BodyPlay& play) { return play.length > 100'000; }) &&
           std::ranges::all_of(prims_, [](const auto& prim) { return prim->idle(); });
}

std::vector<SpriteDraw> ProceduralFx::sprites(const PositionOf& position_of, double now_ms, std::array<float, 2> right,
                                              float yaw) const {
    std::vector<SpriteDraw> out;
    const Frame frame{now_ms, &position_of, right, yaw};
    for (const auto& prim : prims_) prim->sprites(frame, out);
    return out;
}

void ProceduralFx::forget_status(std::uint32_t unit, std::uint32_t status, double now_ms) {
    if (status == 207) { // EFST_BUNSINJYUTSU (status.hpp efst_type; second_body::efst_bunsinjyutsu): Mirror Image's colour ends with SC_BUNSINJYUTSU
        std::erase_if(bodies_, [&](const BodyPlay& play) { return play.unit == unit && play.kind == Body::mirror; });
    }
    for (auto& prim : prims_) prim->forget_status(unit, status, now_ms);
}

float ProceduralFx::turn(std::uint32_t unit, double now_ms) const {
    float degrees = 0;
    for (const auto& prim : prims_) degrees += prim->turn(unit, now_ms);
    return degrees;
}

void ProceduralFx::clear() {
    bodies_.clear();
    ribbons_.clear();
    comforts_.clear();
    links_.clear();
    shafts_.clear();
    crosses_.clear();
    for (auto& prim : prims_) prim->clear();
}
