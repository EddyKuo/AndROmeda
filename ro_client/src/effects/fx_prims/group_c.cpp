#include "effects/fx_prims/group_c.hpp"

#include "effects/fx_procedural.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>
#include <random>
#include <string>
#include <utility>
#include <vector>

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
// Ported here: fx/prims/souls.rs, sphere.rs (ribbons), petals.rs (Lope),
// songs.rs (Shrink, Close Confine, Adaptation / Eternal Chaos), transcend.rs
// (tubes, Indulge's glow), sniper.rs (Soul Change's glow, Crescent Elbow),
// spears.rs (Great Echo, Arrullo's emitters), linker.rs (Eswhoo's discs),
// knight.rs (Xeno Slasher); what each effect ID starts: fx/effects.rs show
// (line 4275) and aimed (line 5661).

namespace fx_proc {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }
float rem360(float degrees) { return degrees - 360.0f * std::floor(degrees / 360.0f); }

// rn fx/effects.rs PIXELS_PER_UNIT (line 2156) is 7 sprite pixels a world
// unit; this client's sprite_scale (world.hpp) is CELL / 35 = 5 / 35.
constexpr float pixel = 5.0f / 35.0f;

// Effect IDs (rn fx/effects.rs consts).
enum : int {
    soul_change_glow = 385, // SOUL_CHANGE_GLOW (line 3136)
    marionette_link = 395,  // MARIONETTE_LINK (line 3130)
    baby_fx = 408,          // BABY_FX (line 2997)
    lope = 411,             // LOPE (line 2876)
    soul_light = 506,       // the soul lights Soul Link's mote lets out (line 6031)
    shrink = 599,           // SHRINK (line 3159)
    close_confine = 602,    // CLOSE_CONFINE (line 3160)
    shadow_link = 819,      // SHADOW_LINK (line 3020)
    adaptation = 848,       // ADAPTATION (line 3166)
    great_echo_v = 863,     // GREAT_ECHO_V (line 3002)
    eternal_chaos = 864,    // ETERNAL_CHAOS (line 3167)
    elbow_lines = 892,      // ELBOW_LINES (line 2759)
    arrullo_fx = 931,       // ARRULLO_FX (line 2861)
    xeno_slasher = 1082,    // XENO_SLASHER (line 3153)
    eswhoo_discs = 1206,    // ESWHOO_DISCS (line 2985)
    kaute_pale = 1207,      // KAUTE_PALE (line 2986)
    kaute_dark = 1208,      // KAUTE_DARK (line 2987)
    soul_unity = 1210,      // SOUL_UNITY (line 2988)
};

// Textures (rn paths with forward slashes).
constexpr const char* dot_texture = "data/texture/effect/whitelight.tga";   // spray.rs DOT (souls::DOT, petals::MOTE)
constexpr const char* fire_ivy = "data/texture/effect/fire_ivy.bmp";        // sphere.rs FIRE_IVY
constexpr const char* petal_textures[3] = {                                 // petals.rs PETALS
    "data/texture/effect/peong1.tga", "data/texture/effect/peong2.tga", "data/texture/effect/peong3.tga"};
constexpr const char* streak_texture = "data/texture/effect/ac_center2.tga"; // songs.rs STREAK_TEXTURE
constexpr const char* tube_texture = "data/texture/effect/alpha_center.tga"; // transcend.rs TUBE
constexpr const char* cloud_texture = "data/texture/effect/cloud11.tga";     // transcend.rs / sniper.rs CLOUD
constexpr const char* line_texture = "data/texture/effect/line3.tga";        // spears.rs LINE = brawl.rs STRIP
constexpr const char* blade_texture = "data/texture/effect/270바람.tga";     // linker.rs BLADE = soul.rs BLADE
constexpr const char* purple_slash = "data/texture/effect/purpleslash.tga";  // knight.rs PURPLE_SLASH

using Rgb = body_glow::Rgb;
constexpr Rgb rgb8(int r, int g, int b) { return {float(r) / 255, float(g) / 255, float(b) / 255}; }

// A camera-facing quad of rustnarok's (world.rs EffectQuad, line 634): sprite
// pixel corners, y down, top left, top right, bottom right, bottom left; made
// a Square of eye-space world units, y up, for uv (0,0), (1,0), (0,1), (1,1).
Square rn_quad(std::string texture, Vec3 at, const std::array<std::array<float, 2>, 4>& px, std::array<float, 4> color,
               bool additive) {
    const auto world = [](std::array<float, 2> p) { return std::array<float, 2>{p[0] * pixel, -p[1] * pixel}; };
    Square square{std::move(texture), at, 0, color, additive, std::nullopt};
    square.corners = std::array<std::array<float, 2>, 4>{world(px[0]), world(px[1]), world(px[3]), world(px[2])};
    return square;
}

// Where an effect on `unit` is now: the unit's feet, or `at` with no unit.
std::optional<Vec3> where(std::uint32_t unit, Vec3 at, const PositionOf* position_of) {
    if (!unit) return at;
    if (!position_of || !*position_of) return std::nullopt;
    return (*position_of)(unit);
}

using Rand = std::function<std::uint32_t(std::uint32_t)>;

// ---- souls.rs: Harmonize's / Arrullo's / Soul Link's soul lights ----------

constexpr std::uint32_t souls_life = 100; // souls.rs LIFE
constexpr float souls_speed = 0.07f;      // souls.rs SPEED
constexpr std::array<Rgb, 3> souls_pinks{rgb8(0xFF, 0xC8, 0xC8), rgb8(0xFF, 0xA0, 0xA0), rgb8(0xFF, 0x78, 0x78)};
constexpr std::array<Rgb, 3> souls_blues{rgb8(0x28, 0x28, 0xFF), rgb8(0x0A, 0x0A, 0xFF), rgb8(0x46, 0x46, 0xFF)};
constexpr Rgb soul_blue = rgb8(0x50, 0x50, 0xFF);

struct SoulBand {
    float size = 1;
    std::array<int, 6> angle{}, turn{};
    std::uint32_t n = 0;
    float alpha = 0;
    std::optional<std::size_t> pink;
    bool soul = false;
    std::array<Vec3, 3> dots{};

    // rn fx/prims/souls.rs Band::new (line 80).
    SoulBand(bool arrullo, Vec3 at, const Rand& rand) {
        size = 1.0f + 0.1f * float(rand(11));
        for (std::size_t pair = 0; pair < 6; ++pair) {
            angle[pair] = int(rand(360));
            turn[pair] = int(rand(360));
        }
        if (arrullo) pink = std::size_t(rand(3));
        dots = {at, at, at};
    }

    // rn fx/prims/souls.rs Band::step (line 94).
    void step(const Rand& rand) {
        ++n;
        for (std::size_t pair = 0; pair < 6; ++pair) {
            const auto [a, t] = group_c::wander(angle[pair], turn[pair], rand);
            angle[pair] = a;
            turn[pair] = t;
        }
        if (n < 10) alpha += 20;
        else if (n > 30) alpha = std::max(alpha - 3.0f, 0.0f);
        std::array<float, 6> g{};
        for (std::size_t i = 0; i < 6; ++i) g[i] = sind(float(angle[i]));
        auto& [rising, sinking, level] = dots;
        if (rising[1] > 0) {
            rising[0] += souls_speed * g[0];
            rising[2] += souls_speed * g[1];
        }
        rising[1] += souls_speed;
        if (sinking[1] > 0) {
            sinking[0] -= souls_speed * g[2];
            sinking[2] -= souls_speed * g[3];
        }
        sinking[1] -= souls_speed;
        if (level[1] > 0) {
            level[0] += 1.2f * souls_speed * g[4];
            level[2] -= 1.2f * souls_speed * g[5];
        }
    }
};

struct SoulLights {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
    std::vector<SoulBand> bands;
};

// Soul Link's mote path (rn fx/prims/soul.rs Soul::advance, line 248): one
// pair of soul light bands a tick for n = 1 to 179, from the mote's place.
constexpr std::uint32_t soul_launches = 179;
struct SoulLauncher {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
};

