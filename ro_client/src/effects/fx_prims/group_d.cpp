#include "effects/fx_prims/group_d.hpp"

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
// The IDs and what show() starts for them: rn fx/effects.rs show()
//   172-179 element change sheets (line 4594, cells.sheet)
//   901 FIRE_WAVE_FX, 941 WATER_SCREW_FX, 923 POISON_BUSTER_FX (lines 4693-4700, cells blasts)
//   921 VACUUM_EXTREME, 916-918 DEMONIC_FIRE..DEMONIC_FIRE_3 (lines 5463-5476, cells.stand / cells.ring)
//   497 SLIM_PITCHER (line 5014, ground.slim)
//   223 GANBANTEIN_FX (line 4965), 773 PHANTOM_RIBBONS (line 4811), 2338 FIGHTER_RISES (line 4419): walls ribbons
//   518 CART_TERMINATION (line 4869, spray.termination)
//   624 KAMAITACHI (line 5730, wheels.throw)
//   751 RELEASE, 806 BOOST_KNUCKLE, 935 TYPHOON_MISSILE (lines 5951/5941/5946, balls)
//   494 AXE_THROW (line 5757, boomerang.throw_axe)
//   1399 GROUND_DRIVE (lines 5150-5157, stone.heavens_drive)
//   944 STONE_RAIN (line 4674, elemental.stone_rain)
//   723 SPEAR_FLASH (line 5956, monk.hundred_spear)
// The aimed ones (624, 751, 806, 935, 494, 723) are launched by rn
// game.rs aimed (line 2275) only when both the caster's and the target's feet
// are known; without Start::target they draw nothing here either.

#include <algorithm>
#include <cmath>
#include <numbers>
#include <optional>
#include <string>
#include <vector>

namespace fx_proc {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }
// rn fx/prims/snow.rs PIXELS_PER_UNIT: sprite pixels a world unit (= 1 / sprite_scale).
constexpr float pixels_per_unit = 7;

using Rand = std::function<std::uint32_t(std::uint32_t)>;
using Px = std::array<std::array<float, 2>, 4>;
using Vertex = std::array<float, 5>;

float rem_euclid(float value, float by) {
    const float r = std::fmod(value, by);
    return r < 0 ? r + by : r;
}

// rn fx/prims/walls.rs tint (line 286): the alpha as a whole number of 255.
float whole_alpha(float alpha255) { return std::clamp(std::trunc(alpha255), 0.0f, 255.0f) / 255; }

// Effect IDs (rn fx/effects.rs consts).
enum : int {
    axe_throw = 494,         // AXE_THROW (line 2714)
    slim_pitcher = 497,      // SLIM_PITCHER (line 3171)
    cart_termination = 518,  // CART_TERMINATION (line 2748)
    kamaitachi = 624,        // KAMAITACHI (line 3090)
    spear_flash = 723,       // SPEAR_FLASH (line 3094)
    release = 751,           // RELEASE (line 3083)
    phantom_ribbons = 773,   // PHANTOM_RIBBONS (line 3075)
    boost_knuckle = 806,     // BOOST_KNUCKLE (line 3043)
    fire_wave_fx = 901,      // FIRE_WAVE_FX (line 2854)
    demonic_fire = 916,      // DEMONIC_FIRE (line 2849)
    demonic_fire_3 = 918,    // DEMONIC_FIRE_3 (line 2850)
    vacuum_extreme = 921,    // VACUUM_EXTREME (line 2851)
    wall_of_thorns = 912,    // fx-rest: WALL_OF_THORNS (line 2848)
    warmer = 929,            // fx-rest: WARMER (line 2860)
    poison_buster_fx = 923,  // POISON_BUSTER_FX (line 2852)
    typhoon_missile = 935,   // TYPHOON_MISSILE (line 2856)
    water_screw_fx = 941,    // WATER_SCREW_FX (line 2855)
    stone_rain = 944,        // STONE_RAIN (line 3009)
    ganbantein_fx = 223,     // GANBANTEIN_FX (line 3149)
    ground_drive = 1399,     // GROUND_DRIVE (line 3275)
    fighter_rises = 2338,    // FIGHTER_RISES (line 3156)
};

// ---- Textures and sprites (rn paths, '\' -> '/') ----
// rn fx/prims/cells.rs lines 15-21.
constexpr const char* breeze = "data/sprite/몬스터/breeze";
constexpr const char* ifrit = "data/sprite/몬스터/ifrit";
// fx-rest: rn cells.rs ANCIENT_TREE and IMP (lines 15, 18).
constexpr const char* ancient_tree = "data/sprite/몬스터/Ancient_tree";
constexpr const char* imp = "data/sprite/몬스터/imp";
constexpr const char* blast = "data/sprite/이팩트/m_ef03";
constexpr const char* water_blast = "data/sprite/이팩트/m_ef05";
// rn fx/prims/ground.rs lines 16, 20.
constexpr const char* flash_texture = "data/texture/effect/bbbb.bmp";
constexpr const char* red_potion = "data/texture/유저인터페이스/item/레드슬림포션.bmp";
// rn fx/prims/walls.rs lines 17, 19, 23.
constexpr const char* ring_white = "data/texture/effect/ring_white.tga";
constexpr const char* ring_purple = "data/texture/effect/ring_purple.tga";
constexpr const char* fighter_ring = "data/texture/effect/the_one_fighter_rises/the_one_fighter_rises/the_ring_00.tga";
// rn fx/prims/spray.rs line 11.
constexpr const char* dot_texture = "data/texture/effect/whitelight.tga";
// rn fx/prims/soul.rs BLADE (line 15), wheels.rs re-exports it.
constexpr const char* blade = "data/texture/effect/270바람.tga";
// rn fx/prims/balls.rs lines 14, 22.
constexpr const char* fire_ball_sprite = "data/sprite/이팩트/fireball";
constexpr const char* fist_sprite = "data/sprite/이팩트/남_로켓트펀치";
// rn fx/prims/boomerang.rs AXE (line 12).
constexpr const char* axe_texture = "data/texture/effect/토마.bmp";
// rn fx/prims/stone.rs STONE (line 12).
constexpr const char* stone_texture = "data/texture/effect/stone.bmp";
// rn fx/prims/elemental.rs STONE (line 12).
constexpr const char* stone_part = "data/texture/effect/stone_part.bmp";
// rn fx/prims/monk.rs SPEARS (line 19).
constexpr const char* spears_sprite = "data/sprite/이팩트/헌드레드스피어";

// rn fx/prims/cells.rs sheet_texture (line 190).
const char* sheet_texture(int id) {
    switch (id) {
    case 172: return "data/texture/effect/ring_black.tga";
    case 173: return "data/texture/effect/ring_red.tga";
    case 174: return "data/texture/effect/ring_blue.tga";
    case 175: return "data/texture/effect/ring_yellow.tga";
    case 176: return "data/texture/effect/ring_jadu.tga";
    case 177: return "data/texture/effect/ring_brown.tga";
    case 179: return "data/texture/effect/ring_purple.tga";
    default: return "data/texture/effect/ring_white.tga";
    }
}

constexpr std::array<float, 3> rgb(int r, int g, int b) { return {float(r) / 255, float(g) / 255, float(b) / 255}; }

// ---- Ribbons: rn fx/prims/walls.rs RibbonLook (line 68) ----
struct RibbonLook {
    const char* texture;
    std::array<float, 3> rgb;
    bool additive;
    float peak, height, fall, grow, lean_from, lean_floor, turn;
    std::uint32_t ticks;
};
// rn walls.rs GANBANTEIN (line 106).
constexpr RibbonLook ganbantein_look{ring_white, {1, 1, 1}, false, 200, 15, 8, 0.3f, 70, 40, 5, 34};
// rn walls.rs PHANTOM_MENACE (line 136) = STORM_BLAST (line 121) in ring_purple.
constexpr RibbonLook phantom_look{ring_purple, {1, 1, 1}, false, 100, 25, 2, 0.3f, 80, 40, 5, 59};
// rn walls.rs FIGHTER_RISES (line 159) = STEEL_BODY_RIBBONS (line 91), fall 4, 59 ticks.
constexpr RibbonLook fighter_look{fighter_ring, {1, 1, 1}, false, 200, 25, 4, 0.1f, 80, 30, 3, 59};

