#include "effects/fx_prims/group_b.hpp"

// fx-proc group b. Ported from rustnarok-client (MIT OR Apache-2.0), cited as
// rn with paths under its src/:
//   fx/prims/guard.rs   Max Pain's and Relieve's domes (1032, 1600), Neutral
//                       Barrier's dome and strobe (782), Full Strip's, Weapon
//                       Crush's and Strip Accessory's bursts (495, 770, 820),
//                       Acceleration's and Shape Shift's pulse (777, 779),
//                       Analyze's strobe (786)
//   fx/prims/walls.rs   the pulse's streaks (777, 779)
//   fx/prims/circle.rs  Oratio's circle (755), Analyze's mark (786), the
//                       status icons (788, 789, 940)
//   fx/prims/first.rs   Detecting's ring, which Oratio (725) plays
//   fx/prims/radar.rs   Infrared Scan's rays (794)
//   fx/prims/mechanic.rs Magnetic Field's arcs (781)
// What each ID starts: rn fx/effects.rs show (lines 4276-4900).

#include <algorithm>
#include <cmath>
#include <numbers>
#include <optional>
#include <random>
#include <utility>
#include <vector>

namespace fx_proc {

namespace group_b {
namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }
float rem360(float degrees) {
    const float r = std::fmod(degrees, 360.0f);
    return r < 0 ? r + 360 : r;
}
} // namespace

float dome_alpha(std::uint32_t n) {
    // rn fx/prims/guard.rs dome_alpha (line 204).
    if (n >= 1 && n <= 5) return 20.0f * float(n);
    if (n >= 6 && n <= 26) return 100;
    if (n == 0) return 0; // never drawn (rn's n - 26 would wrap)
    return std::max(0.0f, 100.0f - 6.0f * float(n - 26));
}

float dome_grow(std::uint32_t n) {
    // rn fx/prims/guard.rs dome_grow (line 213).
    return 0.1f * float(n > 26 ? n - 26 : 0);
}

float dome_turn(float facing, std::uint32_t n) {
    // rn fx/prims/guard.rs dome_turn (line 218).
    return rem360((std::trunc(facing) + 270.0f) + 10.0f * float(n - 1));
}

float coin_alpha(std::uint32_t n) {
    // rn fx/prims/shards.rs coin_alpha (line 64).
    if (n >= 1 && n <= 10) return 25.0f * float(n);
    if (n >= 11 && n <= 25) return 250;
    if (n >= 26 && n <= 60) return 250.0f - 7.0f * float(n - 25);
    return 0;
}

float burst_alpha(std::uint32_t n, float start, float step, float max, std::uint32_t fade, std::uint32_t life) {
    // rn fx/prims/burst.rs alpha (line 183).
    float alpha = start;
    for (std::uint32_t age = 0; age <= n; ++age) {
        if (age == fade) step = -alpha / float(life - age);
        alpha = std::clamp(alpha + step, 0.0f, max);
    }
    return std::trunc(alpha);
}

float circle_turn(float first, std::uint32_t n) {
    // rn fx/prims/circle.rs turn (line 66).
    return std::fmod(first + float(n / 2), 360.0f);
}

float circle_half(std::uint32_t n) {
    // rn fx/prims/circle.rs half (line 71).
    return 8.0f + 0.4f * sind(float(2 * n % 360));
}

float venom_alpha(std::uint32_t n) {
    // rn fx/prims/circle.rs venom_alpha (line 76).
    return float(std::min<std::uint32_t>(10 * n, 220));
}

float venom_half(std::uint32_t n) {
    // rn fx/prims/circle.rs venom_half (line 81).
    return 4.0f + 4.0f * sind(float(2 * n % 360)) * 0.05f;
}

float detecting_half(std::uint32_t a) { return ring_half(a, 17); }

float ring_half(std::uint32_t a, std::uint32_t slow) {
    // rn fx/prims/first.rs ring_half (line 1039): the slow rate from `slow`.
    float half = 0, rate = 1.5f, gain = 1.5f / 14.0f;
    for (std::uint32_t age = 0; age <= a; ++age) {
        if (age == slow) {
            rate = 0.1f;
            gain = 0.1f / 30.0f;
        }
        rate += gain;
        half += rate;
    }
    return half;
}

int radar_heading(float facing) {
    // rn fx/prims/radar.rs heading (line 84).
    const int h = int(std::floor(facing)) - 90;
    return ((h % 360) + 360) % 360;
}

float profile(std::uint32_t s) {
    // rn fx/prims/mechanic.rs profile (line 59).
    return s == 0 ? 180.0f : 9.0f * float(21 - s);
}

int bearing(float dx, float dz) {
    // rn fx/prims/tanji.rs bearing (line 40).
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

std::array<std::array<float, 2>, 4> from_screen(const std::array<std::array<float, 2>, 4>& px) {
    // rn fx/effects.rs QUAD_UV (line 25) and PIXELS_PER_UNIT 7 (line 2156).
    const auto w = [](std::array<float, 2> p) { return std::array<float, 2>{p[0] / 7.0f, -p[1] / 7.0f}; };
    return {w(px[0]), w(px[1]), w(px[3]), w(px[2])};
}
} // namespace group_b