// spears.rs Emitter (Arrullo's pair).
constexpr std::uint32_t emitter_life = 500; // spears.rs EMITTER_LIFE
constexpr std::uint32_t launch_last = 299;  // spears.rs LAUNCH_LAST
struct Emitter {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::uint32_t age = 0;
    int strength = 0;
    bool mirrored = false;
};

// ---- sphere.rs: Baby's tumbling ribbons ----------------------------------

constexpr Rgb sphere_pink{1, 89.0f / 255, 182.0f / 255}; // sphere.rs PINK
constexpr std::uint32_t ribbon_life = 200;               // sphere.rs RIBBON_LIFE

struct Ribbon {
    int age;
    float half, turn, arc, speed, radius = 5;
    int tilt;
    float alpha = 0;
};

struct RibbonCloud {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
    std::vector<Ribbon> ribbons;
};

// ---- petals.rs: Lope's motes and petals ------------------------------------

constexpr std::uint32_t lope_made_at = 35; // petals.rs MADE_AT
constexpr std::uint32_t lope_life = 300;   // petals.rs LIFE

struct LopeMote {
    float rise, half;
    int age;
    float x, z, height;
    int alpha = 0;
    std::array<int, 2> angles, targets;
};

struct LopePetal {
    std::size_t texture;
    float half, phi;
    int age;
    float x, z, height = 4;
    int alpha = 0;
};

struct Lope {
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
    bool made = false;
    std::vector<LopeMote> motes;
    std::vector<LopePetal> petals;
};

// ---- songs.rs: Shrink, Close Confine, Adaptation / Eternal Chaos ------------

constexpr std::uint32_t shrink_ticks = 200;  // songs.rs SHRINK_TICKS
constexpr std::uint32_t confine_ticks = 60;  // songs.rs CONFINE_TICKS
constexpr std::uint32_t dance_ticks = 100;   // songs.rs DANCE_TICKS
constexpr std::uint32_t streak_life = 50;    // songs.rs STREAK_LIFE
constexpr std::uint32_t streaks_seen = 50;   // songs.rs STREAKS_SEEN
constexpr float streak_width = 0.18f;        // songs.rs STREAK_WIDTH
constexpr std::array<int, 3> dance_violet{0xB6, 0x59, 0xFF}; // songs.rs DANCE_VIOLET

struct BodyPlay {
    std::uint32_t unit;
    double start_ms;
};

struct Streak {
    std::uint32_t born;
    float yaw, distance, half;
    Rgb rgb;
    bool falling;
};

struct Dance {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::vector<Streak> streaks;
};

// ---- transcend.rs: tubes ----------------------------------------------------

enum class Tube { marionette, shadow, unity };
struct Link {
    Tube kind;
    std::uint32_t unit; // the end that follows a unit (Soul Unity: the caster)
    Vec3 at;            // where that unit stood
    Vec3 other;          // the other end, fixed (the target's feet at the start)
    double start_ms;
};

// ---- sniper.rs: Crescent Elbow's lines --------------------------------------

struct LineElement {
    std::uint32_t made;
    int age;
    Vec3 start;
    float radius, height, length, bearing;
};

struct ElbowLines {
    std::uint32_t caster;
    Vec3 at;
    Vec3 aim;
    double start_ms;
    std::uint32_t made = 0;
    std::optional<Vec3> last;
    std::vector<LineElement> elements;
};

// ---- spears.rs: Great Echo's V ----------------------------------------------

struct Chevron {
    double start_ms;
    Vec3 at;
    float heading;
};

// ---- linker.rs: Eswhoo's discs ----------------------------------------------

constexpr std::uint32_t disc_life = 200; // linker.rs DISC_LIFE
struct Discs {
    std::optional<Vec3> target;
    double start_ms;
    std::uint32_t done = 0;
    std::array<group_c::Disc, 2> discs;
};

// ---- knight.rs: Xeno Slasher -------------------------------------------------

struct Slash {
    float height, heading;
};
struct Breaker {
    std::uint32_t caster;
    double start_ms;
    Vec3 from;
    std::array<Slash, 4> slashes;
};

// ---- body colours ------------------------------------------------------------

// ---- prims.rs: Kaute's sparks (ghosts) -------------------------------------

// rn fx/prims.rs Ghost (line 105) with kaute_sparks' numbers (line 603):
// lead 1, life 60, trail 7, speed 0, slow 2, in the particle1 sprite.
struct Spark {
    double start_ms;
    std::uint32_t ticks = 0;
    Vec3 base;
    std::array<float, 2> forward;
    float slow = 2, slow_fall = 4.0f / 60, bulge = 0, bulge_speed = -2, along = 0;
    float turn, scale;
    float grey;
    std::vector<Vec3> trail; // newest first
};

enum class Colour { indulge, soul_change };
struct Coloured {
    std::uint32_t unit;
    double start_ms;
    Colour colour;
};

class Group final : public Prim {
public:
    explicit Group(Rand advance_rand) : advance_rand_(std::move(advance_rand)) {
        if (!advance_rand_) {
            advance_rand_ = [this](std::uint32_t n) { return n ? std::uint32_t(rng_() % n) : 0u; };
        }
    }
    Group(const Group&) = delete;
    Group& operator=(const Group&) = delete;

    bool handles(int id) const override {
        switch (id) {
        case soul_change_glow: case marionette_link: case baby_fx: case lope: case soul_light: case shrink:
        case close_confine: case shadow_link: case adaptation: case great_echo_v: case eternal_chaos: case elbow_lines:
        case arrullo_fx: case xeno_slasher: case eswhoo_discs: case kaute_pale: case kaute_dark: case soul_unity:
            return true;
        default: return false;
        }
    }

    void start(const Start& s, const Rand& rand) override;
    void advance(double now_ms, const PositionOf& position_of) override;
    void meshes(const Frame& frame, std::vector<Mesh>& out) const override;
    void squares(const Frame& frame, std::vector<Square>& out) const override;
    void sprites(const Frame& frame, std::vector<SpriteDraw>& out) const override {
        // rn fx/prims.rs ghosts (line 792) drawn by effects.rs line 7094: a
        // copy i of n down the trail is 1 - i/n as opaque, 1 - i/2n as big.
        for (const auto& spark : sparks_) {
            if (spark.ticks == 0 || frame.now_ms < spark.start_ms) continue;
            const float n = float(spark.trail.size());
            for (std::size_t i = 0; i < spark.trail.size(); ++i) {
                const float share = float(i) / n;
                SpriteDraw d;
                d.sprite = "data/sprite/이팩트/particle1";
                d.at = spark.trail[i];
                d.scale = spark.scale * (1 - share / 2);
                d.angle = spark.turn;
                d.color = {spark.grey, spark.grey, spark.grey, 254.0f / 255 * (1 - share)};
                out.push_back(std::move(d));
            }
        }
    }
    body_glow::Glow glow(std::uint32_t unit, double now_ms) const override;

    bool idle() const override {
        // Marionette Control's and Shadow Form's tubes last until their
        // status goes; like Soul Link's endless body they do not hold the
        // effect test back.
        return lights_.empty() && launchers_.empty() && emitters_.empty() && clouds_.empty() && lopes_.empty() &&
               shrinks_.empty() && confines_.empty() && dances_.empty() && elbows_.empty() && chevrons_.empty() &&
               discs_.empty() && breakers_.empty() && coloured_.empty() && sparks_.empty() &&
               std::ranges::all_of(links_, [](const Link& link) { return link.kind != Tube::unity; });
    }

    void clear() override {
        lights_.clear();
        launchers_.clear();
        emitters_.clear();
        clouds_.clear();
        lopes_.clear();
        shrinks_.clear();
        confines_.clear();
        dances_.clear();
        links_.clear();
        elbows_.clear();
        chevrons_.clear();
        discs_.clear();
        breakers_.clear();
        coloured_.clear();
        sparks_.clear();
    }