// rn walls.rs ribbon_alpha (line 386).
float ribbon_alpha(const RibbonLook& look, std::uint32_t t) {
    if (t <= 10) return look.peak / 10 * float(t);
    return std::max(look.peak - look.fall * float(t - 10), 0.0f);
}
// rn walls.rs ribbon_shape (line 391): radius, lean, turn.
std::array<float, 3> ribbon_shape(const RibbonLook& look, int k, std::uint32_t t) {
    return {float(k + 1) + look.grow * float(t), std::max(look.lean_from - float(t), look.lean_floor),
            std::fmod(90.0f * float(k) + look.turn * float(t), 360.0f)};
}
// rn walls.rs ribbon_top (line 396).
float ribbon_top(const RibbonLook& look, int k, std::uint32_t s, std::uint32_t t) {
    const float wave = look.height * sind(9.0f * float(s));
    return wave + wave * 0.15f * sind(float((t + 90 * std::uint32_t(k)) % 360));
}
// rn fx/prims/sage.rs ring_point (line 108).
std::array<Vec3, 2> ring_point(Vec3 at, float angle, float radius, float height, float lean) {
    const float sin = sind(angle), cos = cosd(angle);
    const float out = radius + height * cosd(lean);
    return {Vec3{at[0] + radius * cos, at[1], at[2] + radius * sin},
            Vec3{at[0] + out * cos, at[1] + height * sind(lean), at[2] + out * sin}};
}
// rn fx/prims/sage.rs ring_quads (line 116).
void ring_quads(const std::vector<std::array<Vec3, 2>>& points, std::vector<Vertex>& out) {
    for (std::size_t quad = 0; quad + 1 < points.size(); ++quad) {
        const auto& [foot, top] = points[quad];
        const auto& [next_foot, next_top] = points[quad + 1];
        const float u0 = float(quad) / 21, u1 = float(quad + 1) / 21;
        const Vertex a{foot[0], foot[1], foot[2], u0, 1}, b{top[0], top[1], top[2], u0, 0},
            c{next_foot[0], next_foot[1], next_foot[2], u1, 1}, d{next_top[0], next_top[1], next_top[2], u1, 0};
        out.insert(out.end(), {a, b, c, b, c, d});
    }
}

// ---- Flights: rn fx/prims/balls.rs Flight (line 87) ----
constexpr float fire_ball_near = 3;  // balls.rs FIRE_BALL_NEAR (line 44)
constexpr std::uint32_t fire_ball_life = 20;
constexpr float fire_ball_rise = 15;

struct Flight {
    double born = 0;
    std::uint32_t ticks = 0, moves = 0;
    Vec3 from{};
    std::array<float, 2> step{}, aim{};
    float bearing = 0;

    // rn balls.rs Flight::new (line 101).
    static Flight make(double born, Vec3 from, float rise, Vec3 to, std::uint32_t life) {
        Flight f;
        f.born = born;
        f.step = {(to[0] - from[0]) / float(life), (to[2] - from[2]) / float(life)};
        f.bearing = group_d::step_rot(to[0] - from[0], to[2] - from[2]);
        f.from = {from[0], from[1] + rise, from[2]};
        f.aim = {to[0], to[2]};
        return f;
    }
    // rn balls.rs Flight::offset (line 108).
    static Flight offset(double born, Vec3 from, float rise, Vec3 to, std::uint32_t life, float off) {
        const float dx = to[0] - from[0], dz = to[2] - from[2];
        const float bearing = rem_euclid(group_d::step_rot(dx, dz) + off, 360);
        const float heading = std::trunc(bearing);
        const float a = heading == 0 ? 0.0f : heading - 1;
        const float each = std::hypot(dx, dz) / float(life);
        Flight f = make(born, from, rise, to, life);
        f.step = {each * sind(a), -each * cosd(a)};
        f.bearing = bearing;
        return f;
    }
    // rn balls.rs Flight::skewed (line 119).
    static Flight skewed(double born, Vec3 from, float rise, Vec3 to, std::uint32_t life) {
        const float dx = to[0] - from[0], dz = to[2] - from[2];
        const float heading = std::trunc(group_d::step_rot(dx, dz));
        const float a = heading == 0 ? 0.0f : heading - 1;
        const float each = std::hypot(dx, dz) / float(life);
        Flight f = make(born, from, rise, to, life);
        f.step = {each * sind(a), -each * cosd(a)};
        return f;
    }
    [[nodiscard]] Vec3 at() const {
        const float steps = float(moves);
        return {from[0] + step[0] * steps, from[1], from[2] + step[1] * steps};
    }
    void go() { ++ticks, ++moves; }
    [[nodiscard]] bool near_aim() const {
        const auto p = at();
        return std::hypot(p[0] - aim[0], p[2] - aim[1]) <= fire_ball_near;
    }
};

// ---- Spikes: rn fx/prims/stone.rs Spike (line 46), only what Heaven's/Ground Drive uses ----
struct Spike {
    double born = 0;
    std::uint32_t age = 0, life = 0, ends = 0;
    Vec3 base{};
    std::array<Vec3, 3> axes{};
    float half = 0, height = 0, rise = 0, speed = 0, change = 0;
    std::optional<std::pair<std::uint32_t, float>> turn;
    std::uint32_t stop = 0;
    std::optional<std::pair<float, float>> sink;

    // rn stone.rs Spike::step (line 126), the parts a sinking spike runs.
    void step() {
        float s = speed;
        if (turn && turn->first == age) {
            change = 0;
            s = turn->second;
        }
        speed = s + change;
        rise += speed;
        if (age == stop) speed = 0, change = 0;
        if (sink && age + 30 == life) speed = sink->first, change = sink->second;
        ++age;
    }
    // rn stone.rs Spike::faces (line 173): four faces, base corner, apex, base corner.
    void faces(std::vector<Vertex>& out) const {
        const auto& [across, side, up] = axes;
        auto point = [&](float x, float y, float z) {
            Vec3 p;
            for (int a = 0; a < 3; ++a) p[a] = base[a] + across[a] * x + side[a] * y + up[a] * (rise + z);
            return p;
        };
        const float s = half;
        const Vec3 apex = point(0, 0, height);
        const float sides[4][2][2] = {{{-s, -s}, {s, -s}}, {{-s, -s}, {-s, s}}, {{-s, s}, {s, s}}, {{s, s}, {s, -s}}};
        for (int face = 0; face < 4; ++face) {
            const float u = float(face) * 0.2f;
            const Vec3 a = point(sides[face][0][0], sides[face][0][1], 0);
            const Vec3 c = point(sides[face][1][0], sides[face][1][1], 0);
            out.push_back({a[0], a[1], a[2], u, 1});
            out.push_back({apex[0], apex[1], apex[2], u, 0});
            out.push_back({c[0], c[1], c[2], u + 0.2f, 1});
        }
    }
};

// rn stone.rs axes (line 83).
std::array<Vec3, 3> spike_axes(float yaw, float pitch) {
    const float sy = sind(yaw), cy = cosd(yaw), sp = sind(pitch), cp = cosd(pitch);
    return {Vec3{cy, 0, -sy}, Vec3{sp * sy, -cp, sp * cy}, Vec3{cp * sy, sp, cp * cy}};
}

// ---- Shared state shapes ----
struct Sheet { int id; Vec3 at; double start; };
struct Blasts { int id; std::uint32_t unit; Vec3 at; double start; };
struct StandLook { int per_frame; float alpha, scale; int action; std::array<float, 3> tint; };
struct Stand { std::uint32_t unit; Vec3 at; double start; int id = 0; StandLook tree{}; };
struct Ifrit { std::uint32_t born; Vec3 at; float scale; int action; };
struct Ring { std::uint32_t unit; Vec3 at; double start; std::vector<Ifrit> ifrits; int id = 0; };
// rn cells.rs RingLook IFRIT_RING / IMP_RING (lines 98-99).
struct RingLook { const char* sprite; float inner, outer, near_scale, far_scale, step; int action; std::uint32_t life; };
constexpr RingLook ifrit_ring{ifrit, 6, 12, 0.4f, 0.5f, 0.03f, 32, 2000};
constexpr RingLook imp_ring{imp, 4, 10, 1.5f, 2.0f, 0.05f, 0, 9999};
const RingLook& ring_look(int id) { return id == 929 ? imp_ring : ifrit_ring; } // rn cells.rs ring_look (line 101)