namespace {
using namespace group_b;
using Rand = std::function<std::uint32_t(std::uint32_t)>;
using Vertex = std::array<float, 5>;
using Rgb3 = std::array<float, 3>;

// Effect IDs (rn fx/effects.rs consts).
enum : int {
    full_strip = 495,      // FULL_STRIP (line 3126)
    oratio = 725,          // ORATIO (line 3095): Detecting's ring (line 4277)
    magic_circle = 755,    // MAGIC_CIRCLE (line 3084)
    weapon_crush = 770,    // WEAPON_CRUSH (line 3087)
    acceleration = 777,    // ACCELERATION (line 3077)
    side_slide = 778,      // first.rs SIDE_SLIDE (line 66): Hovering's and the Side Slides' pale ring
    shape_shift = 779,     // SHAPE_SHIFT (line 3078)
    magnetic_field = 781,  // MAGNETIC_FIELD (line 3049)
    electric = 432,        // EF_ELECTRIC (SG_FEEL): the same 32 arcs, 20 ticks on
    electric2 = 433,       // EF_ELECTRIC2 (SG_FUSION): eight bolts swinging out
    neutral_barrier = 782, // NEUTRAL_BARRIER (line 3052)
    analyze = 786,         // ANALYZE (line 3056)
    venom_icon = 788,      // VENOM_ICON (line 3057)
    freezing_icon = 789,   // FREEZING_ICON (line 3059)
    infrared_scan = 794,   // INFRARED_SCAN (line 3051)
    strip_accessory = 820, // STRIP_ACCESSORY (line 3021)
    cold_icon = 940,       // COLD_ICON (line 3060)
    max_pain = 1032,       // MAX_PAIN (line 2871)
    relieve = 1600,        // RELIEVE (line 2873)
};

// rn fx/prims/guard.rs textures (lines 15-60).
constexpr const char* shield = "data/texture/effect/shield.bmp";
constexpr const char* sword = "data/texture/effect/sword.bmp";
constexpr const char* weapons[8] = {
    "data/texture/유저인터페이스/item/루드라의활.bmp",   "data/texture/유저인터페이스/item/아트로스의흉기.bmp",
    "data/texture/유저인터페이스/item/모닝스타.bmp",     "data/texture/유저인터페이스/item/바스타드소드.bmp",
    "data/texture/유저인터페이스/item/글레이브.bmp",     "data/texture/유저인터페이스/item/블레이드휩.bmp",
    "data/texture/유저인터페이스/item/드래곤슬레이어.bmp", "data/texture/유저인터페이스/item/배틀액스.bmp",
};
constexpr const char* accessories[8] = {
    "data/texture/유저인터페이스/item/갈색반지.bmp",   "data/texture/유저인터페이스/item/금반지.bmp",
    "data/texture/유저인터페이스/item/금방울.bmp",     "data/texture/유저인터페이스/item/꽃반지.bmp",
    "data/texture/유저인터페이스/item/낡은펜던트.bmp", "data/texture/유저인터페이스/item/눈구슬반지.bmp",
    "data/texture/유저인터페이스/item/상자.bmp",       "data/texture/유저인터페이스/item/수제초콜렛.bmp",
};
constexpr const char* guard_k = "data/texture/effect/guardK.tga";
constexpr const char* guard_k2 = "data/texture/effect/guardK2.tga";
constexpr const char* tile = "data/texture/effect/a01.bmp";
constexpr const char* holy_tile = "data/texture/effect/성체강복.tga";
// rn fx/prims/circle.rs (lines 13-17).
constexpr const char* circle_texture = "data/texture/effect/마법진1-3.bmp";
constexpr const char* target_texture = "data/texture/effect/target3.bmp";
constexpr const char* venom_texture = "data/texture/effect/베놈_상태.bmp";
constexpr const char* freezing_texture = "data/texture/effect/빙결_상태.bmp";
constexpr const char* cold_texture = "data/texture/effect/얼음결정체1.tga";
// rn fx/prims/mechanic.rs ELEC (line 13), first.rs STREAK (line 23), FASHASHA (line 28).
constexpr const char* elec = "data/texture/effect/elec1.tga";
constexpr const char* streak_texture = "data/texture/effect/ac_center2.tga";
constexpr const char* fashasha = "data/texture/effect/fashasha.tga";

// rn fx/prims/guard.rs ANTI_RGB, MAX_PAIN_RGB, RELIEVE_RGB, SHELLS, ROWS, COLUMNS, STRIP_TINT (lines 54-71).
constexpr Rgb3 max_pain_rgb{1, 100.0f / 255, 0};
constexpr Rgb3 relieve_rgb{100.0f / 255, 100.0f / 255, 1};
constexpr std::array<std::pair<Rgb3, bool>, 3> shells{{
    {{205.0f / 255, 1, 205.0f / 255}, true}, {{155.0f / 255, 1, 155.0f / 255}, true}, {{225.0f / 255, 1, 225.0f / 255}, false}}};
constexpr float dome_height = 10;
constexpr std::array<std::array<float, 3>, 3> rows{{{315, 45, 2}, {0, 90, 3}, {45, 135, 2}}};
constexpr std::array<float, 5> columns{0, 45, 90, 135, 180};
constexpr Rgb3 strip_tint{250.0f / 255, 100.0f / 255, 100.0f / 255};

// One of the guard.rs flickers this group starts (rn Flicker::Strobe and
// Flicker::Outlined, line 123).
struct Flicker {
    std::uint32_t unit;
    double start;
    bool outlined;
    std::array<int, 3> rgb;
    std::uint32_t first, last;
};

// rn fx/prims/guard.rs Dome (line 107): anti set for Max Pain's and Relieve's (fixed) domes.
struct Dome {
    std::uint32_t unit;
    Vec3 at;
    double start;
    float facing;
    bool holy;
    std::optional<Rgb3> anti;
    bool all_k;
};

// rn fx/prims/guard.rs Piece and Strip (lines 85-104).
struct Piece {
    float half;
    const char* icon;
    int wait;
    float azimuth, elevation, spin, turn;
};
struct Strip {
    Vec3 at;
    double start;
    std::vector<Piece> pieces;
    bool upright;
};

// rn fx/prims/walls.rs Streak and Pulse (lines 193, 222) with PULSE_STREAKS (line 55).
struct Streak {
    float width;
    std::uint32_t born;
    float yaw, distance, speed, half;
};
struct Pulse {
    std::uint32_t unit;
    Vec3 at;
    double start;
    std::vector<Streak> streaks;
};

// rn fx/prims/circle.rs Circle, Marked, Icon (lines 39-58).
struct Circle {
    std::uint32_t unit;
    Vec3 at;
    double start;
    float first;
};
struct Mark {
    std::uint32_t unit;
    Vec3 at;
    double start;
};
struct Icon {
    std::uint32_t unit;
    Vec3 at;
    double start;
    const char* picture;
};

// rn fx/prims/first.rs Detecting and SIDE_SLIDE (not following their unit).
struct Ring {
    Vec3 at;
    double start;
    std::uint32_t slow = 17, fade = 40; // DETECTING; SIDE_SLIDE 10 and 30 (first.rs lines 638-651)
};

// rn fx/prims/radar.rs Element and Scan (lines 27-41).
struct Element {
    float arch;
    int heading;
    float alpha;
    std::uint32_t age;
};
struct Scan {
    std::uint32_t unit;
    Vec3 at;
    double start;
    std::uint32_t ticks;
    std::array<std::array<Element, 4>, 2> prims;
};

// rn fx/prims/mechanic.rs Arc and Field (lines 24-40).
struct Arc {
    std::uint32_t made;
    float dir, h;
    Vec3 origin;
    std::vector<float> alpha;
    [[nodiscard]] float alpha_at(std::uint32_t n) const {
        return n >= 1 && n - 1 < alpha.size() ? alpha[n - 1] : 0.0f;
    }
};
// EF_ELECTRIC2 (433): rustnarok has no drawing for it. What the original
// client does (open-midgard world/RagEffect.cpp ApplyElectric2 24929-24965,
// UpdateElectric2Primitive 4620-4667, RenderElectric2 4689-4752; GPL, read
// for behaviour only, written anew here): the effect launches the prim twice,
// four bolts each, all from the feet the way of the target (0 with none).
// A bolt is 21 points along that way, sample k at k / 5 of a reach growing
// 0.6 a tick, raised 8 and swung 15 h sin(angle k) up and down, h = 0.2 +
// 0.01 rand(6). On its first tick the angles are wound (21 steps of 18
// degrees from 0 or 180, shifting down the row each time it does not wrap),
// then all turn 8 degrees a tick. Its alpha climbs 15 + rand(6) a tick to
// tick 10 and falls 5 a tick from 21. Segments 1-18 are drawn as 3-sided
// tubes of radius 0.1 in elec1.tga, added on, blue with red and green
// rand(121) each, fainter towards both ends.
struct Bolt {
    float h;
    std::array<float, 21> angle{};
    float reach = 0;
    int alpha = 0;
    std::uint32_t ticks = 0;
};
struct Fusion {
    std::uint32_t unit;
    std::optional<Vec3> at;
    double start;
    float rise;
    std::array<Bolt, 8> bolts;
};

struct Field {
    std::uint32_t unit;
    std::optional<Vec3> last;
    double start;
    std::uint32_t prims;
    std::vector<Arc> arcs;
};

std::optional<body_glow::Rgb> fade_back(std::array<int, 3> from, std::uint32_t ticks) {
    // rn fx/prims/guard.rs fade_back (line 248).
    const int drift = int(ticks) * 8;
    std::array<int, 3> tint{};
    for (std::size_t c = 0; c < 3; ++c) tint[c] = std::min(255, from[c] + drift);
    if (tint == std::array<int, 3>{255, 255, 255}) return std::nullopt;
    return body_glow::Rgb{float(tint[0]) / 255, float(tint[1]) / 255, float(tint[2]) / 255};
}

void quad(std::vector<Vertex>& out, const Vertex& a, const Vertex& b, const Vertex& c, const Vertex& d) {
    out.insert(out.end(), {a, b, c, a, c, d});
}

class Group final : public Prim {
public:
    explicit Group(Rand rand) : rand_(std::move(rand)) {}