    void forget_status(std::uint32_t unit, std::uint32_t status, double) override {
        // rn fx/prims/transcend.rs forget_status (line 199): EFST 121 and 394.
        if (status == 121) std::erase_if(links_, [&](const Link& l) { return l.kind == Tube::marionette && l.unit == unit; });
        if (status == 394) std::erase_if(links_, [&](const Link& l) { return l.kind == Tube::shadow && l.unit == unit; });
    }

private:
    Rand advance_rand_;
    std::mt19937 rng_{0x5EEDC0DE};
    // The camera's right on the ground at the last draw (soul.rs uses the
    // camera's yaw when the mote lets a light out).
    mutable std::array<float, 2> right_{1, 0};

    std::vector<SoulLights> lights_;
    std::vector<SoulLauncher> launchers_;
    std::vector<Emitter> emitters_;
    std::vector<RibbonCloud> clouds_;
    std::vector<Lope> lopes_;
    std::vector<BodyPlay> shrinks_, confines_;
    std::vector<Dance> dances_;
    std::vector<Link> links_;
    std::vector<ElbowLines> elbows_;
    std::vector<Chevron> chevrons_;
    std::vector<Discs> discs_;
    std::vector<Breaker> breakers_;
    std::vector<Coloured> coloured_;
    std::vector<Spark> sparks_;
};

// rn fx/prims/sphere.rs Ribbon::new (line 133): wait, half-width, turn, arc, speed.
Ribbon make_ribbon(int p, int k, const Rand& rand) {
    Ribbon r{};
    r.age = -int(rand(20));
    r.half = 2.0f + 0.2f * float(rand(11));
    r.turn = float(rand(360));
    r.arc = 180.0f + float(rand(91));
    r.speed = 3.0f + float(rand(4));
    r.radius = 5;
    r.tilt = 45 * k + p;
    r.alpha = 0;
    return r;
}

// rn fx/prims/sniper.rs Element::make, Crescent Elbow (line 431).
LineElement make_elbow_element(std::uint32_t made, Vec3 feet, Vec3 aim, const Rand& rand) {
    const float b = float(group_c::bearing(aim[0] - feet[0], aim[2] - feet[2]));
    const int age = -int(rand(20));
    const float x = feet[0] - 3.0f + 0.06f * float(rand(100));
    const float z = feet[2] - 3.0f + 0.06f * float(rand(100));
    const float back = 0.15f * float(rand(100));
    const float height = 8.0f + 0.04f * float(rand(100));
    const float length = 20.0f + 0.2f * float(rand(100));
    return {made, age, {x - cosd(b) * back, feet[1], z - sind(b) * back}, 0.25f, height, length, b};
}

void Group::start(const Start& s, const Rand& rand) {
    const Vec3 aim = s.target.value_or(s.at);
    switch (s.id) {
    case soul_light: // rn fx/effects.rs line 6031: Soul Link's mote lets them out (soul.rs line 263)
        launchers_.push_back({s.unit, s.at, s.now_ms});
        break;
    case arrullo_fx: // rn fx/effects.rs line 4684: spears.arrullo (spears.rs line 114)
        for (const bool mirrored : {false, true}) emitters_.push_back({s.unit, s.at, s.now_ms, 0, 0, mirrored});
        break;
    case baby_fx: { // rn fx/effects.rs line 4629: sphere.ribbons (sphere.rs line 205)
        RibbonCloud cloud{s.unit, s.at, s.now_ms, 0, {}};
        for (const int p : {0, 9, 18, 27, 36}) {
            for (int k = 0; k < 4; ++k) cloud.ribbons.push_back(make_ribbon(p, k, rand));
        }
        clouds_.push_back(std::move(cloud));
        break;
    }
    case lope: lopes_.push_back({s.at, s.now_ms}); break; // rn fx/effects.rs line 4637: petals.lope at the unit's feet
    case shrink: shrinks_.push_back({s.unit, s.now_ms}); break;          // line 4987: songs.shrink
    case close_confine: confines_.push_back({s.unit, s.now_ms}); break;  // line 4988: songs.confine
    case adaptation: case eternal_chaos: { // line 4996: songs.dance (songs.rs line 436)
        const bool falling = s.id == eternal_chaos;
        Dance dance{s.unit, s.at, s.now_ms, {}};
        for (std::uint32_t born = 0; born < dance_ticks; born += 2) {
            const float yaw = float(rand(360)), distance = 3.0f + float(rand(7)), half = float(rand(60) + 30) / 10.0f;
            const float x = float(rand(256)) / 255.0f; // songs.rs bluish
            dance.streaks.push_back({born, yaw, distance, half, Rgb{x, x, 1}, false});
            if (falling) {
                const float yaw2 = float(rand(360)), distance2 = 3.0f + float(rand(7)),
                            half2 = float(rand(60) + 30) / 10.0f;
                Rgb rgb{};
                for (auto& channel : rgb) channel = rand(3) == 0 ? 1.0f : 140.0f / 255.0f;
                dance.streaks.push_back({born, yaw2, distance2, half2, rgb, true});
            }
        }
        dances_.push_back(std::move(dance));
        break;
    }
    case marionette_link: // rn fx/effects.rs line 5804: transcend.marionette, caster to target
        links_.push_back({Tube::marionette, s.unit, s.at, aim, s.now_ms});
        break;
    case shadow_link: // line 5937: transcend.shadow, replacing the caster's last (transcend.rs line 191)
        std::erase_if(links_, [&](const Link& l) { return l.kind == Tube::shadow && l.unit == s.unit; });
        links_.push_back({Tube::shadow, s.unit, s.at, aim, s.now_ms});
        break;
    case soul_unity: // line 5740: transcend.unity, the tube from the target to the caster
        links_.push_back({Tube::unity, s.unit, s.at, aim, s.now_ms});
        break;
    case kaute_pale: case kaute_dark: { // line 4951: transcend.indulge, then prims.kaute_sparks (prims.rs line 603)
        coloured_.push_back({s.unit, s.now_ms, Colour::indulge});
        // Five waves of three sparks (spark_waves, line 608): grey 200 +
        // rand(55) for the target (1207), 20 + rand(100) for the caster (1208).
        const bool dark = s.id == kaute_dark;
        for (int wave = 0; wave < 5; ++wave) {
            for (const float angle : {-90.0f, 0.0f, 90.0f}) {
                const float first = float(rand(7)), second = float(rand(7));
                const float grey = float(dark ? 20 + rand(100) : 200 + rand(55)) / 255;
                const float scale = 1.0f + 0.1f * float(rand(6));
                Spark spark;
                spark.start_ms = s.now_ms + tick_ms * wave;
                spark.base = {s.at[0], s.at[1] + 10, s.at[2]}; // GHOST_RISE (line 86)
                spark.forward = group_c::flight_direction(second - 3, first - 3);
                spark.turn = angle < 0 ? angle + 1 : angle; // lookup (line 242)
                spark.scale = scale;
                spark.grey = grey;
                spark.trail.assign(7, s.at); // trail_from: the feet
                sparks_.push_back(std::move(spark));
            }
        }
        break;
    }
    case soul_change_glow: coloured_.push_back({s.unit, s.now_ms, Colour::soul_change}); break; // line 4933: sniper.glow_link
    case elbow_lines: elbows_.push_back({s.unit, s.at, aim, s.now_ms}); break; // line 5858: sniper.elbow(caster, to)
    case great_echo_v: // line 5897: spears.chevron(from, to) (spears.rs line 89)
        chevrons_.push_back({s.now_ms, s.at, float(group_c::bearing(aim[0] - s.at[0], aim[2] - s.at[2]))});
        break;
    case eswhoo_discs: // line 5735: linker.dark_discs(from, target) (linker.rs line 328)
        discs_.push_back({s.target, s.now_ms, 0, {group_c::make_disc(s.at, 0), group_c::make_disc(s.at, 1)}});
        break;
    case xeno_slasher: { // line 5819: knight.xeno(caster, from, to) (knight.rs line 241 slashes)
        const float dx = aim[0] - s.at[0], dz = aim[2] - s.at[2];
        const float toward = dx == 0 && dz == 0 ? 180.0f : std::trunc(std::atan2(dz, dx) / deg);
        Breaker breaker{s.unit, s.now_ms, s.at, {}};
        for (auto& slash : breaker.slashes) slash.height = 10.0f - float(rand(5));
        for (int k = 3; k >= 0; --k) breaker.slashes[std::size_t(k)].heading = rem360(toward + float(rand(31)) - 15.0f);
        breakers_.push_back(breaker);
        break;
    }
    default: break;
    }
}