struct Slim { Vec3 at; double start; float spin; };
struct Ribbons { const RibbonLook* look; std::uint32_t unit; Vec3 at; double start; };
struct Dot { float heading, pitch, size; int colour; };
struct Termination { std::uint32_t unit; Vec3 at; double start; std::vector<Dot> dots; };

// rn fx/prims/wheels.rs Element / Wheel (lines 22-38).
struct Element { Vec3 at; float heading, spin; int alpha; };
struct Wheel {
    double start = 0;
    std::uint32_t done = 0;
    int age = -3;
    Vec3 home{}, aim{};
    float speed = 1.5f;
    bool gone = false;
    std::array<Element, 4> elements{};

    // rn wheels.rs Wheel::step (line 68).
    void step() {
        ++age;
        if (age <= 0) return;
        const int n = age;
        if (!gone) {
            auto& wheel = elements[0];
            wheel.spin = std::fmod(wheel.spin + 30.0f, 360.0f);
            if (n == 1) {
                wheel.heading = float(group_d::bearing(aim[0] - home[0], aim[2] - home[2]));
            } else if (n <= 10) {
                wheel.alpha = std::min(wheel.alpha + 6, 60);
                speed *= 1.02f;
            } else {
                wheel.alpha -= 3;
                speed *= 1.04f;
            }
            if (wheel.alpha < 0) {
                wheel.alpha = 0;
                gone = true;
            } else {
                wheel.at[0] += speed * cosd(wheel.heading);
                wheel.at[2] += speed * sind(wheel.heading);
            }
        }
        if (n % 3 == 0) {
            for (int k = 3; k >= 1; --k) {
                const Element before = elements[std::size_t(k - 1)];
                const float kept = elements[std::size_t(k)].heading;
                elements[std::size_t(k)] = before;
                elements[std::size_t(k)].alpha = int(std::floor(0.8f * float(before.alpha)));
                elements[std::size_t(k)].heading = kept;
            }
        }
    }
};
// A throw: the caster, where it last stood, the aim, the start, the wheels made and
// each wheel's draws (rn draws them in advance as each wheel is made; here all at start, same order).
struct Throw {
    std::uint32_t caster;
    Vec3 last, aim;
    double start;
    std::uint32_t made = 0;
    std::array<std::array<std::array<std::uint32_t, 2>, 4>, 5> draws{};
};

struct Launch { int id; Vec3 from, to; double start; std::uint32_t ticks = 0; };
struct Orb { Flight flight; std::array<float, 3> tint; float alpha; bool gone = false; };
struct Fist { Flight flight; Vec3 from, to; std::optional<float> ghost; bool green; bool gone = false; };

// rn fx/prims/boomerang.rs Shield (line 46).
enum class Phase { out, turn, back };
struct Copy { Vec3 at; float spin; };
struct Shield {
    double start;
    std::uint32_t unit;
    Vec3 home;
    std::uint32_t ticks = 0;
    Vec3 at;
    float climb, reach;
    int heading;
    Phase phase = Phase::out;
    float alpha = 255;
    float spin = 0;
    std::array<std::optional<Copy>, 3> copies{};

    // rn boomerang.rs Shield::step (line 103).
    void step(std::optional<std::array<float, 2>> caster) {
        ++ticks;
        if (ticks % 3 == 0) copies = {Copy{at, spin}, copies[0], copies[1]};
        switch (phase) {
        case Phase::out: at[1] += climb; break;
        case Phase::turn: {
            std::optional<int> toward;
            if (caster) toward = group_d::heading((*caster)[0] - at[0], (*caster)[1] - at[2]);
            if (toward && heading >= *toward - 4 && heading <= *toward + 4) phase = Phase::back;
            else heading = (heading + 5) % 360;
            break;
        }
        case Phase::back:
            alpha = std::max(alpha - 12.0f, 0.0f);
            at[1] -= climb;
            break;
        }
        const double rad = double(heading) * std::numbers::pi / 180;
        at[0] += 2.0f * float(std::cos(rad));
        at[2] += 2.0f * float(std::sin(rad));
        if (phase == Phase::out && 2.0f * float(ticks) > reach) phase = Phase::turn;
        spin += -15.0f;
    }
    // rn boomerang.rs copy_alphas (line 133).
    [[nodiscard]] std::array<float, 3> copy_alphas() const {
        const float first = std::max(alpha - 150.0f, 0.0f);
        const float second = std::max(first - 25.0f, 0.0f);
        return {first, second, std::max(second - 25.0f, 0.0f)};
    }
};

// rn fx/prims/elemental.rs Band (line 33).
struct Band {
    float speed, size, heading, radius, height;
    int pick;
    std::uint32_t age = 0;
    int alpha = 0;
    // rn elemental.rs Band::step (line 58).
    void step() {
        ++age;
        if (age < 10) alpha = std::min(alpha + 25, 255);
        if (height <= 0) alpha -= 15;
        else height -= speed;
    }
    [[nodiscard]] bool gone() const { return alpha < 0; }
};
struct RainPrim { Vec3 at; double start; std::uint32_t last, done = 0; std::vector<Band> bands; };
struct Rain { std::uint32_t unit; double start; Vec3 feet; std::uint32_t made = 0; std::vector<Band> bands; };

struct SpearFlash { Vec3 from, to; double start; };

constexpr double tick = tick_ms;

class Group final : public Prim {
public:
    bool handles(int id) const override {
        return (id >= 172 && id <= 179) || id == fire_wave_fx || id == water_screw_fx || id == poison_buster_fx ||
               id == vacuum_extreme || id == wall_of_thorns || id == warmer || (id >= demonic_fire && id <= demonic_fire_3) || id == slim_pitcher ||
               id == ganbantein_fx || id == phantom_ribbons || id == fighter_rises || id == cart_termination ||
               id == kamaitachi || id == release || id == boost_knuckle || id == typhoon_missile || id == axe_throw ||
               id == ground_drive || id == stone_rain || id == spear_flash;
    }