    bool handles(int id) const override {
        switch (id) {
        case full_strip: case oratio: case side_slide: case magic_circle: case weapon_crush: case acceleration: case shape_shift:
        case magnetic_field: case electric: case electric2: case neutral_barrier: case analyze: case venom_icon: case freezing_icon: case infrared_scan:
        case strip_accessory: case cold_icon: case max_pain: case relieve:
            return true;
        default: return false;
        }
    }

    void start(const Start& s, const Rand& rand) override {
        const auto unit = s.unit;
        switch (s.id) {
        case max_pain: // rn effects.rs line 4582, guard.rs max_pain (line 426)
            domes_.push_back({unit, s.at, s.now_ms, s.facing, false, max_pain_rgb, false});
            break;
        case relieve: // rn effects.rs line 4589, guard.rs relieve (line 431)
            domes_.push_back({unit, s.at, s.now_ms, s.facing, false, relieve_rgb, true});
            break;
        case neutral_barrier: // rn effects.rs line 4780, guard.rs neutral_barrier (line 415)
            domes_.push_back({unit, s.at, s.now_ms, s.facing, true, std::nullopt, false});
            flickers_.push_back({unit, s.now_ms, false, {0xFA, 0xFA, 0}, 10, 30});
            break;
        case full_strip: // rn effects.rs line 4892, guard.rs strip (line 349)
            burst(s, false, 8, [](int prim) { return prim % 2 == 0 ? std::pair{shield, 5.0f} : std::pair{sword, 9.0f}; }, rand);
            break;
        case weapon_crush: // rn effects.rs line 4832, guard.rs weapon_crush (line 359)
            burst(s, false, 8, [](int prim) { return std::pair{weapons[prim], 5.0f}; }, rand);
            break;
        case strip_accessory: // rn effects.rs line 4725, guard.rs accessory (line 354)
            burst(s, true, 8, [](int prim) { return std::pair{accessories[prim], prim == 6 ? 4.0f : 5.0f}; }, rand);
            break;
        case acceleration: case shape_shift: { // rn effects.rs line 4815
            // guard.rs pulse (line 466): bluish white in outline copies, ticks 0 to 60.
            flickers_.push_back({unit, s.now_ms, true, {0x9B, 0x9B, 0xFF}, 0, 60});
            // walls.rs pulse (line 591): 26 streaks, one each even tick to the 50th.
            Pulse pulse{unit, s.at, s.now_ms, {}};
            for (std::uint32_t born = 0; born <= 50; born += 2) {
                const float yaw = float(rand(360));
                const float distance = float(2 + rand(7));
                const float speed = float(40 + rand(50)) / 100.0f;
                const float half = float(40 + rand(100)) / 10.0f;
                const float width = 0.1f + 0.05f * float(rand(6));
                pulse.streaks.push_back({width, born, yaw, distance, speed, half});
            }
            pulses_.push_back(std::move(pulse));
            break;
        }
        case magic_circle: { // rn effects.rs line 4822, circle.rs oratio (line 99)
            std::erase_if(circles_, [&](const Circle& c) { return c.unit == unit; });
            const float first = float(rand(360));
            (void)rand(360);
            circles_.push_back({unit, s.at, s.now_ms, first});
            break;
        }
        case oratio: // rn effects.rs line 4277: first.rs DETECTING (line 638), staying where it was played.
            rings_.push_back({s.at, s.now_ms});
            break;
        case side_slide: // rn first.rs SIDE_SLIDE (line 648): Detecting's ring, slowing from 10, fading from 30;
            // not following its unit (first.rs line 430-450), so it stays where the slide started.
            rings_.push_back({s.at, s.now_ms, 10, 30});
            break;
        case analyze: // rn effects.rs line 4793: circle.rs mark (line 112), guard.rs analyze (line 441)
            (void)rand(360);
            marks_.push_back({unit, s.at, s.now_ms});
            flickers_.push_back({unit, s.now_ms, false, {0xFA, 0xFA, 0xFA}, 10, 90});
            break;
        case venom_icon: case freezing_icon: case cold_icon: { // rn effects.rs line 4798, circle.rs icon (line 118)
            const char* picture = s.id == venom_icon ? venom_texture : s.id == freezing_icon ? freezing_texture : cold_texture;
            std::erase_if(icons_, [&](const Icon& i) { return i.unit == unit && i.picture == picture; });
            icons_.push_back({unit, s.at, s.now_ms, picture});
            break;
        }
        case infrared_scan: { // rn effects.rs line 4775, radar.rs scan (line 110)
            Scan scan{unit, s.at, s.now_ms, 0, {}};
            for (auto& elements : scan.prims) {
                for (std::size_t k = 0; k < 4; ++k) {
                    static constexpr std::array<float, 4> alpha{250, 110, 80, 50}; // radar.rs ALPHA
                    elements[k] = {0.01f * float(rand(11)), radar_heading(s.facing), alpha[k], 0};
                }
            }
            scans_.push_back(scan);
            break;
        }
        case magnetic_field: // rn effects.rs line 4771, mechanic.rs magnetic_field (line 124)
            fields_.push_back({unit, unit ? std::nullopt : std::optional<Vec3>(s.at), s.now_ms, 0, {}});
            break;
        case electric:
            // rustnarok has no drawing for 432. The original client's
            // "Electric" handler (open-midgard world/RagEffect.cpp:28220-28233
            // and ApplyElectric 24894-24927, GPL, read for behaviour only)
            // makes, on ticks 20-23, two prims of 4 lightning arcs in
            // effect\elec1.tga with rise bases 0 and 180, the same 32 arcs as
            // Magnetic Field's above; so the field, 20 ticks (320 ms) late.
            fields_.push_back({unit, unit ? std::nullopt : std::optional<Vec3>(s.at), s.now_ms + 20 * tick_ms, 0, {}});
            break;
        case electric2: {
            Fusion f{unit, unit ? std::nullopt : std::optional<Vec3>(s.at), s.now_ms, 0, {}};
            if (s.target) f.rise = float(bearing((*s.target)[0] - s.at[0], (*s.target)[2] - s.at[2]));
            for (std::size_t b = 0; b < 8; ++b) {
                f.bolts[b].h = 0.2f + 0.01f * float(rand_(6));
                f.bolts[b].angle[0] = b % 2 ? 180.0f : 0.0f;
            }
            fusions_.push_back(f);
            break;
        }
        default: break;
        }
    }