void Group::advance(double now_ms, const PositionOf& position_of) {
    // rn fx/prims.rs Prims::advance (line 754) and Ghost::step (line 503).
    for (auto& spark : sparks_) {
        if (now_ms < spark.start_ms) continue;
        const auto due = std::min(passes(spark.start_ms, now_ms), 60u); // whole ticks + lead 1, at most life
        while (spark.ticks < due) {
            spark.bulge += spark.bulge_speed;
            spark.bulge_speed += 4.0f / 60;
            spark.slow -= spark.slow_fall;
            spark.along += 0 - spark.slow;
            ++spark.ticks;
            const float rad = spark.turn * std::numbers::pi_v<float> / 180;
            const float sin = std::sin(rad), cos = std::cos(rad);
            const auto [fx, fz] = spark.forward;
            const float out = -spark.bulge;
            const Vec3 at{spark.base[0] + fx * spark.along - fz * out * sin, spark.base[1] + out * cos,
                          spark.base[2] + fz * spark.along + fx * out * sin};
            spark.trail.insert(spark.trail.begin(), at);
            spark.trail.pop_back();
        }
    }
    std::erase_if(sparks_, [&](const Spark& spark) { return now_ms >= spark.start_ms && passes(spark.start_ms, now_ms) - 1 >= 60; });
    const Rand& rand = advance_rand_;
    const auto gone = [&](std::uint32_t unit) { return unit && !position_of(unit); };
    const auto feet = [&](std::uint32_t unit, Vec3 at) -> std::optional<Vec3> { return unit ? position_of(unit) : at; };

    // rn fx/effects.rs follow_boomerangs (line 6002): Arrullo's emitters
    // launch first, then the lights run, then Soul Link's mote launches.
    // rn fx/prims/spears.rs Spears::advance (line 126).
    for (auto& emitter : emitters_) {
        while (emitter.age < std::min(passes(emitter.start_ms, now_ms), emitter_life)) {
            ++emitter.age;
            if (emitter.age <= 10) emitter.strength += 20;
            else if (emitter.age > 90) emitter.strength = std::max(emitter.strength - 5, 0); // Arrullo's fall from 91
            if (emitter.age <= launch_last && emitter.strength > 0) {
                const Vec3 offset = emitter.mirrored ? group_c::orbit_back(emitter.age) : group_c::orbit(emitter.age);
                // rn fx/prims/souls.rs Souls::launch (line 125): two bands, pink.
                SoulLights lights{emitter.unit, emitter.at, now_ms, 0, {}};
                for (int b = 0; b < 2; ++b) lights.bands.emplace_back(true, offset, rand);
                lights_.push_back(std::move(lights));
            }
        }
    }
    std::erase_if(emitters_, [&](const Emitter& e) { return passes(e.start_ms, now_ms) > emitter_life || gone(e.unit); });

    // rn fx/prims/souls.rs Souls::advance (line 145).
    for (auto& lights : lights_) {
        const auto p = passes(lights.start_ms, now_ms);
        while (lights.done < std::min(p ? p - 1 : 0u, souls_life)) {
            ++lights.done;
            for (auto& band : lights.bands) band.step(rand);
        }
    }
    std::erase_if(lights_, [&](const SoulLights& l) { return passes(l.start_ms, now_ms) > souls_life || gone(l.unit); });

    // rn fx/prims/soul.rs Soul::advance (line 248): the mote at n lets out a
    // pair of bands at its offset, sideways along the camera's right, while
    // n < 180 and the unit is there (souls.rs launch_soul, line 131).
    for (auto& launcher : launchers_) {
        while (launcher.done < std::min(passes(launcher.start_ms, now_ms), soul_launches)) {
            const auto n = ++launcher.done;
            if (!feet(launcher.unit, launcher.at)) continue;
            const auto [across, height] = mote_offset(mote_theta(n));
            const Vec3 offset{across * right_[0], height, across * right_[1]};
            SoulLights lights{launcher.unit, launcher.at, now_ms, 0, {}};
            for (int b = 0; b < 2; ++b) {
                lights.bands.emplace_back(false, offset, rand);
                lights.bands.back().soul = true;
            }
            lights_.push_back(std::move(lights));
        }
    }
    std::erase_if(launchers_, [&](const SoulLauncher& l) { return passes(l.start_ms, now_ms) > soul_launches || gone(l.unit); });

    // rn fx/prims/sphere.rs Sphere::advance (line 216) and Ribbon::step (line 145).
    for (auto& cloud : clouds_) {
        while (cloud.done < std::min(passes(cloud.start_ms, now_ms), ribbon_life)) {
            ++cloud.done;
            for (auto& r : cloud.ribbons) {
                ++r.age;
                if (r.age <= 0) continue;
                r.alpha = group_c::ribbon_alpha(std::uint32_t(r.age));
                r.radius *= 1.01f;
                r.tilt += 1;
                if (rand(2) == 0) r.tilt += 1;
                r.tilt = ((r.tilt % 360) + 360) % 360;
                r.turn = std::fmod(r.turn + r.speed, 360.0f);
            }
        }
    }
    std::erase_if(clouds_, [&](const RibbonCloud& c) { return passes(c.start_ms, now_ms) > ribbon_life || gone(c.unit); });

    // rn fx/prims/petals.rs Petals::advance (line 292).
    for (auto& lope : lopes_) {
        const auto ticks = std::min(passes(lope.start_ms, now_ms), lope_life);
        if (!lope.made && ticks > lope_made_at) {
            lope.made = true;
            lope.done = ticks;
            for (int m = 0; m < 30; ++m) {
                // petals.rs Mote::new (line 126).
                LopeMote mote{};
                mote.rise = 0.1f + 0.01f * float(rand(16));
                mote.half = 3.0f + 0.1f * float(rand(11));
                mote.age = -int(rand(26));
                mote.height = float(rand(8));
                const float theta = float(rand(360));
                const int a = int(rand(360)), a_target = int(rand(360)), b = int(rand(360)), b_target = int(rand(360));
                mote.x = 2.5f * cosd(theta);
                mote.z = 2.5f * sind(theta);
                mote.angles = {a, b};
                mote.targets = {a_target, b_target};
                lope.motes.push_back(mote);
            }
            static constexpr std::array<std::size_t, 4> petal_of_quarter{0, 1, 2, 1}; // petals.rs PETAL_OF_QUARTER
            for (std::size_t quarter = 0; quarter < 4; ++quarter) {
                for (int i = 0; i < 16; ++i) { // 4 prims of 4 petals
                    // petals.rs Petal::new (line 159).
                    LopePetal petal{};
                    petal.texture = petal_of_quarter[quarter];
                    petal.half = 2.5f + 0.2f * float(rand(11));
                    petal.phi = std::fmod(90.0f * float(quarter) + float(rand(90)), 360.0f);
                    petal.age = -int(rand(11));
                    for (int skip = 0; skip < 4; ++skip) (void)rand(360);
                    petal.x = 4.0f * cosd(petal.phi);
                    petal.z = 4.0f * sind(petal.phi);
                    lope.petals.push_back(petal);
                }
            }
        }
        while (lope.made && lope.done < ticks) {
            ++lope.done;
            for (auto& mote : lope.motes) {
                // petals.rs Mote::step (line 139).
                if (++mote.age <= 0) continue;
                mote.alpha = mote.age < 30 ? mote.alpha + 5 : std::max(mote.alpha - 2, 0);
                for (std::size_t k = 0; k < 2; ++k) {
                    const auto [angle, target] = group_c::wander(mote.angles[k], mote.targets[k], rand);
                    mote.angles[k] = angle;
                    mote.targets[k] = target;
                }
                if (mote.height > 0) {
                    mote.x += sind(float(mote.angles[0])) * 0.03f;
                    mote.z += sind(float(mote.angles[1])) * 0.03f;
                }
                mote.height += mote.rise;
            }
            for (auto& petal : lope.petals) {
                // petals.rs Petal::step (line 172).
                if (++petal.age <= 0) continue;
                const auto n = std::uint32_t(petal.age);
                if (n <= 90) {
                    petal.x += 0.03f * cosd(petal.phi);
                    petal.z += 0.03f * sind(petal.phi);
                    petal.height = group_c::petal_height(n);
                }
                petal.alpha = group_c::petal_alpha(n);
            }
        }
    }
    std::erase_if(lopes_, [&](const Lope& l) { return passes(l.start_ms, now_ms) > lope_life; });

    // rn fx/prims/songs.rs Songs::advance (line 479).
    std::erase_if(shrinks_, [&](const BodyPlay& b) { return passes(b.start_ms, now_ms) > shrink_ticks || gone(b.unit); });
    std::erase_if(confines_, [&](const BodyPlay& b) { return passes(b.start_ms, now_ms) > confine_ticks || gone(b.unit); });
    std::erase_if(dances_, [&](const Dance& d) { return passes(d.start_ms, now_ms) > dance_ticks || gone(d.unit); });

    // rn fx/prims/transcend.rs Transcend::advance (line 220): a tube whose
    // unit is not found for a tick is hidden for good (dropped here).
    std::erase_if(links_, [&](const Link& l) {
        const auto p = passes(l.start_ms, now_ms);
        return (p >= 1 && gone(l.unit)) || (l.kind == Tube::unity && p > 200);
    });
    std::erase_if(coloured_, [&](const Coloured& c) {
        // transcend.rs keeps Indulge 260 ticks, sniper.rs Soul Change 200.
        return passes(c.start_ms, now_ms) > (c.colour == Colour::indulge ? 260u : 200u) || gone(c.unit);
    });

    // rn fx/prims/sniper.rs Sniper::advance (line 319): two prims of four
    // elements, on ticks 0 and 1, from where the caster stands then.
    for (auto& lines : elbows_) {
        if (const auto at = feet(lines.caster, lines.at)) lines.last = at;
        while (lines.made < 2 && passes(lines.start_ms, now_ms) > lines.made) {
            if (lines.last) {
                for (int i = 0; i < 4; ++i) lines.elements.push_back(make_elbow_element(lines.made, *lines.last, lines.aim, rand));
            }
            ++lines.made;
        }
    }
    std::erase_if(elbows_, [&](const ElbowLines& l) { return passes(l.start_ms, now_ms) > 200; });

    // rn fx/prims/spears.rs Spears::advance (line 145): CHEVRON_LAST + 1.
    std::erase_if(chevrons_, [&](const Chevron& c) { return passes(c.start_ms, now_ms) > 86; });

    // rn fx/prims/linker.rs Linker::advance (line 360).
    for (auto& group : discs_) {
        while (group.done < std::min(passes(group.start_ms, now_ms), disc_life)) {
            ++group.done;
            for (auto& disc : group.discs) group_c::disc_step(disc, group.target);
        }
    }
    std::erase_if(discs_, [&](const Discs& d) { return passes(d.start_ms, now_ms) > disc_life; });

    // rn fx/prims/knight.rs Knight::advance (line 302): 60 + delay (0).
    std::erase_if(breakers_, [&](const Breaker& b) { return passes(b.start_ms, now_ms) > 60; });
}