    void start(const Start& s, const Rand& rand) override {
        const int id = s.id;
        if (id >= 172 && id <= 179) {
            sheets_.push_back({id, s.at, s.now_ms}); // rn cells.rs sheet (line 280)
        } else if (id == fire_wave_fx || id == water_screw_fx || id == poison_buster_fx) {
            blasts_.push_back({id, s.unit, s.at, s.now_ms}); // rn cells.rs poison_buster / fire_wave / water_screw (line 285-297)
        } else if (id == vacuum_extreme) {
            // rn cells.rs stand (line 231): 1 up; looks_of (line 226) draws nothing for 921.
            stands_.push_back({s.unit, {s.at[0], s.at[1] + 1, s.at[2]}, s.now_ms});
        } else if (id == wall_of_thorns) {
            // fx-rest: rn cells.rs stand (line 231) with looks_of (line 218): ticks a frame
            // 8 + R(3), alpha 70 + R(71), scale 0.4 + 0.04 R(11), action R(8), #55FF55.
            Stand st{s.unit, {s.at[0], s.at[1] + 1, s.at[2]}, s.now_ms, id, {}};
            st.tree.per_frame = 8 + int(rand(3));
            st.tree.alpha = float(70 + rand(71));
            st.tree.scale = 0.4f + 0.04f * float(rand(11));
            st.tree.action = int(rand(8));
            st.tree.tint = rgb(0x55, 0xFF, 0x55);
            stands_.push_back(st);
        } else if ((id >= demonic_fire && id <= demonic_fire_3) || id == warmer) {
            // rn cells.rs ring (line 237) and the Ifrits' draws of advance (line 326), all made here.
            Ring ring{s.unit, s.at, s.now_ms, {}, id};
            make_ifrits(ring, rand);
            rings_.push_back(std::move(ring));
        } else if (id == slim_pitcher) {
            slims_.push_back({s.at, s.now_ms, float(rand(360))}); // rn ground.rs slim (line 314)
        } else if (id == ganbantein_fx) {
            ribbons_.push_back({&ganbantein_look, 0, s.at, s.now_ms}); // rn walls.rs ganbantein (line 659)
        } else if (id == phantom_ribbons) {
            ribbons_.push_back({&phantom_look, s.unit, s.at, s.now_ms}); // rn walls.rs phantom_menace (line 586)
        } else if (id == fighter_rises) {
            ribbons_.push_back({&fighter_look, s.unit, s.at, s.now_ms}); // rn walls.rs fighter_rises (line 654)
        } else if (id == cart_termination) {
            // rn spray.rs termination (line 117): per element its size, three (heading, pitch), the colour.
            Termination t{s.unit, s.at, s.now_ms, {}};
            for (int e = 0; e < 16; ++e) {
                const float size = float(rand(6)) * 0.1f + 2.5f;
                std::array<std::array<float, 2>, 3> angles{};
                for (auto& a : angles) {
                    a[0] = float(rand(360));
                    a[1] = float(rand(180));
                }
                const int colour = int(rand(3));
                for (const auto& a : angles) t.dots.push_back({a[0], a[1], size, colour});
            }
            terminations_.push_back(std::move(t));
        } else if (id == ground_drive) {
            heavens_drive(s.at, s.now_ms, 125, rand); // rn stone.rs GROUND_DRIVE_TICKS (line 18)
        } else if (id == stone_rain) {
            // rn elemental.rs stone_rain (line 98); the 40 bands' draws (Band::new line 47) all made here, same order.
            Rain rain{s.unit, s.now_ms, s.at};
            for (int b = 0; b < 40; ++b) {
                Band band{};
                band.speed = 2.5f + 0.01f * float(rand(51));
                band.size = 7.0f + 0.1f * float(rand(31));
                band.heading = float(rand(360));
                band.radius = float(rand(33));
                band.height = 80.0f - float(rand(21));
                band.pick = int(rand(3));
                rain.bands.push_back(band);
            }
            rains_.push_back(std::move(rain));
        } else if (s.target) {
            const Vec3 from = s.at, to = *s.target;
            if (id == kamaitachi) {
                // rn wheels.rs throw (line 111); per wheel per element R(5) then R(360) (Wheel::new line 57).
                Throw t{s.unit, from, to, s.now_ms};
                for (auto& wheel : t.draws)
                    for (auto& element : wheel) element = {rand(5), rand(360)};
                throws_.push_back(t);
            } else if (id == release || id == boost_knuckle || id == typhoon_missile) {
                launches_.push_back({id, from, to, s.now_ms}); // rn balls.rs release / boost_knuckle / typhoon_missile (lines 200-215)
            } else if (id == axe_throw) {
                // rn boomerang.rs Shield::new (line 79) via throw_axe (line 163); dim (ecl_fild01) not known here: false.
                const float reach = std::hypot(to[0] - from[0], to[2] - from[2]);
                Shield sh{s.now_ms, s.unit, from};
                sh.at = {from[0], from[1] + 8.0f, from[2]};
                sh.reach = reach;
                sh.climb = reach > 0 ? 2.0f * (to[1] - from[1]) / reach : 0.0f;
                sh.heading = group_d::heading(to[0] - from[0], to[2] - from[2]);
                shields_.push_back(sh);
            } else if (id == spear_flash) {
                spears_.push_back({from, to, s.now_ms}); // rn monk.rs hundred_spear (line 282)
            }
        }
    }

    void advance(double now, const PositionOf& position_of) override {
        auto lost = [&](std::uint32_t unit) { return unit != 0 && !position_of(unit); };
        // rn cells.rs advance (line 311).
        std::erase_if(sheets_, [&](const Sheet& s) { return passes(s.start, now) > 100; });
        std::erase_if(blasts_, [&](const Blasts& b) {
            return passes(b.start, now) > group_d::blast_ticks(b.id) + 3 || lost(b.unit);
        });
        // A stand or ring with a unit runs copies while the unit stands (rn keeps it until its skill unit
        // goes, line 313); one with none plays one copy.
        for (auto& st : stands_)
            if (st.unit != 0)
                while (passes(st.start, now) > 999) st.start += tick * 999;
        std::erase_if(stands_, [&](const Stand& st) { return passes(st.start, now) > 999 || lost(st.unit); });
        for (auto& ring : rings_)
            if (ring.unit != 0)
                while (passes(ring.start, now) > ring_look(ring.id).life - 1) ring.start += tick * (ring_look(ring.id).life - 1);
        std::erase_if(rings_, [&](const Ring& r) { return passes(r.start, now) > ring_look(r.id).life - 1 || lost(r.unit); });
        // rn ground.rs advance (line 324).
        std::erase_if(slims_, [&](const Slim& s) { return passes(s.start, now) > 250; });
        // rn walls.rs advance (line 715) ribbons.
        std::erase_if(ribbons_, [&](const Ribbons& r) { return passes(r.start, now) > r.look->ticks || lost(r.unit); });
        // rn spray.rs advance (line 145).
        std::erase_if(terminations_, [&](const Termination& t) { return passes(t.start, now) > 30 + 63 + 1 || lost(t.unit); });
        advance_wheels(now, position_of);
        advance_balls(now);
        // rn boomerang.rs advance (line 170).
        for (auto& sh : shields_) {
            std::optional<std::array<float, 2>> caster;
            if (sh.unit == 0) caster = std::array<float, 2>{sh.home[0], sh.home[2]};
            else if (auto p = position_of(sh.unit)) caster = std::array<float, 2>{(*p)[0], (*p)[2]};
            while (sh.ticks < std::min(passes(sh.start, now), 499u)) sh.step(caster);
        }
        std::erase_if(shields_, [&](const Shield& sh) { return passes(sh.start, now) > 499; });
        // rn stone.rs advance (line 431).
        for (auto& sp : spikes_)
            while (sp.age < std::min(passes(sp.born, now), sp.ends)) sp.step();
        std::erase_if(spikes_, [&](const Spike& sp) { return passes(sp.born, now) > sp.ends; });
        advance_rain(now, position_of);
        // rn monk.rs advance (line 314).
        std::erase_if(spears_, [&](const SpearFlash& f) { return passes(f.start, now) > 99; });
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        const double now = frame.now_ms;
        // rn cells.rs meshes (line 402): the element change sheets.
        for (const auto& sheet : sheets_) {
            const auto n = passes(sheet.start, now);
            if (n == 0 || n >= 100) continue;
            const float lean_sin = sind(89), lean_cos = cosd(89);
            auto corner = [&](std::uint32_t s, bool top, float u, float v) -> Vertex {
                const float sin = sind(18.0f * float(s)), cos = cosd(18.0f * float(s));
                float reach = 4, up = 0;
                if (top) {
                    const float rise = group_d::sheet_profile(s, n);
                    reach = 4 + rise * lean_cos;
                    up = rise * lean_sin;
                }
                return {sheet.at[0] + reach * cos, sheet.at[1] + up, sheet.at[2] + reach * sin, u, v};
            };
            Mesh mesh{sheet_texture(sheet.id), {}, {1, 1, 1, 80.0f / 255}, false};
            for (std::uint32_t j = 0; j < 20; ++j) {
                const float u0 = float(j) / 21, u1 = float(j + 1) / 21;
                const auto a = corner(j, false, u0, 1), b = corner(j + 1, false, u1, 1), c = corner(j + 1, true, u1, 0),
                           d = corner(j, true, u0, 0);
                mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
            }
            out.push_back(std::move(mesh));
        }
        // rn ground.rs Slim::walls (line 242): the red flash, drawn twice.
        for (const auto& slim : slims_) {
            const auto p = passes(slim.start, now);
            if (p == 0) continue;
            const auto [half, alpha] = group_d::flash_size(p - 1);
            if (alpha <= 0) continue;
            const float y = slim.at[1] + 5;
            const Vertex a{slim.at[0] + half, y, slim.at[2], 0, 1}, b{slim.at[0], y, slim.at[2] + half, 1, 1},
                c{slim.at[0] - half, y, slim.at[2], 1, 0}, d{slim.at[0], y, slim.at[2] - half, 0, 0};
            Mesh mesh{flash_texture, {a, b, c, a, c, d, a, b, c, a, c, d}, {1, 0, 0, alpha / 255}, true};
            out.push_back(std::move(mesh));
        }
        // rn walls.rs meshes ribbons (line 811) and ribbon (line 401).
        for (const auto& r : ribbons_) {
            Vec3 feet = r.at;
            if (r.unit != 0) {
                if (!frame.position_of) continue;
                const auto p = (*frame.position_of)(r.unit);
                if (!p) continue;
                feet = *p;
            }
            const auto ps = passes(r.start, now);
            if (ps == 0 || ps - 1 >= r.look->ticks) continue;
            const auto t = ps; // ribbon(look, feet, k, p + 1)
            const auto& look = *r.look;
            for (int k = 0; k < 4; ++k) {
                const auto [radius, lean, turn] = ribbon_shape(look, k, t);
                std::vector<std::array<Vec3, 2>> points;
                for (std::uint32_t s = 0; s <= 20; ++s)
                    points.push_back(ring_point(feet, turn + 18.0f * float(s), radius, ribbon_top(look, k, s, t), lean));
                Mesh mesh{look.texture, {}, {look.rgb[0], look.rgb[1], look.rgb[2], whole_alpha(ribbon_alpha(look, t))},
                          look.additive};
                ring_quads(points, mesh.corners);
                out.push_back(std::move(mesh));
            }
        }
        // rn wheels.rs meshes (line 137): green squares upright in each element's plane of travel, added on.
        // One mesh per element: each has its own alpha.
        for (const auto& wheel : wheels_) {
            for (const auto& e : wheel.elements) {
                if (e.alpha <= 0) continue;
                const float sin = sind(e.heading), cos = cosd(e.heading);
                auto corner = [&](int j, float u, float v) -> Vertex {
                    const float a = e.spin + 90.0f + 90.0f * float(j);
                    const float as = sind(a), ac = cosd(a);
                    return {e.at[0] + cos * 20.0f * ac, e.at[1] + 20.0f * as, e.at[2] + sin * 20.0f * ac, u, v};
                };
                const auto p0 = corner(0, 0, 1), p1 = corner(1, 1, 1), p2 = corner(2, 1, 0), p3 = corner(3, 0, 0);
                const auto tint = rgb(80, 255, 80);
                out.push_back(Mesh{blade, {p0, p1, p2, p0, p2, p3}, {tint[0], tint[1], tint[2], float(e.alpha) / 255}, true});
            }
        }
        // rn stone.rs meshes (line 444): Ground Drive's stone spikes, opaque (a sinking spike never fades, line 176).
        Mesh stone{stone_texture, {}, {1, 1, 1, 1}, false};
        for (const auto& sp : spikes_)
            if (sp.age > 0) sp.faces(stone.corners);
        if (!stone.corners.empty()) out.push_back(std::move(stone));
    }