    void advance(double now, const PositionOf& position_of) override {
        const auto gone = [&](std::uint32_t unit) { return unit && !position_of(unit); };
        // rn fx/prims/radar.rs Radar::advance (line 117).
        for (auto& scan : scans_) {
            while (scan.ticks < std::min<std::uint32_t>(passes(scan.start, now), 300)) {
                ++scan.ticks;
                for (std::size_t v = 0; v < 2; ++v) {
                    for (std::size_t k = 0; k < 4; ++k) {
                        // radar.rs Element::step (line 58).
                        auto& e = scan.prims[v][k];
                        ++e.age;
                        if (e.age > 10 * k) e.heading = (((e.heading + (v == 0 ? -2 : 2)) % 360) + 360) % 360;
                        if (e.age > 60) e.alpha = std::max(0.0f, e.alpha - 6);
                    }
                }
            }
        }
        // rn fx/prims/mechanic.rs Mechanic::advance (line 147): the arcs stay
        // where the caster stood when they came.
        for (auto& field : fields_) {
            if (field.unit) {
                if (const auto feet = position_of(field.unit)) field.last = feet;
            }
            const auto due = passes(field.start, now);
            while (field.prims < 4 && due > field.prims) {
                if (field.last) {
                    for (const float base : {0.0f, 180.0f}) {
                        for (int k = 0; k < 4; ++k) {
                            const float h = 0.01f * float(rand_(11));
                            const Vec3& f = *field.last;
                            field.arcs.push_back({field.prims, 45.0f * float(k) + base, h, {f[0], f[1] + 5, f[2]}, {}});
                        }
                    }
                }
                ++field.prims;
            }
            for (auto& arc : field.arcs) {
                const std::uint32_t ticks = std::min<std::uint32_t>(due > arc.made ? due - arc.made : 0u, 300u - 1u - arc.made);
                while (arc.alpha.size() < ticks) {
                    const auto n = std::uint32_t(arc.alpha.size()) + 1;
                    const float before = arc.alpha.empty() ? 0.0f : arc.alpha.back();
                    float alpha;
                    if (n <= 25) alpha = before + 5.0f + float(rand_(4));
                    else if (n <= 37) alpha = before;
                    else alpha = std::max(0.0f, before - 2);
                    arc.alpha.push_back(alpha);
                }
            }
        }
        // rn fx/prims/guard.rs Guard::advance (line 548), walls.rs (line 716),
        // circle.rs (line 129), first.rs (Detecting's 57 draws), radar.rs and
        // mechanic.rs (300 ticks); and what lost its unit.
        std::erase_if(strips_, [&](const Strip& x) { return passes(x.start, now) > 300; });
        std::erase_if(domes_, [&](const Dome& x) { return passes(x.start, now) > 200 || gone(x.unit); });
        std::erase_if(flickers_, [&](const Flicker& x) { return passes(x.start, now) > 300 || gone(x.unit); });
        std::erase_if(pulses_, [&](const Pulse& x) { return passes(x.start, now) > 100 || gone(x.unit); });
        std::erase_if(circles_, [&](const Circle& x) { return gone(x.unit); });
        std::erase_if(marks_, [&](const Mark& x) { return passes(x.start, now) > 100 || gone(x.unit); });
        std::erase_if(icons_, [&](const Icon& x) { return gone(x.unit); });
        std::erase_if(rings_, [&](const Ring& x) { return passes(x.start, now) > 57; });
        std::erase_if(scans_, [&](const Scan& x) { return passes(x.start, now) > 300 || gone(x.unit); });
        std::erase_if(fields_, [&](const Field& x) { return passes(x.start, now) > 300; });
        for (auto& f : fusions_) {
            if (f.unit) {
                if (const auto feet = position_of(f.unit)) f.at = feet;
            }
            const auto due = passes(f.start, now);
            for (auto& b : f.bolts) {
                while (b.ticks < due) {
                    ++b.ticks;
                    b.reach += 0.6f;
                    if (b.ticks <= 10) b.alpha += 15 + int(rand_(6));
                    if (b.ticks > 20) b.alpha = std::max(0, b.alpha - 5);
                    if (b.ticks == 1) {
                        for (int step = 0; step < 21; ++step) {
                            b.angle[0] += 18;
                            if (b.angle[0] >= 360) {
                                b.angle[0] -= 360;
                            } else {
                                for (int i = 19; i >= 0; --i) b.angle[std::size_t(i + 1)] = b.angle[std::size_t(i)];
                            }
                        }
                    } else {
                        for (auto& a : b.angle) a = std::fmod(a + 8, 360.0f);
                    }
                }
            }
        }
        std::erase_if(fusions_, [&](const Fusion& f) {
            return (f.unit && !position_of(f.unit)) ||
                   (passes(f.start, now) > 20 && std::ranges::all_of(f.bolts, [](const Bolt& b) { return b.alpha <= 0; }));
        });
    }