// rn fx/prims/transcend.rs Transcend::meshes ring and facets (line 296).
void tube(std::vector<Mesh>& out, const char* texture, bool additive, Vec3 p0, Vec3 end, float bearing_deg, float width,
          Rgb rgb, float alpha) {
    const float sin = sind(std::fmod(bearing_deg + 90.0f, 360.0f)), cos = cosd(std::fmod(bearing_deg + 90.0f, 360.0f));
    const auto ring = [&](Vec3 at, int j, float u, float v) {
        const float phi = float(36 * j);
        return std::array<float, 5>{at[0] + width * cosd(phi) * cos, at[1] + width * sind(phi),
                                    at[2] + width * cosd(phi) * sin, u, v};
    };
    Mesh mesh{texture, {}, {rgb[0], rgb[1], rgb[2], alpha / 255.0f}, additive};
    for (int j = 1; j <= 10; ++j) {
        const auto a = ring(p0, j - 1, 0, 1), b = ring(p0, j, 1, 1), c = ring(end, j, 1, 0), d = ring(end, j - 1, 0, 0);
        mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
    }
    out.push_back(std::move(mesh));
}

void Group::meshes(const Frame& frame, std::vector<Mesh>& out) const {
    const double now_ms = frame.now_ms;

    // rn fx/prims/sphere.rs Sphere::meshes ribbons (line 267) and Ribbon::mesh
    // (line 159); one mesh a ribbon (their alphas differ).
    for (const auto& cloud : clouds_) {
        const auto at = where(cloud.unit, cloud.at, frame.position_of);
        if (!at) continue;
        for (const auto& r : cloud.ribbons) {
            if (r.alpha <= 0) continue;
            const float tilt_sin = sind(float(r.tilt)), tilt_cos = cosd(float(r.tilt));
            const float step = std::max(std::floor(r.arc / 20.0f), 1.0f);
            const auto point = [&](std::uint32_t s, float side, float u, float v) {
                const float angle = r.turn + float(s) * step;
                const float sin = sind(angle), cos = cosd(angle);
                const Vec3 centre{r.radius * tilt_cos * cos, 10.0f - r.radius * tilt_sin * cos, r.radius * sin};
                return std::array<float, 5>{(*at)[0] + centre[0] - side * r.half * tilt_sin,
                                            (*at)[1] + centre[1] - side * r.half * tilt_cos, (*at)[2] + centre[2], u, v};
            };
            const auto last = std::min<std::uint32_t>(std::uint32_t(std::floor(r.arc / step)), 20);
            Mesh mesh{fire_ivy, {}, {sphere_pink[0], sphere_pink[1], sphere_pink[2], r.alpha / 255.0f}, true};
            for (std::uint32_t s = 1; s <= last; ++s) {
                const float u0 = float(s - 1) / 21, u1 = float(s) / 21;
                const auto a = point(s - 1, 1, u0, 1), b = point(s, 1, u1, 1), c = point(s, -1, u1, 0), d = point(s - 1, -1, u0, 0);
                mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
            }
            if (!mesh.corners.empty()) out.push_back(std::move(mesh));
        }
    }

    // rn fx/prims/songs.rs Songs::meshes dances (line 563) and Streak::wall
    // (line 233): two crossed upright blades, blended.
    for (const auto& dance : dances_) {
        const auto at = where(dance.unit, dance.at, frame.position_of);
        const auto p = passes(dance.start_ms, now_ms);
        if (!at || p == 0) continue;
        const auto e = p - 1;
        for (const auto& streak : dance.streaks) {
            if (streak.born > streaks_seen || e < streak.born) continue;
            const auto k = e - streak.born;
            if (k >= std::min(streak_life, dance_ticks - streak.born - 1)) continue;
            const float alpha = group_c::burst_alpha(k, 0, 10, 200, 30, streak_life);
            if (alpha <= 0) continue;
            const float height = streak.falling ? 20.0f - group_c::streak_travel(k) : 5.0f + group_c::streak_travel(k);
            const Vec3 centre{(*at)[0] + streak.distance * sind(streak.yaw), (*at)[1] + height,
                              (*at)[2] + streak.distance * cosd(streak.yaw)};
            Mesh mesh{streak_texture, {}, {streak.rgb[0], streak.rgb[1], streak.rgb[2], alpha / 255.0f}, false};
            for (const bool along_x : {true, false}) {
                const auto corner = [&](float side, float end) {
                    const float x = along_x ? side * streak_width : 0, z = along_x ? 0 : side * streak_width;
                    return std::array<float, 5>{centre[0] + x, centre[1] + end * streak.half, centre[2] + z, end > 0 ? 1.0f : 0.0f,
                                                side < 0 ? 1.0f : 0.0f};
                };
                const auto a = corner(-1, 1), b = corner(1, 1), c = corner(1, -1), d = corner(-1, -1);
                mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
            }
            out.push_back(std::move(mesh));
        }
    }

    // rn fx/prims/transcend.rs Transcend::meshes (line 274): the tube from
    // p0 to p1, 8 up, its far end growing out over 15 ticks.
    for (const auto& link : links_) {
        const auto n = passes(link.start_ms, now_ms);
        if (n == 0 || (link.kind == Tube::unity && n > 199)) continue;
        const auto unit_at = where(link.unit, link.at, frame.position_of);
        if (!unit_at) continue;
        // Soul Unity runs from the target to the caster (effects.rs line 5743).
        const Vec3 from = link.kind == Tube::unity ? link.other : *unit_at;
        const Vec3 to = link.kind == Tube::unity ? *unit_at : link.other;
        const Vec3 p0{from[0], from[1] + 8, from[2]}, p1{to[0], to[1] + 8, to[2]};
        const float grow = group_c::tube_growth(n);
        const Vec3 end{p0[0] + (p1[0] - p0[0]) * grow, p0[1] + (p1[1] - p0[1]) * grow, p0[2] + (p1[2] - p0[2]) * grow};
        const float b = float(group_c::bearing(p0[0] - p1[0], p0[2] - p1[2]));
        switch (link.kind) {
        case Tube::unity: {
            const float alpha = group_c::shadow_alpha(n);
            tube(out, cloud_texture, true, p0, end, b, 0.4f, Rgb{1, 1, 0}, alpha);
            tube(out, cloud_texture, true, p0, end, b, 0.8f, Rgb{0, 0, 1}, std::min(2 * alpha, 255.0f));
            break;
        }
        case Tube::shadow: {
            const float alpha = std::floor(group_c::shadow_alpha(n) / 2);
            for (const float width : {0.4f, 0.8f}) tube(out, cloud_texture, false, p0, end, b, width, rgb8(50, 50, 50), alpha);
            break;
        }
        case Tube::marionette: {
            const float width = group_c::marionette_width(n), alpha = group_c::marionette_alpha(n);
            tube(out, tube_texture, true, p0, end, b, width, sphere_pink, alpha);
            tube(out, tube_texture, true, p0, end, b, 2 * width, sphere_pink, 2 * alpha);
            break;
        }
        }
    }

    // rn fx/prims/sniper.rs Sniper::top_meshes (line 355) and Element::walls
    // (line 464): Crescent Elbow's lines, a thin blended tube then a fat one
    // added on. rustnarok draws them over everything with no depth test.
    for (const auto& lines : elbows_) {
        const auto p = passes(lines.start_ms, now_ms);
        if (p == 0) continue;
        const int t = int(p - 1);
        for (const auto& element : lines.elements) {
            const int e = element.age + t - int(element.made) + 1;
            if (e < 1 || e > 14) continue;
            const float alpha = group_c::elbow_alpha(std::uint32_t(e));
            const Vec3 end{element.start[0] + element.length * cosd(element.bearing), element.start[1],
                           element.start[2] + element.length * sind(element.bearing)};
            const float side = std::fmod(element.bearing + 90.0f, 360.0f);
            for (const auto& pass : {std::pair{element.radius, false}, std::pair{0.5f, true}}) {
                const float rho = pass.first;
                const bool additive = pass.second;
                const auto ring = [&](Vec3 at, int s, float u, float v) {
                    const float phi = float(72 * s);
                    return std::array<float, 5>{at[0] + rho * cosd(phi) * cosd(side), at[1] + element.height - rho * sind(phi),
                                                at[2] + rho * cosd(phi) * sind(side), u, v};
                };
                Mesh mesh{cloud_texture, {}, {55.0f / 255, 55.0f / 255, 1, alpha / 255.0f}, additive};
                for (int s = 1; s <= 5; ++s) {
                    const auto a = ring(element.start, s - 1, 0, 1), b = ring(element.start, s, 1, 1), c = ring(end, s, 1, 0),
                               d = ring(end, s - 1, 0, 0);
                    mesh.corners.insert(mesh.corners.end(), {a, b, c, a, c, d});
                }
                mesh.on_top = true; // fx-rest
                out.push_back(std::move(mesh));
            }
        }
    }

    // rn fx/prims/spears.rs Spears::meshes (line 154): the V, blended at a
    // quarter of the alpha, then added on.
    for (const auto& chevron : chevrons_) {
        const auto n = passes(chevron.start_ms, now_ms);
        const float alpha = group_c::chevron_alpha(n);
        if (n == 0 || alpha <= 0) continue;
        const Vec3 origin{chevron.at[0], chevron.at[1] + 6, chevron.at[2]};
        for (const auto& [pass_alpha, additive] : {std::pair{std::floor(alpha / 4), false}, std::pair{alpha, true}}) {
            Mesh mesh{line_texture, {}, {1, 1, 1, pass_alpha / 255.0f}, additive};
            for (const float angle : {chevron.heading - 25.0f, chevron.heading + 25.0f}) {
                const float a = rem360(angle), sa = rem360(angle - 90.0f);
                const Vec3 tip{origin[0] + 50 * cosd(a), origin[1], origin[2] + 50 * sind(a)};
                const Vec3 side{tip[0] + 5 * cosd(sa), tip[1], tip[2] + 5 * sind(sa)};
                mesh.corners.push_back({origin[0], origin[1], origin[2], 0, 1});
                mesh.corners.push_back({side[0], side[1], side[2], 1, 1});
                mesh.corners.push_back({tip[0], tip[1], tip[2], 1, 0});
            }
            out.push_back(std::move(mesh));
        }
    }

    // rn fx/prims/linker.rs Linker::meshes (line 459): Eswhoo's discs and
    // their trails, flat squares 25 to a corner, #464646 blended; one mesh an
    // element (their alphas differ).
    for (const auto& group : discs_) {
        for (const auto& disc : group.discs) {
            for (const auto& element : disc.elements) {
                if (element.alpha <= 0) continue;
                const auto corner = [&](float angle, float u, float v) {
                    const float a = element.spin + angle;
                    return std::array<float, 5>{element.at[0] + 25 * cosd(a), element.at[1], element.at[2] + 25 * sind(a), u, v};
                };
                const auto p0 = corner(90, 0, 1), p1 = corner(180, 1, 1), p2 = corner(270, 1, 0), p3 = corner(360, 0, 0);
                out.push_back(Mesh{blade_texture, {p0, p1, p2, p0, p2, p3},
                                   {70.0f / 255, 70.0f / 255, 70.0f / 255, float(element.alpha) / 255.0f}, false});
            }
        }
    }

    // rn fx/prims/knight.rs Knight::meshes breakers (line 335): four flat
    // squares flying out, #00FF00, blended.
    for (const auto& breaker : breakers_) {
        const auto p = passes(breaker.start_ms, now_ms);
        if (p == 0) continue;
        const int t = int(p - 1);
        for (std::size_t k = 0; k < 4; ++k) {
            const auto& slash = breaker.slashes[k];
            const int a = int(k) - 27 + t;
            const float alpha = group_c::slash_alpha(a);
            if (alpha <= 0) continue;
            const float distance = group_c::slash_distance(std::uint32_t(a));
            const Vec3 centre{breaker.from[0] + distance * cosd(slash.heading), breaker.from[1] + slash.height,
                              breaker.from[2] + distance * sind(slash.heading)};
            const float first = std::fmod(slash.heading + 45.0f, 360.0f);
            const auto corner = [&](int i, float u, float v) {
                const float angle = first + 90.0f * float(i);
                return std::array<float, 5>{centre[0] + 20 * cosd(angle), centre[1], centre[2] + 20 * sind(angle), u, v};
            };
            const auto c0 = corner(0, 0, 1), c1 = corner(1, 1, 1), c2 = corner(2, 1, 0), c3 = corner(3, 0, 0);
            out.push_back(Mesh{purple_slash, {c0, c1, c2, c0, c2, c3}, {0, 1, 0, alpha / 255.0f}, false});
        }
    }
}