    void squares(const Frame& frame, std::vector<Square>& out) const override {
        const double now = frame.now_ms;
        // rn ground.rs Slim::potions (line 256), drawn by rn effects.rs (line 7318): padded square,
        // half 8 x 7 px, mirrored, #FF8787 at the potion's alpha, blended.
        for (const auto& slim : slims_) {
            const auto p = passes(slim.start, now);
            if (p == 0) continue;
            const std::uint32_t n = p; // t + 1
            auto push = [&](std::uint32_t at_n, float alpha) {
                Square sq;
                sq.texture = red_potion;
                sq.at = {slim.at[0], slim.at[1] + group_d::potion_height(at_n), slim.at[2]};
                sq.color = {1, 135.0f / 255, 135.0f / 255, whole_alpha(alpha)};
                sq.corners = group_d::eye_corners(group_d::padded_square(group_d::potion_spin(slim.spin, n), 8 * pixels_per_unit, true));
                out.push_back(std::move(sq));
            };
            if (n >= 1 && n <= 71) push(n, group_d::potion_alpha(n));
            for (std::uint32_t k = 1; k <= 3; ++k) {
                if (n < k + 1) continue;
                const std::uint32_t earlier = n - k;
                const float alpha = std::max(group_d::potion_alpha(earlier) - float(75 + 25 * k), 0.0f);
                if (alpha > 0 && n <= 71 + k) push(earlier, alpha);
            }
        }
        // rn spray.rs dots (line 150), drawn by rn effects.rs (spray.dots): soft squares, added on.
        for (const auto& t : terminations_) {
            Vec3 feet = t.at;
            if (t.unit != 0) {
                if (!frame.position_of) continue;
                const auto p = (*frame.position_of)(t.unit);
                if (!p) continue;
                feet = *p;
            }
            const auto ps = passes(t.start, now);
            if (ps == 0 || ps - 1 < 29) continue;
            const std::uint32_t n = ps - 1 - 29;
            if (n < 1 || n > 63) continue;
            const float distance = group_d::dot_distance(n), alpha = group_d::dot_alpha(n);
            static constexpr std::array<std::array<float, 3>, 3> tints{{{1, 200.0f / 255, 200.0f / 255},
                                                                        {1, 160.0f / 255, 160.0f / 255},
                                                                        {1, 120.0f / 255, 120.0f / 255}}};
            for (const auto& dot : t.dots) {
                const float up = distance * sind(dot.pitch);
                if (up <= 0.5f * dot.size || alpha <= 0) continue;
                const float flat = distance * cosd(dot.pitch);
                Square sq;
                sq.texture = dot_texture;
                sq.at = {feet[0] + flat * sind(dot.heading), feet[1] + up, feet[2] + flat * cosd(dot.heading)};
                const float h = std::numbers::sqrt2_v<float> / 2 * dot.size * pixels_per_unit;
                sq.corners = group_d::eye_corners({{{-h, h}, {h, h}, {h, -h}, {-h, -h}}});
                const auto& c = tints[std::size_t(dot.colour)];
                sq.color = {c[0], c[1], c[2], alpha / 255};
                sq.additive = true;
                out.push_back(std::move(sq));
            }
        }
        // rn boomerang.rs quads (line 182): the axe and its three copies, white, blended.
        for (const auto& sh : shields_) {
            if (sh.ticks == 0) continue;
            auto push = [&](Vec3 at, float spin, float alpha) {
                if (alpha <= 0) return;
                Px px{};
                const float angles[4] = {225, 315, 45, 135};
                for (int i = 0; i < 4; ++i)
                    px[std::size_t(i)] = {7.0f * pixels_per_unit * cosd(angles[i] + spin), 7.0f * pixels_per_unit * sind(angles[i] + spin)};
                Square sq;
                sq.texture = axe_texture;
                sq.at = at;
                sq.corners = group_d::eye_corners(px);
                sq.color = {1, 1, 1, alpha / 255};
                out.push_back(std::move(sq));
            };
            push(sh.at, sh.spin, sh.alpha);
            const auto alphas = sh.copy_alphas();
            for (int i = 0; i < 3; ++i)
                if (sh.copies[std::size_t(i)]) push(sh.copies[std::size_t(i)]->at, sh.copies[std::size_t(i)]->spin, alphas[std::size_t(i)]);
        }
        // rn elemental.rs draws (line 135): per stone the stone in its colour and its red glow 1.1 times as big,
        // added on. (rn draws them over everything; the STR rise it adds is taken off again, so none here.)
        static constexpr std::array<std::array<float, 3>, 3> stone_tints{{{1, 1, 1}, {1, 160.0f / 255, 160.0f / 255}, {1, 90.0f / 255, 90.0f / 255}}};
        for (const auto& prim : rain_prims_) {
            for (const auto& band : prim.bands) {
                if (band.age == 0 || band.alpha <= 0) continue;
                const Vec3 at{prim.at[0] + band.radius * cosd(band.heading), prim.at[1] + band.height,
                              prim.at[2] + band.radius * sind(band.heading)};
                const float alpha = float(band.alpha) / 255;
                for (int g = 0; g < 2; ++g) {
                    const float scale = g == 0 ? 1.0f : 1.1f;
                    const auto c = g == 0 ? stone_tints[std::size_t(band.pick)] : std::array<float, 3>{1, 1.0f / 255, 1.0f / 255};
                    const float half = band.size * scale * pixels_per_unit;
                    Px px{};
                    const float angles[4] = {315, 225, 135, 45};
                    for (int i = 0; i < 4; ++i) px[std::size_t(i)] = {half * cosd(angles[i]), -half * sind(angles[i])};
                    Square sq;
                    sq.texture = stone_part;
                    sq.at = at;
                    sq.corners = group_d::eye_corners(px);
                    sq.color = {c[0], c[1], c[2], alpha};
                    sq.additive = true;
                    sq.on_top = true; // fx-rest: effects.rs line 7150
                    out.push_back(std::move(sq));
                }
            }
        }
    }