    void fusion_meshes(const Frame& frame, std::vector<Mesh>& out) const {
        for (const auto& f : fusions_) {
            if (!f.at || passes(f.start, frame.now_ms) == 0) continue;
            Mesh all{elec, {}, {1, 1, 1, 1}, true};
            for (const auto& b : f.bolts) {
                if (b.ticks == 0 || b.alpha <= 0) continue;
                const auto point = [&](int k) {
                    const float radial = float(k) * 0.2f * b.reach;
                    const float jx = 0.1f * float(rand_(11)) - 0.5f, jy = 0.1f * float(rand_(11)) - 0.5f,
                                jz = 0.1f * float(rand_(11)) - 0.5f;
                    return Vec3{(*f.at)[0] + radial * cosd(f.rise) + jx,
                                (*f.at)[1] + 8 + 15 * b.h * sind(b.angle[std::size_t(k)]) - jy,
                                (*f.at)[2] + radial * sind(f.rise) + jz};
                };
                std::array<Vec3, 21> points{};
                for (int k = 0; k < 21; ++k) points[std::size_t(k)] = point(k);
                for (int k = 1; k <= 18; ++k) {
                    const int span = 150 - 15 * k, spread = -135 + 15 * k;
                    const int alpha = span <= 0 ? b.alpha + span : b.alpha + spread;
                    if (alpha <= 0) continue;
                    const Vec3 a = points[std::size_t(k)], c = points[std::size_t(std::min(k + 1, 20))];
                    for (int j = 1; j <= 3; ++j) {
                        const auto inner = tube_corner(a, c, 120.0f * float(j), 0.1f);
                        const auto outer = tube_corner(a, c, 120.0f * float(j - 1), 0.1f);
                        const float red = float(rand_(121)), green = float(rand_(121));
                        tube_quad(all.corners, inner.first, inner.second, outer.second, outer.first);
                        all.colors.resize(all.corners.size(), {red / 255, green / 255, 1, float(std::min(alpha, 255)) / 255});
                    }
                }
            }
            if (!all.corners.empty()) out.push_back(std::move(all));
        }
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        const double now = frame.now_ms;
        // rn fx/prims/guard.rs Guard::meshes (line 565): the domes on ages 1 to 42.
        for (const auto& dome : domes_) {
            const auto feet = feet_of(frame, dome.unit, dome.at);
            const auto n = passes(dome.start, now);
            if (feet && n >= 1 && n < 43) dome_walls(dome, *feet, n, out);
        }
        // rn fx/prims/guard.rs upright_pieces (line 596): Strip Accessory's icons
        // in turning upright planes, a mesh each (their alphas differ).
        for (const auto& strip : strips_) {
            const auto p = passes(strip.start, now);
            if (!strip.upright || p == 0) continue;
            const auto t = p - 1;
            for (const auto& piece : strip.pieces) {
                const int n = piece.wait + int(t) + 1;
                if (n < 1 || n > 60) continue;
                const float radius = 12.0f + float(n);
                const Vec3 centre{strip.at[0] + radius * cosd(piece.elevation) * cosd(piece.azimuth),
                                  strip.at[1] + radius * sind(piece.elevation),
                                  strip.at[2] + radius * cosd(piece.elevation) * sind(piece.azimuth)};
                const float turn = std::fmod(piece.turn + 5.0f * float(t + 1), 360.0f);
                const auto corner = [&](int j, float u, float v) {
                    const float a = std::fmod(piece.spin + 90.0f * float(j), 360.0f);
                    return Vertex{centre[0] + piece.half * cosd(a) * cosd(turn), centre[1] - piece.half * sind(a),
                                  centre[2] + piece.half * cosd(a) * sind(turn), u, v};
                };
                Mesh mesh{piece.icon, {}, {strip_tint[0], strip_tint[1], strip_tint[2],
                                           std::clamp(std::trunc(coin_alpha(std::uint32_t(n))), 0.0f, 255.0f) / 255}, true};
                quad(mesh.corners, corner(0, 0, 1), corner(1, 1, 1), corner(2, 1, 0), corner(3, 0, 0));
                mesh.on_top = true; // fx-rest: effects.rs line 6531, seen through the ground
                out.push_back(std::move(mesh));
            }
        }
        // rn fx/prims/walls.rs Walls::meshes pulses (line 795), Streak::blades (line 364).
        for (const auto& pulse : pulses_) {
            const auto feet = feet_of(frame, pulse.unit, pulse.at);
            const auto p1 = passes(pulse.start, now);
            if (!feet || p1 == 0) continue;
            const auto tick = p1 - 1;
            for (const auto& streak : pulse.streaks) {
                if (tick < streak.born || tick - streak.born >= 50) continue;
                const auto p = tick - streak.born;
                const Vec3 centre{(*feet)[0] + streak.distance * sind(streak.yaw), (*feet)[1] + streak.speed * float(p + 1),
                                  (*feet)[2] + streak.distance * cosd(streak.yaw)};
                const float alpha = std::clamp(burst_alpha(p, 0, 3, 60, 30, 50), 0.0f, 255.0f) / 255;
                Mesh mesh{streak_texture, {}, {1, 1, 1, alpha}, false};
                for (const bool along_x : {true, false}) {
                    const auto corner = [&](float side, float end) {
                        const float x = along_x ? side * streak.width : 0, z = along_x ? 0 : side * streak.width;
                        return Vertex{centre[0] + x, centre[1] + end * streak.half, centre[2] + z, end > 0 ? 0.0f : 1.0f,
                                      side < 0 ? 1.0f : 0.0f};
                    };
                    quad(mesh.corners, corner(-1, 1), corner(1, 1), corner(1, -1), corner(-1, -1));
                }
                out.push_back(std::move(mesh));
            }
        }
        // rn fx/prims/first.rs meshes DETECTING (line 638), ring_square (line 1025): blended, 5 up.
        for (const auto& ring : rings_) {
            const auto p = passes(ring.start, now);
            if (p == 0 || p - 1 >= 57) continue;
            const auto a = p - 1;
            const float half = ring_half(a, ring.slow);
            const auto corner = [&](float across, float along, float u, float v) {
                return Vertex{ring.at[0] + across * half, ring.at[1] + 5, ring.at[2] + along * half, u, v};
            };
            const auto va = corner(1, 1, 0, 0), vb = corner(1, -1, 1, 0), vc = corner(-1, 1, 0, 1), vd = corner(-1, -1, 1, 1);
            out.push_back(Mesh{fashasha, {va, vb, vc, vd, vc, vb}, {1, 1, 1, burst_alpha(a, 254, 0, 254, ring.fade, 57) / 255}, false});
        }
        scan_meshes(frame, out);
        field_meshes(frame, out);
        fusion_meshes(frame, out);
    }