void Group::squares(const Frame& frame, std::vector<Square>& out) const {
    right_ = frame.right;

    // rn fx/prims/souls.rs Souls::dots (line 158), drawn by fx/effects.rs
    // (line 7277): soft squares facing the camera, added on.
    for (const auto& lights : lights_) {
        const auto at = where(lights.unit, lights.at, frame.position_of);
        if (!at) continue;
        for (const auto& band : lights.bands) {
            if (band.alpha <= 0) continue;
            for (std::size_t index = 0; index < 3; ++index) {
                const Vec3& offset = band.dots[index];
                if (offset[1] <= 0.5f * band.size) continue;
                const Rgb tint = band.soul ? soul_blue : band.pink ? souls_pinks[*band.pink] : souls_blues[index];
                const float half = std::numbers::sqrt2_v<float> / 2 * band.size * 7; // DotDraw half x PIXELS_PER_UNIT
                out.push_back(rn_quad(dot_texture, {(*at)[0] + offset[0], (*at)[1] + offset[1], (*at)[2] + offset[2]},
                                      {{{-half, half}, {half, half}, {half, -half}, {-half, -half}}},
                                      {tint[0], tint[1], tint[2], band.alpha / 255.0f}, true));
            }
        }
    }

    // rn fx/prims/petals.rs Petals::draws (line 323) and quads (line 344):
    // the motes added on, the petals blended, upright squares.
    const auto petal_corners = [](float half) {
        const float side = half * 7;
        std::array<std::array<float, 2>, 4> corners{};
        const std::array<float, 4> angles{225, 315, 45, 135};
        for (std::size_t i = 0; i < 4; ++i) corners[i] = {side * cosd(angles[i]), side * sind(angles[i])};
        return corners;
    };
    for (const auto& lope : lopes_) {
        for (const auto& mote : lope.motes) {
            if (mote.alpha <= 0 || mote.height < mote.half * std::numbers::sqrt2_v<float> / 2) continue;
            out.push_back(rn_quad(dot_texture, {lope.at[0] + mote.x, lope.at[1] + mote.height, lope.at[2] + mote.z},
                                  petal_corners(mote.half), {1, 1, 1, float(mote.alpha) / 255.0f}, true));
        }
        for (const auto& petal : lope.petals) {
            if (petal.alpha <= 0) continue;
            out.push_back(rn_quad(petal_textures[petal.texture], {lope.at[0] + petal.x, lope.at[1] + petal.height, lope.at[2] + petal.z},
                                  petal_corners(petal.half), {1, 1, 1, float(petal.alpha) / 255.0f}, false));
        }
    }
}