    void sprites(const Frame& frame, std::vector<SpriteDraw>& out) const override {
        const double now = frame.now_ms;
        // rn cells.rs blasts (line 444), drawn by rn effects.rs (line 7189): action 0, frame a / 4 + 1,
        // each layer added on at 0.85 of its ACT alpha, Poison Buster's in #3737FF.
        for (const auto& b : blasts_) {
            Vec3 feet = b.at;
            if (b.unit != 0) {
                if (!frame.position_of) continue;
                const auto p = (*frame.position_of)(b.unit);
                if (!p) continue;
                feet = *p;
            }
            const auto ps = passes(b.start, now);
            if (ps == 0) continue;
            const std::uint32_t t = ps - 1, ticks = group_d::blast_ticks(b.id);
            for (std::uint32_t prim = 0; prim < 2; ++prim) {
                if (t < prim || t - prim >= ticks) continue;
                const std::uint32_t a = t - prim;
                const float distance = 5.0f + 0.3f * float(a + 1);
                for (std::uint32_t band = 0; band < 4; ++band) {
                    const float angle = 45.0f * float(4 * prim + band);
                    SpriteDraw d;
                    d.sprite = b.id == water_screw_fx ? water_blast : blast;
                    d.action = 0;
                    d.frame = int(a / 4 + 1);
                    d.at = {feet[0] + distance * cosd(angle), feet[1] + 5, feet[2] + distance * sind(angle)};
                    // fx-rest: Poison Buster's #3737FF takes the layers' place (plain).
                    const bool poison = b.id == poison_buster_fx;
                    d.plain = poison;
                    d.color = poison ? std::array<float, 4>{55.0f / 255, 55.0f / 255, 1, 0.85f} : std::array<float, 4>{1, 1, 1, 0.85f};
                    d.additive = true;
                    // fx-rest: rn effects.rs (line 7196) and cells.rs blast_alphas (line 169): the
                    // halo 4 pixels bigger on every side at 0.5, in #3737FF or the layer's red with
                    // 55 green and blue (here the layer's colour times (1, 55/255, 55/255): inference,
                    // the same while the layer is white).
                    SpriteDraw halo = d;
                    halo.grow = 4;
                    halo.color = poison ? std::array<float, 4>{55.0f / 255, 55.0f / 255, 1, 0.5f}
                                        : std::array<float, 4>{1, 55.0f / 255, 55.0f / 255, 0.5f};
                    out.push_back(std::move(d));
                    out.push_back(std::move(halo));
                }
            }
        }
        // rn cells.rs stands (line 344), drawn by rn effects.rs (line 7178): Vacuum Extreme's two whirlwinds,
        // looks_of (line 226): (3 ticks a frame, action 0) and (2, action 4), alpha 205, scale 2.5, #9B9B9B,
        // added on, frame = steps (rn wraps it by the action's frame count: steps % frames).
        for (const auto& st : stands_) {
            const auto ps = passes(st.start, now);
            if (ps == 0 || ps - 1 >= 999) continue;
            const std::uint32_t a = ps - 1;
            if (st.id == wall_of_thorns) {
                // fx-rest: the tree in the prim's colour and alpha, added on (rn effects.rs line 7178).
                SpriteDraw d;
                d.sprite = ancient_tree;
                d.action = st.tree.action;
                d.frame = int(a / std::uint32_t(st.tree.per_frame) + 1);
                d.at = st.at;
                d.scale = st.tree.scale;
                d.color = {st.tree.tint[0], st.tree.tint[1], st.tree.tint[2], st.tree.alpha / 255};
                d.additive = true;
                d.plain = true;
                out.push_back(std::move(d));
                continue;
            }
            const std::array<std::pair<std::uint32_t, int>, 2> looks{{{3, 0}, {2, 4}}};
            for (const auto& [per_frame, action] : looks) {
                SpriteDraw d;
                d.sprite = breeze;
                d.action = action;
                d.frame = int(a / per_frame + 1);
                d.at = st.at;
                d.scale = 2.5f;
                const auto grey = rgb(0x9B, 0x9B, 0x9B);
                d.color = {grey[0], grey[1], grey[2], 205.0f / 255};
                d.additive = true;
                d.plain = true; // fx-rest: effects.rs line 7178, the prim's colour on every layer
                out.push_back(std::move(d));
            }
        }
        // rn cells.rs ifrits (line 357), drawn by rn effects.rs (line 7161) as the crowds' sprites: blended,
        // frame = (n - 1) / 4 (wrapped by the action's frame count), alpha planted_alpha.
        for (const auto& ring : rings_) {
            const auto ps = passes(ring.start, now);
            const auto& look = ring_look(ring.id);
            if (ps == 0 || ps - 1 >= look.life - 1) continue;
            const std::uint32_t e = ps - 1;
            for (const auto& f : ring.ifrits) {
                if (f.born > e) continue;
                const std::uint32_t n = e + 1 - f.born;
                const float alpha = group_d::planted_alpha(n, look.life - f.born);
                if (alpha <= 0) continue;
                SpriteDraw d;
                d.sprite = look.sprite;
                d.action = f.action;
                d.frame = int((n - 1) / 4);
                d.at = f.at;
                d.scale = f.scale;
                d.color = {1, 1, 1, alpha / 255};
                // fx-rest: rn effects.rs (line 7161): a glowing outline a pixel bigger
                // on every side, the same tint, added on.
                SpriteDraw outline = d;
                outline.grow = 1;
                outline.additive = true;
                out.push_back(std::move(d));
                out.push_back(std::move(outline));
            }
        }
        const int longitude = int(std::floor(frame.yaw));
        // rn balls.rs quads (line 384) Release's spheres: the fire ball's action 0, frame = ticks (rn wraps it by
        // the frame count), in their colours, blended, each turned by fire_ball_turn (line 74; fx-rest).
        for (const auto& orb : orbs_) {
            if (orb.flight.ticks == 0) continue;
            SpriteDraw d;
            d.sprite = fire_ball_sprite;
            d.frame = int(orb.flight.ticks);
            d.at = orb.flight.at();
            d.color = {orb.tint[0], orb.tint[1], orb.tint[2], orb.alpha / 255};
            d.angle = group_d::fire_ball_turn(orb.flight.bearing, frame.yaw);
            out.push_back(std::move(d));
        }
        // rn balls.rs fist_draws (line 235), drawn by rn effects.rs (line 7210): frame ticks % 4, the lead fist
        // as the sprite colours it, ghosts white (#69FF69 for Typhoon Missile), Typhoon Missile all added on.
        for (const auto& fist : fists_) {
            if (fist.flight.ticks == 0 || fist.ghost == 0.0f) continue;
            // rn balls.rs punch (line 222); the camera's turn is taken now (rn takes it at the launch).
            const int toward = int(std::trunc(std::atan2(fist.from[2] - fist.to[2], fist.from[0] - fist.to[0]) / deg));
            SpriteDraw d;
            d.sprite = fist_sprite;
            d.action = group_d::fist_action(longitude + toward);
            d.frame = int(fist.flight.ticks % 4);
            d.at = fist.flight.at();
            const float alpha = fist.ghost ? *fist.ghost / 255 : 1.0f;
            d.color = fist.green && fist.ghost ? std::array<float, 4>{105.0f / 255, 1, 105.0f / 255, alpha}
                                               : std::array<float, 4>{1, 1, 1, alpha};
            d.additive = fist.green;
            out.push_back(std::move(d));
        }
        // rn monk.rs claws (line 380) for Hundred Spear: frame 1 + t / 6, at the target's feet, white, blended;
        // over everything (effects.rs line 7222; fx-rest).
        for (const auto& f : spears_) {
            const auto ps = passes(f.start, now);
            if (ps == 0 || ps - 1 >= 99) continue;
            const int toward = int(std::trunc(std::atan2(f.from[2] - f.to[2], f.from[0] - f.to[0]) / deg));
            SpriteDraw d;
            d.sprite = spears_sprite;
            d.action = group_d::claw_action(std::uint32_t(((longitude + toward) % 360 + 360) % 360));
            d.frame = int(1 + (ps - 1) / 6);
            d.at = f.to;
            d.on_top = true;
            out.push_back(std::move(d));
        }
    }