    void squares(const Frame& frame, std::vector<Square>& out) const override {
        const double now = frame.now_ms;
        // rn fx/effects.rs line 7293 and guard.rs pieces (line 575): Full
        // Strip's and Weapon Crush's icons, red squares facing the camera, added on.
        for (const auto& strip : strips_) {
            const auto p = passes(strip.start, now);
            if (strip.upright || p == 0) continue;
            const auto t = p - 1;
            for (const auto& piece : strip.pieces) {
                const int n = piece.wait + int(t) + 1;
                if (n < 1 || n > 60) continue;
                const float radius = 12.0f + float(n);
                const Vec3 at{strip.at[0] + radius * cosd(piece.elevation) * cosd(piece.azimuth),
                              strip.at[1] - radius * sind(piece.elevation),
                              strip.at[2] + radius * cosd(piece.elevation) * sind(piece.azimuth)};
                const float spin = std::fmod(piece.spin + 3.0f * float(t + 1), 360.0f);
                // ground.rs plain_square (line 198), half * PIXELS_PER_UNIT px.
                std::array<std::array<float, 2>, 4> px{};
                for (int j = 0; j < 4; ++j) {
                    const float a = spin + 90.0f * float(j);
                    px[std::size_t(j)] = {piece.half * 7 * cosd(a), piece.half * 7 * sind(a)};
                }
                const float alpha = std::clamp(std::trunc(coin_alpha(std::uint32_t(n))), 0.0f, 255.0f) / 255;
                out.push_back({piece.icon, at, 0, {strip_tint[0], strip_tint[1], strip_tint[2], alpha}, true, from_screen(px)});
            }
        }
        // rn fx/prims/circle.rs mark_quads (line 133): Analyze's diamond 10 over the feet, added on.
        for (const auto& mark : marks_) {
            const auto feet = feet_of(frame, mark.unit, mark.at);
            const auto n = passes(mark.start, now);
            if (!feet || n < 1 || n > 99) continue;
            const float r = (24.0f + 24.0f * sind(float(2 * n % 360)) * 0.05f) * 7;
            out.push_back({target_texture, {(*feet)[0], (*feet)[1] + 10, (*feet)[2]}, 0, {1, 1, 1, 250.0f / 255}, true,
                           from_screen({{{r, 0}, {0, r}, {-r, 0}, {0, -r}}})});
        }
        // rn fx/prims/circle.rs quads (line 180) and corners (line 88): Oratio's
        // circle 30 over the feet, #339999 at 250, added on.
        for (const auto& circle : circles_) {
            const auto feet = feet_of(frame, circle.unit, circle.at);
            const auto n = passes(circle.start, now);
            if (!feet || n == 0) continue;
            const float turn = circle_turn(circle.first, n), half = circle_half(n) * 7;
            const auto v = [&](float j) { return std::array<float, 2>{half * cosd(turn - 90 * j), half * sind(turn - 90 * j)}; };
            out.push_back({circle_texture, {(*feet)[0], (*feet)[1] + 30, (*feet)[2]}, 0,
                           {51.0f / 255, 153.0f / 255, 153.0f / 255, 250.0f / 255}, true, from_screen({v(1), v(0), v(3), v(2)})});
        }
        // rn fx/prims/circle.rs icon_quads (line 154): upright and mirrored, 30
        // over the feet and 768 / 16 px higher (the STR_RISE it is given is
        // taken off again by the drawer over everything, effects.rs line 7065).
        for (const auto& icon : icons_) {
            const auto feet = feet_of(frame, icon.unit, icon.at);
            const auto n = passes(icon.start, now);
            if (!feet || n == 0) continue;
            const float h = venom_half(n) * std::numbers::sqrt2_v<float> / 2 * 7;
            const float up = -768.0f / 16;
            out.push_back({icon.picture, {(*feet)[0], (*feet)[1] + 30, (*feet)[2]}, 0, {1, 1, 1, venom_alpha(n) / 255}, false,
                           from_screen({{{h, h + up}, {-h, h + up}, {-h, -h + up}, {h, -h + up}}})});
            out.back().on_top = true; // fx-rest: effects.rs line 7063, over everything
        }
    }

    body_glow::Glow glow(std::uint32_t unit, double now) const override {
        // rn fx/prims/guard.rs glow (line 631), flicker_at (line 223) and body_tint (line 636).
        using namespace body_glow;
        Glow out;
        bool found = false;
        std::optional<Rgb> fade;
        for (const auto& f : flickers_) {
            if (f.unit != unit) continue;
            const auto p = passes(f.start, now);
            if (p == 0) continue;
            const auto e = p - 1;
            const bool even = e % 2 == 0;
            const Rgb rgb{float(f.rgb[0]) / 255, float(f.rgb[1]) / 255, float(f.rgb[2]) / 255};
            if (!found && e >= f.first && e <= f.last) {
                found = true;
                if (f.outlined) out.flags = even ? (outline | additive) : outline;
                else out.flags = even ? additive : 0;
                out.tint = even ? rgb : Rgb{1, 1, 1};
            }
            if (!fade && e > f.last) fade = fade_back(f.rgb, e - f.last);
        }
        out.tint = mix(out.tint, fade);
        return out;
    }