body_glow::Glow Group::glow(std::uint32_t unit, double now_ms) const {
    using namespace body_glow;
    Glow out;
    if (!unit) return out;
    const auto tick = [&](double start_ms) -> std::optional<std::uint32_t> {
        const auto p = passes(start_ms, now_ms);
        if (p == 0) return std::nullopt;
        return p - 1;
    };
    bool found = false;
    const auto take = [&](std::uint32_t flags, std::optional<Rgb> rgb) {
        if (found) return;
        found = true;
        out.flags = flags;
        out.tint = rgb;
    };
    std::optional<Rgb> tint;

    // The order rn fx/effects.rs body_glow (line 6456) asks: songs, knight,
    // transcend, sniper; body_tint (line 6445) multiplies sniper's, songs',
    // transcend's.
    // rn fx/prims/songs.rs Songs::glow (line 517): Shrink, then the dances.
    for (const auto& b : shrinks_) {
        if (b.unit != unit) continue;
        if (const auto e = tick(b.start_ms); e && group_c::shrink_glow(*e)) take(additive, rgb8(0xFA, 0xFA, 0x64));
    }
    for (const auto& d : dances_) {
        if (d.unit != unit) continue;
        const auto e = tick(d.start_ms);
        if (!e) continue;
        // songs.rs dance_glow (line 220).
        if (*e >= 4 && *e <= 90) take(*e % 2 == 0 ? additive : 0u, *e % 2 == 0 ? rgb8(0xB6, 0x59, 0xFF) : Rgb{1, 1, 1});
    }
    // rn fx/prims/knight.rs Knight::glow (line 424): Xeno Slasher's caster.
    for (const auto& b : breakers_) {
        if (b.caster != unit) continue;
        if (const auto t = tick(b.start_ms); t && *t <= 10) take(additive, Rgb{0, 1, 0});
    }
    // rn fx/prims/transcend.rs Transcend::glow (line 247): Indulge.
    for (const auto& c : coloured_) {
        if (c.unit != unit || c.colour != Colour::indulge) continue;
        if (const auto e = tick(c.start_ms); e && *e >= 50 && *e <= 80) {
            const int level = 2 * (125 - int(*e));
            take(outline, rgb8(level, level, 250));
        }
    }
    // rn fx/prims/sniper.rs Coloured::at Link (line 227) and body_tint.
    for (const auto& c : coloured_) {
        if (c.unit != unit || c.colour != Colour::soul_change) continue;
        const auto e = tick(c.start_ms);
        if (!e) continue;
        if (*e >= 40 && *e <= 70) take(additive, rgb8(0xC8, 0x96, 0x32));
        if (*e >= 70) {
            if (!tint) tint = fade_back({0xC8, 0x96, 0x32}, *e - 70);
        }
    }
    // rn fx/prims/songs.rs Songs::body_tint (line 528): Close Confine, then
    // what the dances leave (dance_tint, line 225).
    std::optional<Rgb> songs_tint;
    for (const auto& b : confines_) {
        if (b.unit != unit || songs_tint) continue;
        if (const auto e = tick(b.start_ms); e && group_c::confine_tint(*e)) songs_tint = rgb8(0xFA, 0x32, 0x32);
    }
    for (const auto& d : dances_) {
        if (d.unit != unit || songs_tint) continue;
        const auto e = tick(d.start_ms);
        if (!e || *e <= 90) continue;
        const int drift = int(*e - 90) * 8;
        std::array<int, 3> c{};
        for (std::size_t i = 0; i < 3; ++i) c[i] = std::min(255, dance_violet[i] + drift);
        if (c != std::array<int, 3>{255, 255, 255}) songs_tint = rgb8(c[0], c[1], c[2]);
    }
    tint = mix(tint, songs_tint);
    out.tint = mix(out.tint, tint);
    // fx-rest: rn songs.rs shakes (line 539): Close Confine shakes the parts
    // on ticks 21 to 59.
    out.shaking = std::ranges::any_of(confines_, [&](const BodyPlay& b) {
        const auto e = tick(b.start_ms);
        return b.unit == unit && e && *e >= 21 && *e < confine_ticks;
    });
    return out;
}

} // namespace