    bool idle() const override {
        return sheets_.empty() && blasts_.empty() && stands_.empty() && rings_.empty() && slims_.empty() &&
               ribbons_.empty() && terminations_.empty() && throws_.empty() && wheels_.empty() && launches_.empty() &&
               orbs_.empty() && fists_.empty() && shields_.empty() && spikes_.empty() && rains_.empty() &&
               rain_prims_.empty() && spears_.empty();
    }

    void clear() override {
        sheets_.clear(), blasts_.clear(), stands_.clear(), rings_.clear(), slims_.clear(), ribbons_.clear();
        terminations_.clear(), throws_.clear(), wheels_.clear(), launches_.clear(), orbs_.clear(), fists_.clear();
        shields_.clear(), spikes_.clear(), rains_.clear(), rain_prims_.clear(), spears_.clear();
    }

private:
    // rn cells.rs advance (line 326) with IFRIT_RING (line 98): scale R(11), R(3) unused, action R(8);
    // distance 6 on even e, 12 on odd, at 18e degrees; the height is the cell's (rn asks the ground there).
    static void make_ifrits(Ring& ring, const Rand& rand) {
        const auto& look = ring_look(ring.id);
        for (std::uint32_t e = 0; e < 20; ++e) {
            const float scale = (e % 2 == 0 ? look.near_scale : look.far_scale) + look.step * float(rand(11));
            (void)rand(3);
            const int action = look.action + int(rand(8));
            const float distance = e % 2 == 0 ? look.inner : look.outer;
            const float a = 18.0f * float(e);
            ring.ifrits.push_back({e, {ring.at[0] + distance * sind(a), ring.at[1], ring.at[2] + distance * cosd(a)}, scale, action});
        }
    }

    // rn stone.rs heavens_drive (line 269).
    void heavens_drive(Vec3 at, double now, std::uint32_t ticks, const Rand& rand) {
        for (float x : {-10.0f, -5.0f, 0.0f, 5.0f, 10.0f}) {
            for (float z : {-10.0f, -5.0f, 0.0f, 5.0f, 10.0f}) {
                const float half = 3.0f + float(rand(50)) / 100;
                const float height = 9.0f + (float(rand(60)) + 1) / 10;
                const std::uint32_t life = ticks - 10 + rand(30);
                const float yaw = float(rand(360));
                const float pitch = 80.0f + float(rand(20));
                // rn stone.rs Spike::new (line 97): base 10 under, ends min(life, ticks - 1).
                Spike sp;
                sp.born = now;
                sp.life = life;
                sp.ends = std::min(life, ticks - 1);
                sp.base = {at[0] + x, at[1] - 10, at[2] + z};
                sp.axes = spike_axes(yaw, pitch);
                sp.half = half;
                sp.height = height;
                sp.speed = 1;
                sp.change = 0.01f;
                sp.turn = std::pair<std::uint32_t, float>{11, -1.2f};
                sp.stop = 14;
                sp.sink = std::pair<float, float>{-1.0f, -0.01f};
                spikes_.push_back(sp);
            }
        }
    }

    // rn wheels.rs advance (line 117).
    void advance_wheels(double now, const PositionOf& position_of) {
        static constexpr std::array<std::array<float, 2>, 5> offsets{{{0, 0}, {5, 0}, {-5, 0}, {0, 5}, {0, -5}}};
        for (auto& t : throws_) {
            if (t.caster != 0)
                if (auto p = position_of(t.caster)) t.last = *p;
            while (t.made < 5 && passes(t.start, now) > t.made) {
                // rn wheels.rs Wheel::new (line 57).
                Wheel w;
                w.start = t.start + tick * t.made;
                w.home = t.last;
                w.aim = t.aim;
                const auto& off = offsets[t.made];
                for (std::size_t k = 0; k < 4; ++k) {
                    const auto& dr = t.draws[t.made][k];
                    const float height = 10.0f - float(dr[0]);
                    w.elements[k] = {{t.last[0] + off[0], t.last[1] + height, t.last[2] + off[1]}, float(dr[1]), float(k), 0};
                }
                wheels_.push_back(w);
                ++t.made;
            }
        }
        std::erase_if(throws_, [](const Throw& t) { return t.made >= 5; });
        for (auto& w : wheels_)
            while (w.done < std::min(passes(w.start, now), 200u)) {
                ++w.done;
                w.step();
            }
        std::erase_if(wheels_, [&](const Wheel& w) { return passes(w.start, now) > 200; });
    }

    // rn balls.rs advance (line 233): Release's orbs and the fists.
    void advance_balls(double now) {
        static constexpr std::array<std::uint32_t, 3> release_starts{0, 6, 12};
        static constexpr std::array<float, 3> release_offsets{0, -5, 5};
        static constexpr std::array<std::array<float, 3>, 3> release_tints{
            {{155.0f / 255, 155.0f / 255, 1}, {155.0f / 255, 1, 155.0f / 255}, {1, 155.0f / 255, 155.0f / 255}}};
        static constexpr std::array<std::uint32_t, 4> fist_ticks{0, 2, 4, 6};
        static constexpr std::array<std::optional<float>, 4> fist_ghosts{std::nullopt, 60.0f, 40.0f, 20.0f};
        static constexpr std::array<std::optional<float>, 4> typhoon_ghosts{std::nullopt, 120.0f, 40.0f, 0.0f};
        for (auto& l : launches_) {
            const auto due = passes(l.start, now);
            for (std::uint32_t age = l.ticks; age < due; ++age) {
                const double born = l.start + tick * age;
                if (l.id == release) {
                    for (std::size_t g = 0; g < 3; ++g) {
                        if (age < release_starts[g] || age >= release_starts[g] + 4) continue;
                        const auto flight = Flight::offset(born, l.from, fire_ball_rise, l.to, fire_ball_life, release_offsets[g]);
                        orbs_.push_back({flight, release_tints[g], 40.0f * float(5 + release_starts[g] - age)});
                    }
                } else {
                    for (std::size_t i = 0; i < 4; ++i) {
                        if (fist_ticks[i] != age) continue;
                        const bool green = l.id == typhoon_missile;
                        const auto flight = Flight::skewed(born, l.from, fire_ball_rise, l.to, fire_ball_life);
                        fists_.push_back({flight, l.from, l.to, green ? typhoon_ghosts[i] : fist_ghosts[i], green});
                    }
                }
            }
            l.ticks = std::max(l.ticks, due);
        }
        std::erase_if(launches_, [](const Launch& l) { return l.ticks > (l.id == release ? 15u : 6u); });
        for (auto& f : fists_)
            while (!f.gone && f.flight.ticks < std::min(passes(f.flight.born, now), fire_ball_life)) {
                f.flight.go();
                f.gone = f.flight.near_aim();
            }
        std::erase_if(fists_, [&](const Fist& f) { return f.gone || passes(f.flight.born, now) > fire_ball_life; });
        for (auto& o : orbs_)
            while (!o.gone && o.flight.ticks < std::min(passes(o.flight.born, now), fire_ball_life)) {
                o.flight.go();
                o.gone = o.flight.near_aim();
            }
        std::erase_if(orbs_, [&](const Orb& o) { return o.gone || passes(o.flight.born, now) > fire_ball_life; });
    }