    void forget_status(std::uint32_t unit, std::uint32_t status, double) override {
        // fx-rest: rn fx/effects.rs forget_status (lines 6378-6383): Oratio's
        // status (330) takes the circle (circle.rs forget, line 107); Venom
        // Impress (328), freezing (351) and cold (437) their icons
        // (status_icon, line 3063; circle.rs forget_icon, line 124).
        if (status == 330) std::erase_if(circles_, [&](const Circle& c) { return c.unit == unit; });
        const char* picture = status == 328 ? venom_texture : status == 351 ? freezing_texture : status == 437 ? cold_texture : nullptr;
        if (picture) std::erase_if(icons_, [&](const Icon& i) { return i.unit == unit && i.picture == picture; });
    }

    bool idle() const override {
        // Oratio's circle and the status icons stand for their status (they
        // end with it, forget_status) and do not hold the effect test back.
        return strips_.empty() && domes_.empty() && flickers_.empty() && pulses_.empty() && marks_.empty() &&
               rings_.empty() && scans_.empty() && fields_.empty() && fusions_.empty();
    }

    void clear() override {
        strips_.clear();
        domes_.clear();
        flickers_.clear();
        pulses_.clear();
        circles_.clear();
        marks_.clear();
        icons_.clear();
        rings_.clear();
        scans_.clear();
        fields_.clear();
        fusions_.clear();
    }

private:
    static std::optional<Vec3> feet_of(const Frame& frame, std::uint32_t unit, Vec3 at) {
        if (!unit) return at;
        if (!frame.position_of || !*frame.position_of) return std::nullopt;
        return (*frame.position_of)(unit);
    }

    template <class IconOf>
    void burst(const Start& s, bool upright, int prims, IconOf icon_of, const Rand& rand) {
        // rn fx/prims/guard.rs burst (line 385): per piece its wait, azimuth,
        // elevation, spin and the upright plane's turn.
        Strip strip{s.at, s.now_ms, {}, upright};
        for (int prim = 0; prim < prims; ++prim) {
            for (int i = 0; i < 4; ++i) {
                const int wait = -18 - int(rand(30));
                const float azimuth = float(rand(360)), elevation = float(rand(360)), spin = float(rand(360));
                const float turn = float(rand(360));
                const auto [icon, half] = icon_of(prim);
                strip.pieces.push_back({half, icon, wait, azimuth, elevation, spin, turn});
            }
        }
        strips_.push_back(std::move(strip));
    }

    static void dome_walls(const Dome& dome, Vec3 feet, std::uint32_t n, std::vector<Mesh>& out) {
        // rn fx/prims/guard.rs Dome::walls (line 283): 45 tiles in three shells.
        const float alpha = dome_alpha(n) / 255;
        const bool fixed = dome.anti.has_value();
        const float turn = fixed ? rem360(std::trunc(dome.facing) + 270.0f) : dome_turn(dome.facing, n);
        const float grow = dome_grow(n);
        for (std::size_t shell = 0; shell < 3; ++shell) {
            const auto& [shell_rgb, shell_additive] = shells[shell];
            float radius, lift;
            if (fixed) {
                radius = shell == 0 ? 7.8f : shell == 1 ? 8.0f : 8.2f + grow;
                lift = shell == 0 ? 9.8f : 7.8f;
            } else {
                radius = shell == 0 ? dome_height : shell == 1 ? dome_height + 0.2f : dome_height + 0.4f + grow;
                lift = shell == 0 ? dome_height + 2 : dome_height;
            }
            const Rgb3 rgb = dome.anti.value_or(shell_rgb);
            const bool additive = shell_additive || dome.all_k;
            const char* texture = fixed ? (shell == 2 && !dome.all_k ? guard_k2 : guard_k)
                                        : (dome.holy && additive ? holy_tile : tile);
            Mesh mesh{texture, {}, {rgb[0], rgb[1], rgb[2], alpha}, additive};
            for (const auto& [latitude, tilt, half] : rows) {
                for (const float column : columns) {
                    const float a = rem360(column + turn - 90), b = rem360(column + turn - 180);
                    // The game's y points down: the client's up is its negative.
                    const Vec3 centre{radius * cosd(latitude) * cosd(a), -(radius * sind(latitude) - lift),
                                      radius * cosd(latitude) * sind(a)};
                    const auto corner = [&](float x, float y, float z, float u, float v) {
                        return Vertex{feet[0] + centre[0] + x * cosd(b) - z * sind(b), feet[1] + centre[1] - y,
                                      feet[2] + centre[2] + z * cosd(b) + x * sind(b), u, v};
                    };
                    const float up = half * sind(tilt), deep = half * cosd(tilt);
                    quad(mesh.corners, corner(half, up, deep, 0, 1), corner(-half, up, deep, 1, 1),
                         corner(-half, -up, -deep, 1, 0), corner(half, -up, -deep, 0, 0));
                }
            }
            out.push_back(std::move(mesh));
        }
    }

    // rn fx/prims/radar.rs corner (line 90) and mechanic.rs tube's offsets
    // (line 101): a corner 120 j degrees round the segment a to b, radius r.
    static std::pair<Vec3, Vec3> tube_corner(Vec3 a, Vec3 b, float theta, float r) {
        const float angle = std::fmod(float(bearing(a[0] - b[0], a[2] - b[2])) + 90.0f, 360.0f);
        const Vec3 o{r * cosd(theta) * cosd(angle), r * sind(theta), r * cosd(theta) * sind(angle)};
        return {Vec3{a[0] + o[0], a[1] + o[1], a[2] + o[2]}, Vec3{b[0] + o[0], b[1] + o[1], b[2] + o[2]}};
    }

    // radar.rs quad (line 99): p, q, r, s at uv (0, 1), (1, 1), (1, 0), (0, 0).
    static void tube_quad(std::vector<Vertex>& out, Vec3 p, Vec3 q, Vec3 r, Vec3 s) {
        quad(out, {p[0], p[1], p[2], 0, 1}, {q[0], q[1], q[2], 1, 1}, {r[0], r[1], r[2], 1, 0}, {s[0], s[1], s[2], 0, 0});
    }