namespace group_c {

std::array<float, 2> flight_direction(float dx, float dz) {
    // rn actor.rs step_rot (line 2194): atan2(dx, -dz) in degrees, 0..360.
    float rot = float(std::atan2(double(dx), -double(dz))) / 3.141592f * 180.0f;
    if (rot < 0) rot += 360;
    const float heading = std::trunc(rot);
    const float rad = (heading < 1 ? 0.0f : heading - 1) * std::numbers::pi_v<float> / 180;
    return {std::sin(rad), -std::cos(rad)};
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

float soul_alpha(std::uint32_t n) {
    // rn fx/prims/souls.rs soul_alpha (line 56).
    float alpha = 0;
    for (std::uint32_t each = 1; each <= n; ++each) {
        if (each < 10) alpha += 20;
        else if (each > 30) alpha = std::max(alpha - 3.0f, 0.0f);
    }
    return alpha;
}

std::array<int, 2> wander(int angle, int target, const std::function<std::uint32_t(std::uint32_t)>& rand) {
    // rn fx/prims/petals.rs wander (line 114); souls.rs Band::step (line 97).
    if (target > angle) {
        angle = std::min(angle + 3, 359);
        if (angle > target) target = angle == 0 ? 0 : int(rand(std::uint32_t(angle)));
    } else {
        angle = std::max(angle - 2, 0);
        if (angle <= target) target = 359 - (angle == 0 ? 0 : int(rand(std::uint32_t(angle))));
    }
    return {angle, target};
}

float ribbon_alpha(std::uint32_t n) {
    // rn fx/prims/sphere.rs ribbon_alpha (line 120).
    if (n == 0) return 0;
    if (n <= 25) return 2.0f * float(n);
    if (n <= 70) return 50;
    return std::max(50.0f - 2.0f * float(n - 70), 0.0f);
}

int mote_alpha(std::uint32_t n) {
    // rn fx/prims/petals.rs mote_alpha (line 93).
    int alpha = 0;
    for (std::uint32_t each = 1; each <= n; ++each) alpha = each < 30 ? alpha + 5 : std::max(alpha - 2, 0);
    return alpha;
}

int petal_alpha(std::uint32_t n) {
    // rn fx/prims/petals.rs petal_alpha (line 102).
    if (n == 0) return 0;
    if (n <= 25) return 2 * int(n);
    if (n <= 70) return 50;
    return std::max(50 - (int(n) - 70), 0);
}

float petal_height(std::uint32_t n) {
    // rn fx/prims/petals.rs petal_height (line 111).
    return n <= 90 ? 4.0f + 1.5f * sind(2.0f * float(n)) : 4.0f;
}

bool confine_tint(std::uint32_t e) {
    // rn fx/prims/songs.rs confine_tint (line 200): #FA3232 on the even ticks 22 to 58.
    return e >= 21 && e < confine_ticks && e % 2 == 0;
}

bool shrink_glow(std::uint32_t e) {
    // rn fx/prims/songs.rs shrink_glow (line 205): additive #FAFA64 on the even ticks 6 to 24.
    return e >= 6 && e <= 24 && e % 2 == 0;
}

float streak_travel(std::uint32_t k) {
    // rn fx/prims/songs.rs streak_travel (line 215).
    return 0.015f * float((k + 1) * (k + 2)) / 2.0f;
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

float tube_growth(std::uint32_t n) {
    // rn fx/prims/transcend.rs tube_growth (line 117).
    return n < 15 ? sind(6.0f * float(n)) : 1.0f;
}

float marionette_width(std::uint32_t n) {
    // rn fx/prims/transcend.rs marionette_width (line 99): 0.7 + 0.005 x the sum of sin(k) for k = 1..n.
    const double r = std::numbers::pi / 180;
    const double sum = std::sin(double(n) / 2 * r) * std::sin(double(n + 1) / 2 * r) / std::sin(0.5 * r);
    return 0.7f + 0.005f * float(sum);
}

float marionette_alpha(std::uint32_t n) {
    // rn fx/prims/transcend.rs marionette_alpha (line 106).
    return float(std::min<std::uint32_t>(n, 80));
}

float shadow_alpha(std::uint32_t n) {
    // rn fx/prims/transcend.rs shadow_alpha (line 111): 45 + the sum for i = 1..n
    // of 2 when i mod 10 < 5, else -2; whole decades add nothing.
    const std::uint32_t r = (n + 1) % 10; // i = 0..n, then the i = 0 term (+2) taken off
    const int sum = 2 * int(std::min<std::uint32_t>(r, 5)) - 2 * int(r > 5 ? r - 5 : 0) - 2;
    return 45.0f + float(sum);
}

float elbow_alpha(std::uint32_t e) {
    // rn fx/prims/sniper.rs line_alpha (line 140), rates 8 and 4.
    if (e >= 1 && e <= 5) return 8.0f * float(e);
    if (e >= 6 && e <= 14) return 40.0f - 4.0f * float(e - 5);
    return 0;
}

float chevron_alpha(std::uint32_t n) {
    // rn fx/prims/spears.rs chevron_alpha (line 52).
    if (n >= 1 && n <= 15) return 13.0f * float(n);
    if (n >= 16 && n <= 20) return 195;
    if (n >= 21 && n <= 85) return std::max(195.0f - 3.0f * float(n - 20), 0.0f);
    return 0;
}

namespace {
Vec3 orbit_at(std::uint32_t age, std::uint32_t turn) {
    // rn fx/prims/spears.rs orbit_at (line 84).
    const float radius = std::trunc(5.0f + 0.05f * float(age));
    return {radius * sind(float(6 * turn)), 25, radius * cosd(float(6 * turn))};
}
} // namespace

Vec3 orbit(std::uint32_t age) { return orbit_at(age, age % 60); }           // spears.rs orbit (line 74)
Vec3 orbit_back(std::uint32_t age) { return orbit_at(age, 60 - age % 60); } // spears.rs orbit_back (line 79)

float slash_distance(std::uint32_t a) {
    // rn fx/prims/knight.rs slash_distance (line 147).
    float speed = 0.8f, distance = 0.8f;
    for (std::uint32_t age = 2; age <= a; ++age) {
        speed *= age <= 10 ? 1.02f : 1.04f;
        distance += speed;
    }
    return distance;
}

float slash_alpha(int a) {
    // rn fx/prims/knight.rs slash_alpha (line 157).
    if (a >= 2 && a <= 10) return 10.0f * float(a - 1);
    if (a >= 11 && a <= 28) return std::max(90.0f - 5.0f * float(a - 10), 0.0f);
    return 0;
}

Disc make_disc(Vec3 from, int sense) {
    // rn fx/prims/linker.rs Disc::new (line 164): the elements 10 over the feet.
    Disc disc;
    disc.sense = sense;
    disc.home = from;
    for (std::size_t k = 0; k < 4; ++k) disc.elements[k] = {{from[0], from[1] + 10, from[2]}, float(k), 0, false};
    return disc;
}

void disc_step(Disc& disc, std::optional<Vec3> target) {
    // rn fx/prims/linker.rs Disc::step (line 182).
    const auto wrap = [](int degrees) { return ((degrees % 360) + 360) % 360; };
    const int turn = disc.sense == 0 ? -1 : 1;
    const auto steer = [&](int want) { // Disc::steer (line 175)
        if (disc.heading < want - 3 || disc.heading > want + 3) disc.heading = wrap(disc.heading + 5 * turn);
    };
    const int n = ++disc.age;
    if (!target && disc.state != DiscState::fading) {
        disc.state = DiscState::home;
        if (n == 1) return;
    }
    const Vec3 blade = disc.elements[0].at;
    disc.elements[0].spin = std::fmod(disc.elements[0].spin + 30.0f, 360.0f);
    if (n == 1) {
        if (target) {
            disc.heading = bearing((*target)[0] - disc.home[0], (*target)[2] - disc.home[2]);
            disc.heading = wrap(disc.heading + (disc.sense == 0 ? 90 : -90));
        }
    } else if (n <= 20) {
        disc.elements[0].alpha = std::min(disc.elements[0].alpha + 15, 250);
    } else if (n > 140 && disc.state == DiscState::homing) {
        disc.state = DiscState::fading;
    }
    if (n > 5) {
        if (disc.state == DiscState::homing && target) {
            steer(bearing((*target)[0] - blade[0], (*target)[2] - blade[2]));
        } else if (disc.state == DiscState::fading) {
            for (auto& element : disc.elements) {
                element.alpha -= 5;
                if (element.alpha < 0) {
                    element.alpha = 0;
                    element.dead = true;
                }
            }
            disc.heading = wrap(disc.heading + turn);
        } else if (disc.state == DiscState::home) {
            steer(bearing(disc.home[0] - blade[0], disc.home[2] - blade[2]));
            if (n > 50) disc.state = DiscState::fading;
        }
    }
    disc.elements[0].at[0] += 2.0f * cosd(float(disc.heading));
    disc.elements[0].at[2] += 2.0f * sind(float(disc.heading));
    if (n % 3 == 0) {
        for (std::size_t k = 3; k >= 1; --k) {
            const DiscElement before = disc.elements[k - 1];
            if (disc.elements[k].dead) continue;
            disc.elements[k] = DiscElement{before.at, before.spin, int(std::floor(0.8f * float(before.alpha))), false};
        }
    }
}

} // namespace group_c

std::unique_ptr<Prim> make_group_c() { return std::make_unique<Group>(nullptr); }

std::unique_ptr<Prim> make_group_c(std::function<std::uint32_t(std::uint32_t)> advance_rand) {
    return std::make_unique<Group>(std::move(advance_rand));
}

void group_c_forget_status(Prim& prim, std::uint32_t unit, std::uint16_t status) {
    prim.forget_status(unit, status, 0);
}

} // namespace fx_proc