    // rn elemental.rs advance (line 104): a prim of four bands every 10 ticks, at the target's feet then.
    void advance_rain(double now, const PositionOf& position_of) {
        for (auto& rain : rains_) {
            if (rain.unit != 0)
                if (auto p = position_of(rain.unit)) rain.feet = *p;
            while (rain.made < 10 && passes(rain.start, now) > rain.made * 10) {
                const std::uint32_t born = rain.made * 10;
                RainPrim prim{rain.feet, rain.start + tick * born, 100 - 1 - born};
                prim.bands.assign(rain.bands.begin() + std::ptrdiff_t(4 * rain.made), rain.bands.begin() + std::ptrdiff_t(4 * rain.made + 4));
                rain_prims_.push_back(std::move(prim));
                ++rain.made;
            }
        }
        auto run = [&](double start) { const auto p = passes(start, now); return p == 0 ? 0u : p - 1; };
        std::erase_if(rain_prims_, [&](const RainPrim& p) { return run(p.start) > p.last; });
        for (auto& prim : rain_prims_)
            while (prim.done < run(prim.start)) {
                ++prim.done;
                for (auto& band : prim.bands)
                    if (!band.gone()) band.step();
            }
        std::erase_if(rains_, [](const Rain& r) { return r.made >= 10; });
    }

    std::vector<Sheet> sheets_;
    std::vector<Blasts> blasts_;
    std::vector<Stand> stands_;
    std::vector<Ring> rings_;
    std::vector<Slim> slims_;
    std::vector<Ribbons> ribbons_;
    std::vector<Termination> terminations_;
    std::vector<Throw> throws_;
    std::vector<Wheel> wheels_;
    std::vector<Launch> launches_;
    std::vector<Orb> orbs_;
    std::vector<Fist> fists_;
    std::vector<Shield> shields_;
    std::vector<Spike> spikes_;
    std::vector<Rain> rains_;
    std::vector<RainPrim> rain_prims_;
    std::vector<SpearFlash> spears_;
};
} // namespace

namespace group_d {
float sheet_profile(std::uint32_t s, std::uint32_t n) {
    // rn fx/prims/cells.rs sheet_profile (line 204).
    return 250.0f * sind(9.0f * float(s)) * sind(float(std::min(n, 90u)));
}
std::uint32_t blast_ticks(int id) {
    // rn fx/prims/cells.rs BlastKind::ticks (line 42).
    return 4 * ((id == water_screw_fx ? 9u : 24u) - 1);
}
float planted_alpha(std::uint32_t n, std::uint32_t life) {
    // rn fx/prims/crowds.rs planted_alpha (line 158).
    const std::uint32_t tail = life >= 50 ? life - 50 : 0;
    if (n < 50) return float(std::min(5 * n, 150u));
    if (n > tail) return float(std::max(150 - 5 * int(n - tail), 0));
    return 150;
}
float potion_height(std::uint32_t n) { return 80.0f - 3.0f * float(std::min(n, 24u)); } // rn ground.rs (line 207)
float potion_alpha(std::uint32_t n) {
    // rn fx/prims/ground.rs potion_alpha (line 212).
    if (n >= 1 && n <= 10) return 20.0f * float(n);
    if (n >= 11 && n <= 32) return 200;
    if (n >= 33 && n <= 71) return std::max(200.0f - 5.0f * float(n - 32), 0.0f);
    return 0;
}
float potion_spin(float spin, std::uint32_t n) { return rem_euclid(spin - 15.0f * float(std::min(n, 24u)), 360); } // rn ground.rs (line 222)
std::array<float, 2> flash_size(std::uint32_t t) {
    // rn fx/prims/ground.rs flash_size / flash_at (lines 227-240).
    const std::uint32_t n = t >= 15 ? t - 15 : 0;
    float alpha = 0;
    if (n >= 1 && n <= 10) alpha = 2.0f * float(n);
    else if (n >= 11 && n <= 29) alpha = 20.0f - float(n - 10);
    return {0.9f * 15.0f * std::pow(1.07f, float(n)), alpha};
}
std::array<std::array<float, 2>, 4> padded_square(float spin, float half, bool mirrored) {
    // rn fx/prims/ground.rs padded_square (line 181).
    const float big = half / 0.75f;
    const float bright = mirrored ? spin : spin + 90;
    const std::array<float, 2> shift{0.25f * big * cosd(bright), 0.25f * big * sind(bright)};
    auto corner = [&](int j) {
        const float a = spin + 90.0f * float(j);
        return std::array<float, 2>{shift[0] + big * cosd(a), shift[1] + big * sind(a)};
    };
    if (mirrored) return {corner(1), corner(0), corner(3), corner(2)};
    return {corner(0), corner(1), corner(2), corner(3)};
}
std::array<std::array<float, 2>, 4> eye_corners(const std::array<std::array<float, 2>, 4>& px) {
    // rn world.rs effect_vertices (line 1701): corner i takes QUAD_UV[i] = (0,0),(1,0),(1,1),(0,1);
    // pixels are y down, 7 to a world unit.
    auto w = [](std::array<float, 2> p) { return std::array<float, 2>{p[0] / pixels_per_unit, -p[1] / pixels_per_unit}; };
    return {w(px[0]), w(px[1]), w(px[3]), w(px[2])};
}
float dot_distance(std::uint32_t n) {
    // rn fx/prims/spray.rs dot_distance (line 68).
    float speed = 1, distance = 0;
    for (std::uint32_t age = 1; age <= n; ++age) {
        distance += speed;
        if (age > 25) speed *= 0.9f;
    }
    return distance;
}
float dot_alpha(std::uint32_t n) {
    // rn fx/prims/spray.rs dot_alpha (line 80).
    return n <= 25 ? 230.0f : std::max(230.0f - 6.0f * float(n - 25), 0.0f);
}
namespace {
int cosine_walk(float dx, float dz, int zero) {
    const double length = std::hypot(double(dx), double(dz));
    if (length == 0) return zero;
    const double x = double(dx) / length;
    int degrees = 180;
    for (int d = 0; d <= 180; ++d)
        if (std::cos(double(d) * std::numbers::pi / 180) <= x) {
            degrees = d;
            break;
        }
    return dz < 0 ? 360 - degrees : degrees;
}
} // namespace
int bearing(float dx, float dz) { return cosine_walk(dx, dz, 180); } // rn fx/prims/tanji.rs bearing (line 40)
int heading(float dx, float dz) { return cosine_walk(dx, dz, 0); }   // rn fx/prims/boomerang.rs heading (line 66)
float step_rot(float dx, float dz) {
    // rn actor.rs step_rot (line 2194): atan2(dx, -dz) by 3.141592.
    const float rot = float(std::atan2(double(dx), -double(dz))) / 3.141592f * 180.0f;
    return rot < 0 ? rot + 360 : rot;
}
int fist_action(int d) {
    // rn fx/prims/balls.rs fist_action (line 28).
    const int r = ((d % 360) + 360) % 360;
    if (r >= 180 && r <= 269) return 4;
    if (r >= 90 && r <= 179) return 6;
    if (r <= 89) return 0;
    return 2;
}
float fire_ball_turn(float bearing, float yaw) {
    // rn fx/prims/balls.rs fire_ball_turn (line 74).
    const float base = 180.0f - bearing;
    const float turn = std::trunc((base < 0 ? base + 360.0f : base) - yaw);
    return turn < 0 ? turn + 1.0f : turn;
}

int claw_action(std::uint32_t d) {
    // rn fx/prims/monk.rs claw_action (line 198).
    const auto r = d % 360;
    if (r >= 180 && r <= 269) return 0;
    if (r >= 90 && r <= 179) return 1;
    if (r <= 89) return 2;
    return 3;
}
} // namespace group_d

std::unique_ptr<Prim> make_group_d() { return std::make_unique<Group>(); }

} // namespace fx_proc