    void scan_meshes(const Frame& frame, std::vector<Mesh>& out) const {
        // rn fx/prims/radar.rs Radar::meshes (line 132): added on, the points
        // shaking afresh each frame. One mesh a tube segment and one a sheet
        // (rustnarok's wall carries a tint per vertex).
        for (const auto& scan : scans_) {
            const auto feet = feet_of(frame, scan.unit, scan.at);
            if (!feet || passes(scan.start, frame.now_ms) == 0) continue;
            for (const auto& elements : scan.prims) {
                std::vector<std::pair<Vec3, Vec3>> first;
                for (std::size_t k = 0; k < 4; ++k) {
                    const auto& element = elements[k];
                    if (element.age == 0 || element.alpha <= 0) continue;
                    // radar.rs Element::points (line 70).
                    std::array<Vec3, 20> points{};
                    for (std::uint32_t i = 0; i < 20; ++i) {
                        const float r = profile(i) / 90.0f * 20.0f;
                        const float ja = 0.1f * float(rand_(7)) - 0.3f, jb = 0.1f * float(rand_(7)) - 0.3f,
                                    jc = 0.1f * float(rand_(7)) - 0.3f;
                        points[i] = {(*feet)[0] + cosd(float(element.heading)) * r + jb,
                                     (*feet)[1] + 12.0f + 20.0f * element.arch * sind(profile(i)) + ja,
                                     (*feet)[2] + sind(float(element.heading)) * r + jc};
                    }
                    Mesh sheet{elec, {}, {1, 0, 0, 0}, true};
                    if (k > 0) sheet.color[3] = std::floor(element.alpha / std::array<float, 4>{0, 3, 2, 1}[k]) / 255;
                    for (std::size_t i = 1; i <= 18; ++i) {
                        const Vec3 a = points[i], b = points[i + 1];
                        const auto rim = tube_corner(a, b, 0, 0.1f);
                        if (k == 0) {
                            first.push_back(rim);
                            const float alpha = element.alpha - 5.0f * float(i);
                            if (alpha <= 0) continue;
                            Mesh tube{elec, {}, {1, 3.0f * float(i) / 255, 3.0f * float(i) / 255, alpha / 255}, true};
                            for (int j = 1; j <= 3; ++j) {
                                const auto inner = tube_corner(a, b, 120.0f * float(j), 0.1f);
                                const auto outer = tube_corner(a, b, 120.0f * float(j - 1), 0.1f);
                                tube_quad(tube.corners, inner.first, inner.second, outer.second, outer.first);
                            }
                            out.push_back(std::move(tube));
                        } else if (i - 1 < first.size() && sheet.color[3] > 0) {
                            const auto& zero = first[i - 1];
                            tube_quad(sheet.corners, rim.first, rim.second, zero.second, zero.first);
                        }
                    }
                    if (!sheet.corners.empty()) out.push_back(std::move(sheet));
                }
            }
        }
    }

    void field_meshes(const Frame& frame, std::vector<Mesh>& out) const {
        // rn fx/prims/mechanic.rs Mechanic::meshes (line 178): added on, each
        // tube quad in its own random colour (a mesh each here).
        for (const auto& field : fields_) {
            const auto p = passes(field.start, frame.now_ms);
            if (p == 0) continue;
            const auto t = p - 1;
            // fx-rest: rustnarok tints each vertex (MeshVertex tint); one mesh a
            // field with a colour per corner instead of one mesh a quad.
            Mesh all{elec, {}, {1, 1, 1, 1}, true};
            for (const auto& arc : field.arcs) {
                if (t + 1 < arc.made) continue;
                const auto n = t + 1 - arc.made;
                if (n < 1 || arc.alpha_at(n) <= 0) continue;
                // mechanic.rs Arc::points (line 82).
                const float r = 0.4f * float(n);
                std::array<Vec3, 21> points{};
                for (std::uint32_t s = 0; s < 21; ++s) {
                    const float rho = profile(s) / 90.0f * r;
                    float ja = 0, jb = 0, jc = 0;
                    if (s < 20) {
                        ja = 0.1f * float(rand_(7)) - 0.3f;
                        jb = 0.1f * float(rand_(7)) - 0.3f;
                        jc = 0.1f * float(rand_(7)) - 0.3f;
                    }
                    points[s] = {arc.origin[0] + cosd(arc.dir) * rho + jb,
                                 arc.origin[1] + 2.0f + r * arc.h * sind(profile(s)) - ja,
                                 arc.origin[2] + sind(arc.dir) * rho + jc};
                }
                for (std::size_t s = 1; s <= 18; ++s) {
                    const float alpha = arc.alpha_at(n) - 5.0f * float(s);
                    if (alpha <= 0) break;
                    // mechanic.rs tube (line 98): the green drawn first, then the red.
                    for (int j = 1; j <= 3; ++j) {
                        const auto inner = tube_corner(points[s], points[s + 1], 120.0f * float(j), 0.1f);
                        const auto outer = tube_corner(points[s], points[s + 1], 120.0f * float(j - 1), 0.1f);
                        const float green = float(rand_(100));
                        const float red = float(200 + rand_(50));
                        tube_quad(all.corners, inner.first, inner.second, outer.second, outer.first);
                        all.colors.resize(all.corners.size(), {red / 255, green / 255, 1, alpha / 255});
                    }
                }
            }
            if (!all.corners.empty()) out.push_back(std::move(all));
        }
    }

    Rand rand_;
    std::vector<Strip> strips_;
    std::vector<Dome> domes_;
    std::vector<Flicker> flickers_;
    std::vector<Pulse> pulses_;
    std::vector<Circle> circles_;
    std::vector<Mark> marks_;
    std::vector<Icon> icons_;
    std::vector<Ring> rings_;
    std::vector<Scan> scans_;
    std::vector<Field> fields_;
    std::vector<Fusion> fusions_;
};
} // namespace

std::unique_ptr<Prim> make_group_b() {
    auto engine = std::make_shared<std::minstd_rand>(0x5EED);
    return std::make_unique<Group>([engine](std::uint32_t n) { return n ? std::uint32_t((*engine)() % n) : 0u; });
}

std::unique_ptr<Prim> make_group_b(std::function<std::uint32_t(std::uint32_t)> rand) {
    return std::make_unique<Group>(std::move(rand));
}

} // namespace fx_proc
