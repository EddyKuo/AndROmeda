#include "effects/fx_prims/group_a.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>
#include <optional>
#include <vector>

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
// Effect IDs and their starts: rn fx/effects.rs show() and aimed().

namespace fx_proc {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }

// rn fx/effects.rs consts (lines 2763-3122).
enum : int {
    hit_line = 330,       // HIT_LINE (line 3118)
    hit_line_turn = 429,  // HIT_LINE_TURN (line 2886)
    hit_line_down = 431,  // HIT_LINE_DOWN (line 2888)
    storm_kick = 435,     // STORM_KICK (line 3121)
    chemical = 439,       // CHEMICAL (line 3122)
    run_start = 442,      // RUN_START (line 2889)
    run_status = 443,     // RUN_STATUS (line 2890)
    hurricane_rage = 460, // HURRICANE_RAGE (line 2901)
    seven_wind = 461,     // SEVEN_WIND (line 2898)
    red_hit = 548,        // RED_HIT (line 3098)
    piercing_lines = 623, // PIERCING_LINES (line 3089)
    ground_shake = 894,   // GROUND_SHAKE (line 2763)
    quake_body = 458,     // QUAKE_BODY (line 3100), fx-rest
    spined_body = 466,    // SPINED_BODY (line 3102), fx-rest
    spined_fast = 414,    // EF_SPINEDBODY, client batch 11 (open-midgard, see swing_glow)
    cloaking = 744,       // CLOAKING (line 3096), fx-rest
};

// fx-rest: rn fx/effects.rs RUN_STATUS_EFST, the status Running's 443 stands for (effects.txt line 5479: status 133 443).
constexpr std::uint32_t run_efst = 133;
// rn fx/effects.rs forget_status (line 6385): Camouflage, Stealth Field,
// Elemental Veil or Shadow Form going off uncloaks.
constexpr std::array<std::uint32_t, 4> cloak_efsts{360, 379, 1301, 394};
constexpr std::uint32_t spin_ticks = 48; // brawl.rs SPIN_TICKS (line 60)

// rn fx/prims/brawl.rs and kicks.rs textures.
constexpr const char* white = "data/texture/effect/white02.bmp";       // brawl.rs WHITE (kicks.rs LINE)
constexpr const char* storm = "data/texture/effect/storm2.tga";        // brawl.rs STORM
constexpr const char* cloud = "data/texture/effect/cloud11.tga";       // sniper.rs CLOUD
constexpr const char* strip = "data/texture/effect/line3.tga";         // brawl.rs STRIP
constexpr const char* gold_strip = "data/texture/effect/line3y.tga";   // brawl.rs GOLD_STRIP
constexpr const char* blast = "data/texture/effect/explosive_1_128.bmp"; // brawl.rs BLAST
constexpr const char* fin_texture = "data/texture/effect/magic_blue.tga"; // kicks.rs FIN
constexpr const char* foot_left = "data/texture/effect/foot_l2.tga";   // kicks.rs FOOT_LEFT
constexpr const char* foot_right = "data/texture/effect/foot_r2.tga";  // kicks.rs FOOT_RIGHT

using Vertex = std::array<float, 5>;
using Color = std::array<float, 4>;
using Rand = std::function<std::uint32_t(std::uint32_t)>;

Vertex vertex(Vec3 p, float u, float v) { return {p[0], p[1], p[2], u, v}; }

// Appends triangles to the mesh of the same picture, colour and blend made
// since `first`, or a new one (rustnarok tints per vertex; ours per mesh).
void add(std::vector<Mesh>& out, std::size_t first, const char* texture, Color color, bool additive,
         const std::vector<Vertex>& corners) {
    if (corners.empty()) return;
    for (std::size_t i = first; i < out.size(); ++i) {
        if (out[i].texture == texture && out[i].color == color && out[i].additive == additive) {
            out[i].corners.insert(out[i].corners.end(), corners.begin(), corners.end());
            return;
        }
    }
    out.push_back(Mesh{texture, corners, color, additive});
}

// ---- Storm Blast's hopping lines (330) -------------------------------------
// rn fx/prims/brawl.rs Hop (line 139), HOP_PRIMS / HOP_SEGMENTS / HOP_TUBE (line 49).
constexpr std::uint32_t hop_prims = 4;
constexpr int hop_segments = 20;
constexpr float hop_tube = 0.1f;

struct Hop {
    std::uint32_t made = 0;
    int delay = 0;
    float alpha = 0, heading = 0, radius = 0;
    Vec3 centre{};

    // rn brawl.rs Hop::age (line 167).
    int age(std::uint32_t t) const { return delay + int(t) - int(made) + 1; }
    // rn brawl.rs Hop::alpha_at (line 172).
    float alpha_at(int e) const { return std::max(0.0f, alpha - 5.0f * float(std::max(e - 35, 0))); }
    // rn brawl.rs Hop::point (line 177).
    Vec3 point(float f, std::uint32_t hops) const {
        const float r = radius;
        float d = 0;
        for (std::uint32_t i = 0; i < hops; ++i) d += 2 * r * std::pow(0.7f, float(i));
        const float scale = r * std::pow(0.7f, float(hops));
        d += scale * f / 90;
        const float up = 1.5f * scale * sind(f);
        return {centre[0] + cosd(heading) * d, centre[1] + up, centre[2] + sind(heading) * d};
    }
};

struct Segment {
    int j;
    Vec3 a, b;
    float alpha;
};

// rn brawl.rs Hop::segments (line 188).
std::vector<Segment> segments(const Hop& hop, int e) {
    const float alpha = hop.alpha_at(e);
    std::array<Vec3, hop_segments + 1> history{};
    for (int j = 0; j <= hop_segments; ++j) {
        const auto [f, hops] = group_a::hop_state(e - std::max(j - 1, 0));
        history[std::size_t(j)] = hop.point(f, hops);
    }
    std::vector<Segment> out;
    for (int j = 0; j < hop_segments; ++j) {
        if (alpha - 5.0f * float(j) > 0 && history[std::size_t(j)] != history[std::size_t(j + 1)])
            out.push_back({j, history[std::size_t(j)], history[std::size_t(j + 1)], alpha - 5.0f * float(j)});
    }
    return out;
}

// rn brawl.rs Hop::tube (line 203): a 3-sided tube of radius 0.1.
std::vector<Vertex> hop_tube_corners(Vec3 a, Vec3 b) {
    const float psi = std::fmod(float(group_a::bearing(a[0] - b[0], a[2] - b[2])) + 90.0f, 360.0f);
    const float sin = sind(psi), cos = cosd(psi);
    const auto at = [&](Vec3 end, float angle) {
        const float s = sind(angle), c = cosd(angle);
        return Vec3{end[0] + hop_tube * c * cos, end[1] + hop_tube * s, end[2] + hop_tube * c * sin};
    };
    std::vector<Vertex> out;
    for (const float angle : {120.0f, 240.0f, 360.0f}) {
        const Vertex p = vertex(at(a, angle - 120), 0, 1), q = vertex(at(a, angle), 1, 1), r = vertex(at(b, angle), 1, 0),
                     s = vertex(at(b, angle - 120), 0, 0);
        out.insert(out.end(), {p, q, r, p, r, s});
    }
    return out;
}

struct Hops {
    double start_ms;
    std::vector<Hop> bands;
};

// ---- the Hit Lines (429, 431) -----------------------------------------------
// rn fx/prims/kicks.rs Kind (line 36), Line (line 62), Hit (line 73).
enum class Kick { turn, down };
constexpr std::uint32_t line_life = 200; // kicks.rs LINE_LIFE
constexpr float tube_up = 5;             // kicks.rs TUBE_UP

// rn kicks.rs Kind::ticks (line 44) and Kind::tube (line 53).
std::pair<std::uint32_t, std::uint32_t> kick_ticks(Kick kind) { return kind == Kick::turn ? std::pair{6u, 9u} : std::pair{0u, 4u}; }
std::pair<float, std::size_t> kick_tube(Kick kind) { return kind == Kick::turn ? std::pair{0.05f, std::size_t(4)} : std::pair{0.07f, std::size_t(4)}; }

struct Line {
    int age = 0, alpha = 0, start_alpha = 0;
    float phi = 0, reach = 0, k = 0, theta = 0;
    std::vector<float> history;

    // rn kicks.rs Line::new (line 154), Turn and Down (no attacker).
    static Line make(Kick kind, const Rand& rand) {
        Line line;
        line.age = kind == Kick::turn ? -int(rand(31)) : -30 - int(rand(41));
        line.alpha = line.start_alpha = 125 + int(rand(121));
        line.phi = float(rand(360));
        line.reach = 6.0f + float(rand(6));
        line.k = (kind == Kick::down ? 0.6f : 0.8f) + 0.1f * float(rand(7));
        line.history.assign(kick_tube(kind).second + 1, 0.0f);
        return line;
    }

    // rn kicks.rs Line::step (line 174).
    void step() {
        ++age;
        if (age <= 0) return;
        alpha = group_a::line_alpha(start_alpha, std::uint32_t(age));
        theta = std::min(theta + 6.0f, 180.0f);
        history[0] = theta;
        for (std::size_t i = history.size() - 1; i >= 1; --i) history[i] = history[i - 1];
    }

    // rn kicks.rs Line::point (line 189).
    Vec3 point(Vec3 anchor, float t) const {
        const float along = t <= 0 ? 0 : t / 90;
        return {anchor[0] + along * reach * cosd(phi), anchor[1] + reach * k * sind(t), anchor[2] + along * reach * sind(phi)};
    }
};

// rn kicks.rs tube (line 239): a ring of three quads radius out, 5 up.
std::vector<Vertex> kick_tube_corners(Vec3 a, Vec3 b, float radius) {
    float psi = std::fmod(float(group_a::bearing(a[0] - b[0], a[2] - b[2])) + 90.0f, 360.0f);
    if (psi < 0) psi += 360;
    const float psi_sin = sind(psi), psi_cos = cosd(psi);
    const auto ring = [&](float angle) { return Vec3{radius * cosd(angle) * psi_cos, tube_up - radius * sind(angle), radius * cosd(angle) * psi_sin}; };
    const auto at = [](Vec3 p, Vec3 o, float u, float v) { return vertex({p[0] + o[0], p[1] + o[1], p[2] + o[2]}, u, v); };
    std::vector<Vertex> out;
    for (const auto [previous, angle] : {std::pair{0.0f, 120.0f}, std::pair{120.0f, 240.0f}, std::pair{240.0f, 360.0f}}) {
        const Vec3 p0 = ring(previous), p1 = ring(angle);
        const Vertex q0 = at(a, p1, 0, 1), q1 = at(b, p1, 1, 1), q2 = at(b, p0, 1, 0), q3 = at(a, p0, 0, 0);
        out.insert(out.end(), {q0, q1, q2, q0, q2, q3});
    }
    return out;
}

struct Hit {
    Kick kind;
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
    std::vector<Line> lines;
    // rustnarok makes each prim's four lines on its tick with rand; here all
    // of them are drawn at the start (same order) and taken on their ticks.
    std::vector<Line> waiting;
};

// ---- Running (442, 443): the footprints and the stop's fins -----------------
// rn fx/prims/kicks.rs Fin (line 86), Run (line 106), Footprint (line 116).
constexpr std::uint32_t fin_life = 100;   // kicks.rs FIN_LIFE
constexpr std::uint32_t run_life = 9999;  // kicks.rs RUN_LIFE
constexpr std::uint32_t print_life = 340; // kicks.rs PRINT_LIFE
constexpr float print_radius = 0.9f * 6.0f;
constexpr float print_up = 0.2f;

struct Fin {
    std::uint32_t age = 0;
    int alpha = 0;
    float height = 0, inner = 1, length = 2, turn = 0;

    // rn kicks.rs Fin::step (line 208), the first mode.
    void step() {
        ++age;
        inner += 1;
        length += 1;
        if (height < 2) height += 0.2f;
        if (age <= 5) alpha += 5;
        if (inner > 10) alpha -= 2;
    }
};

struct Fins {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    std::vector<Fin> fins;
    std::uint32_t done = 0;
};

struct Run {
    std::uint32_t unit;
    double start_ms;
    std::uint32_t c = 0;
    std::optional<Vec3> last;
    std::uint32_t done = 0;
};

struct Footprint {
    int effect;
    Vec3 at;
    float heading;
    double start_ms;
};

// ---- the tornados (435, 460, 461) -------------------------------------------
// rn fx/prims/brawl.rs Tornado (line 288), Funnel (line 309), Wisp (line 318).
constexpr std::array<float, 10> squares_radius{40, 36, 32.4f, 29.2f, 26.4f, 24, 22, 20.4f, 19.2f, 18.4f}; // SQUARES
constexpr std::uint32_t tornado_last = 99;
constexpr std::uint32_t wisp_last = 60;

struct Wisp {
    float height, turn, radius, lean;
};

enum class Funnel { windmill, seven, hurricane };

struct Tornado {
    Funnel kind;
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    float first = 0;
    std::vector<float> turns; // the turn after each tick, drawn at the start (rustnarok draws one a tick in advance)
    std::vector<Wisp> wisps;

    // rn brawl.rs Tornado::last (line 366): 99, Hurricane Rage's funnel life 100 less one.
    std::uint32_t last() const { return kind == Funnel::hurricane ? 100 - 1 : tornado_last; }
    // rn brawl.rs Tornado::turn_at (line 371).
    float turn_at(std::uint32_t a) const {
        if (a >= 1 && a - 1 < turns.size()) return turns[a - 1];
        return turns.empty() ? first : turns.back();
    }
};

// rn brawl.rs Tornado::square (line 355): square i, a tilted quad i 5 under the top.
std::vector<Vertex> tornado_square(Vec3 at, std::size_t i, float turn) {
    const float height = 50.0f - 5.0f * float(i);
    const auto corner = [&](float quarter, float rise, float u, float v) {
        const float angle = 45.0f * float(i) + turn + 90.0f * quarter;
        return vertex({at[0] + squares_radius[i] * cosd(angle), at[1] + height + rise, at[2] + squares_radius[i] * sind(angle)}, u, v);
    };
    const Vertex a = corner(0, 1, 0, 1), b = corner(1, 1, 1, 1), c = corner(2, 0, 1, 0), d = corner(3, 0, 0, 0);
    return {a, b, c, a, c, d};
}

// rn fx/prims/sniper.rs arc_ribbon (line 180): a band round an arc, leaning out.
std::vector<Vertex> arc_ribbon(Vec3 at, float height, float turn, float radius, float lean, float span) {
    const float step = std::floor(span / 21);
    const auto points = std::size_t(std::ceil(span / step));
    const float lean_sin = sind(lean), lean_cos = cosd(lean);
    const auto base = [&](std::size_t i) {
        const float angle = std::fmod(turn + float(i) * step, 360.0f);
        const float sin = sind(angle), cos = cosd(angle);
        return std::pair{Vec3{at[0] + radius * cos, at[1] + height, at[2] + radius * sin},
                         Vec3{at[0] + (lean_cos + radius) * cos, at[1] + height + lean_sin, at[2] + (lean_cos + radius) * sin}};
    };
    std::vector<Vertex> out;
    for (std::size_t i = 1; i < points; ++i) {
        // Only 21 points exist: from the 21st on a quad runs from point 19 to point i.
        const std::size_t first = i >= 21 ? 19 : i - 1, j = first;
        const auto [foot0, top0] = base(first);
        const auto [foot1, top1] = base(i);
        const float u0 = float(j) / 21, u1 = float(j + 1) / 21;
        const Vertex a = vertex(foot0, u0, 1), b = vertex(foot1, u1, 1), c = vertex(top1, u1, 0), d = vertex(top0, u0, 0);
        out.insert(out.end(), {a, b, c, a, c, d});
    }
    return out;
}

// ---- Dark Illusion's and Piercing Shot's lines (439, 623) ------------------
// rn fx/prims/brawl.rs Strip (line 380), LineKind (line 385), Lines (line 411).
constexpr std::size_t strip_prims = 8;
constexpr std::uint32_t strip_last = 49; // STRIP_LAST
constexpr std::uint32_t gold_last = 119; // GOLD_LAST
constexpr std::array<std::array<float, 3>, 3> shot_tints{{{225.0f / 255, 1, 225.0f / 255}, {205.0f / 255, 1, 205.0f / 255}, {185.0f / 255, 1, 185.0f / 255}}};
constexpr std::array<std::array<float, 3>, 3> strip_tints{{{225.0f / 255, 225.0f / 255, 1}, {205.0f / 255, 205.0f / 255, 1}, {185.0f / 255, 185.0f / 255, 1}}};

struct Strip {
    float side, phase, half, length;
    std::size_t colour;
    float speed, growth;
    // rn brawl.rs Strip::at (line 451).
    float at(std::uint32_t a) const {
        return std::fmod(phase + speed * float(a) + growth * float(a * (a + 1)) / 2, 200.0f);
    }
};

struct Lines {
    bool shot; // Piercing Shot's (LineKind::Shot, "fast") or Dark Illusion's (Pale)
    double start_ms;
    Vec3 from;
    float heading;
    std::vector<Strip> strips;
    std::uint32_t last() const { return shot ? gold_last : strip_last; }
};

// ---- Hesperus Lit's disc (894) and the red flash (548) ---------------------
// rn fx/prims/brawl.rs Disc (line 464), BLUE_DISC (line 30), Marked (line 497).
constexpr Color blue_disc_rgb{5.0f / 255, 5.0f / 255, 1, 0};
constexpr float blue_disc_rise = 6;
constexpr std::uint32_t blue_disc_last = 69;

struct Disc {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    bool gone = false; // lost its unit
};

struct Marked {
    std::uint32_t unit;
    double start_ms;
};

// fx-rest: rn brawl.rs Shake (line 816), Cloak (line 667), Spin (line 505).
struct Shake {
    std::uint32_t unit;
    double start_ms;
    std::uint32_t first, last;
};
struct Cloak {
    std::uint32_t unit;
    double start_ms;
    std::optional<double> ended;
};

class Group final : public Prim {
public:
    bool handles(int id) const override {
        switch (id) {
        case hit_line: case hit_line_turn: case hit_line_down: case storm_kick: case chemical: case run_start:
        case run_status: case hurricane_rage: case seven_wind: case red_hit: case piercing_lines: case ground_shake:
        case quake_body: case spined_body: case spined_fast: case cloaking:
            return true;
        default: return false;
        }
    }

    void start(const Start& s, const Rand& rand) override {
        switch (s.id) {
        case hit_line: hops(s, rand); break;                                     // effects.rs line 4423, brawl.rs hops
        case hit_line_turn: case hit_line_down: hit(s, rand); break;              // line 4599, kicks.rs hit
        case storm_kick:                                                          // line 4432, brawl.rs windmill (line 609)
            tornado(Funnel::windmill, s, rand);
            spins_.push_back({s.unit, s.now_ms});                                 // brawl.rs caster_spin (line 615), fx-rest
            break;
        case quake_body: shakes_.push_back({s.unit, s.now_ms, 0, 34}); break;    // line 4838, brawl.rs shake, fx-rest
        case spined_body: swings_.push_back({s.unit, s.now_ms}); break;          // line 4851, brawl.rs swing (line 839), fx-rest
        case spined_fast: fast_swings_.push_back({s.unit, s.now_ms}); break;      // client batch 11
        case cloaking:                                                            // line 4442: Target::Status only, brawl.rs cloak (line 667)
            if (s.status) {
                std::erase_if(cloaks_, [&](const Cloak& c) { return c.unit == s.unit; });
                cloaks_.push_back({s.unit, s.now_ms, std::nullopt});
            }
            break;
        case seven_wind:                                                          // line 4476, brawl.rs seven_wind (line 625)
            std::erase_if(tornados_, [&](const Tornado& t) { return t.kind == Funnel::seven && t.unit == s.unit; });
            tornado(Funnel::seven, s, rand);
            break;
        case hurricane_rage: {                                                    // line 4464, brawl.rs hurricane (line 634)
            const bool running = std::ranges::any_of(tornados_, [&](const Tornado& t) {
                return t.kind == Funnel::hurricane && t.unit == s.unit && passes(t.start_ms, s.now_ms) <= t.last() + 1;
            });
            if (!running) tornado(Funnel::hurricane, s, rand);
            break;
        }
        case chemical: case piercing_lines: lines(s, rand); break;               // aimed() lines 5971, 5725
        case run_start:                                                           // line 4604
            if (std::ranges::find(running_, s.unit) != running_.end()) {
                // kicks.rs stop (line 265): two prims of four fins. The unit
                // stays running until Running's status goes off (effects.rs
                // line 6374, forget_status below; fx-rest).
                Fins fins{s.unit, s.at, s.now_ms, {}, 0};
                for (const float prim : {0.0f, 45.0f})
                    for (int k = 0; k < 4; ++k) fins.fins.push_back(Fin{0, 0, 0, 1, 2, 90.0f * float(k) + prim});
                fins_.push_back(std::move(fins));
            } else if (std::ranges::none_of(runs_, [&](const Run& r) { return r.unit == s.unit; })) {
                runs_.push_back(Run{s.unit, s.now_ms, 0, std::nullopt, 0}); // kicks.rs run (line 344)
            }
            break;
        case run_status:                                                          // line 4617, kicks.rs status (line 335)
            std::erase(running_, s.unit);
            std::erase_if(runs_, [&](const Run& r) { return r.unit == s.unit; });
            running_.push_back(s.unit);
            break;
        case red_hit: reds_.push_back({s.unit, s.now_ms}); break;                 // line 4840, brawl.rs red (line 829)
        case ground_shake: discs_.push_back({s.unit, s.at, s.now_ms, false}); break;      // line 4702, brawl.rs disc (line 692)
        default: break;
        }
    }

    void advance(double now_ms, const PositionOf& position_of) override {
        const auto feet = [&](std::uint32_t unit) -> std::optional<Vec3> {
            if (unit == 0 || !position_of) return std::nullopt;
            return position_of(unit);
        };
        // rn kicks.rs Kicks::advance (line 278).
        for (auto& hit : hits_) {
            if (const auto at = feet(hit.unit)) hit.at = *at;
            const auto [first, last] = kick_ticks(hit.kind);
            while (hit.done < std::min(passes(hit.start_ms, now_ms), line_life)) {
                if (hit.done >= first && hit.done <= last) {
                    const auto from = std::size_t(hit.done - first) * 4;
                    for (std::size_t i = 0; i < 4; ++i) hit.lines.push_back(hit.waiting[from + i]);
                }
                for (auto& line : hit.lines) line.step();
                ++hit.done;
            }
        }
        std::erase_if(hits_, [&](const Hit& hit) { return passes(hit.start_ms, now_ms) > line_life; });
        for (auto& run : runs_) {
            while (run.done < std::min(passes(run.start_ms, now_ms), run_life)) {
                const auto e = run.done;
                ++run.done;
                ++run.c;
                if (run.c == 7 || run.c == 14) {
                    const auto place = feet(run.unit);
                    if (place && run.last && *place != *run.last && e > 7) {
                        float heading = std::fmod(float(group_a::bearing((*place)[0] - (*run.last)[0], (*place)[2] - (*run.last)[2])) + 135.0f, 360.0f);
                        if (heading < 0) heading += 360;
                        prints_.push_back({run.c == 7 ? 447 : 448, *place, heading, now_ms});
                    }
                    if (place) run.last = place;
                    if (run.c == 14) run.c = 1;
                }
            }
        }
        std::erase_if(runs_, [&](const Run& run) { return passes(run.start_ms, now_ms) > run_life; });
        std::erase_if(prints_, [&](const Footprint& print) { return passes(print.start_ms, now_ms) > print_life; });
        for (auto& fins : fins_) {
            if (fins.unit != 0) {
                if (const auto at = feet(fins.unit)) fins.at = *at;
                else fins.done = fin_life + 1; // lost its unit
            }
            while (fins.done < std::min(passes(fins.start_ms, now_ms), fin_life)) {
                ++fins.done;
                for (auto& fin : fins.fins) fin.step();
            }
        }
        std::erase_if(fins_, [&](const Fins& fins) { return fins.done > fin_life || passes(fins.start_ms, now_ms) > fin_life; });
        // rn brawl.rs Brawl::advance (line 859).
        for (auto& disc : discs_) {
            if (disc.unit == 0) continue;
            if (const auto at = feet(disc.unit)) disc.at = *at;
            else disc.gone = true;
        }
        std::erase_if(discs_, [&](const Disc& disc) { return disc.gone || passes(disc.start_ms, now_ms) > blue_disc_last + 1; });
        std::erase_if(hops_, [&](const Hops& hops) { return passes(hops.start_ms, now_ms) > 100; });
        std::erase_if(tornados_, [&](const Tornado& t) { return passes(t.start_ms, now_ms) > t.last() + 1; });
        std::erase_if(lines_, [&](const Lines& lines) { return passes(lines.start_ms, now_ms) > lines.last() + 1; });
        std::erase_if(reds_, [&](const Marked& red) { return passes(red.start_ms, now_ms) > 17; });
        // fx-rest: brawl.rs advance (lines 884-891).
        std::erase_if(spins_, [&](const Marked& spin) { return passes(spin.start_ms, now_ms) > spin_ticks + 1; });
        std::erase_if(shakes_, [&](const Shake& shake) { return passes(shake.start_ms, now_ms) > shake.last + 1; });
        std::erase_if(swings_, [&](const Marked& swing) { return passes(swing.start_ms, now_ms) > 50; });
        std::erase_if(fast_swings_, [&](const Marked& swing) { return passes(swing.start_ms, now_ms) > 18; });
        std::erase_if(cloaks_, [&](const Cloak& cloak) {
            return (cloak.ended && passes(*cloak.ended, now_ms) > 26) || (cloak.unit && !feet(cloak.unit));
        });
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        const double now = frame.now_ms;
        // rn brawl.rs Brawl::meshes (line 965): Storm Blast's tubes.
        for (const auto& hops : hops_) {
            const auto p = passes(hops.start_ms, now);
            if (p == 0) continue;
            const auto first = out.size();
            for (const auto& hop : hops.bands) {
                const int e = hop.age(p - 1);
                if (e < 1) continue;
                for (const auto& seg : segments(hop, e))
                    add(out, first, white, {1, 200.0f / 255, float(7 * seg.j + 10) / 255, seg.alpha / 255}, true, hop_tube_corners(seg.a, seg.b));
            }
        }
        // The tornados and their wisps.
        for (const auto& t : tornados_) {
            const auto p = passes(t.start_ms, now);
            if (p == 0) continue;
            const auto a = p;
            if (a <= t.last()) {
                const float turn = t.turn_at(a);
                const float alpha = group_a::tornado_alpha(a);
                std::array<float, 3> rgb{50.0f / 255, 50.0f / 255, 1};
                if (t.kind == Funnel::hurricane) rgb = {1, 1, 1};
                if (t.kind == Funnel::seven) rgb = {130.0f / 255, 130.0f / 255, 1};
                std::vector<Vertex> corners;
                for (std::size_t i = 0; i < squares_radius.size(); ++i) {
                    const auto square = tornado_square(t.at, i, turn);
                    corners.insert(corners.end(), square.begin(), square.end());
                }
                // Seven Wind's and Hurricane Rage's squares are blended, not added on.
                out.push_back(Mesh{storm, std::move(corners), {rgb[0], rgb[1], rgb[2], alpha / 255}, t.kind == Funnel::windmill});
            }
            if (a <= wisp_last) {
                for (const auto& wisp : t.wisps) {
                    const float turn = std::fmod(wisp.turn + 5.0f * float(a), 360.0f);
                    const float radius = wisp.radius + 0.1f * float(a > 12 ? a - 12 : 0);
                    const float span = std::min(30.0f + 3.0f * float(a), 180.0f);
                    out.push_back(Mesh{cloud, arc_ribbon(t.at, wisp.height, turn, radius, wisp.lean, span), {1, 1, 1, group_a::wisp_alpha(a) / 255}, true});
                }
            }
        }
        // rn kicks.rs print_meshes (line 357): each print twice, blended.
        for (const auto& print : prints_) {
            const int alpha = group_a::print_alpha(passes(print.start_ms, now));
            if (alpha <= 0) continue;
            const auto corner = [&](int j, float u, float v) {
                const float angle = print.heading + 90.0f * float(j);
                return vertex({print.at[0] + print_radius * cosd(angle), print.at[1] + print_up, print.at[2] + print_radius * sind(angle)}, u, v);
            };
            const Vertex a = corner(0, 0, 1), b = corner(1, 1, 1), c = corner(2, 1, 0), d = corner(3, 0, 0);
            out.push_back(Mesh{print.effect == 448 ? foot_right : foot_left, {a, b, c, a, c, d, a, b, c, a, c, d}, {1, 1, 1, float(alpha) / 255}, false});
        }
        // rn kicks.rs hit_meshes (line 385): grey tubes with a blue glow, added on.
        for (const auto& hit : hits_) {
            const auto first = out.size();
            const float w = kick_tube(hit.kind).first;
            for (const auto& line : hit.lines) {
                if (line.age <= 0 || line.alpha <= 0) continue;
                for (std::size_t j = 0; j + 1 < line.history.size(); ++j) {
                    const float a = line.history[j], b = line.history[j + 1];
                    if (a == b) continue;
                    const Vec3 pa = line.point(hit.at, a), pb = line.point(hit.at, b);
                    const float alpha = float(line.alpha) - 10.0f * float(j);
                    const float grey = (105.0f + 30.0f * float(j)) / 255;
                    if (alpha > 0) add(out, first, white, {grey, grey, grey, alpha / 255}, true, kick_tube_corners(pa, pb, w));
                    const float glow = std::floor(alpha / 2);
                    if (glow > 0) add(out, first, white, {0, 0, 1, glow / 255}, true, kick_tube_corners(pa, pb, 4 * w));
                }
            }
        }
        // rn kicks.rs fin_meshes (line 412): three copies a fin 1 degree apart.
        for (const auto& fins : fins_) {
            const auto first = out.size();
            const Vec3 feet = fins.at;
            for (const auto& fin : fins.fins) {
                if (fin.alpha <= 0) continue;
                constexpr std::array<std::pair<float, float>, 3> passes_look{{{0.1f, 0.4f}, {0.2f, 1.0f}, {0.1f, 0.4f}}};
                for (int pass = 0; pass < 3; ++pass) {
                    const auto [rise, tip] = passes_look[std::size_t(pass)];
                    float angle = std::fmod(fin.turn - 1.0f + float(pass), 360.0f);
                    if (angle < 0) angle += 360;
                    const float alpha = (pass == 1 ? float(fin.alpha) : std::floor(float(fin.alpha) / 3)) / 255;
                    const float outer = fin.inner + fin.length;
                    const auto point = [&](float reach, float up, float u, float v) {
                        return vertex({feet[0] + reach * cosd(angle), feet[1] + up, feet[2] + reach * sind(angle)}, u, v);
                    };
                    const Vertex p0 = point(fin.inner, 0, 0, 1), p1 = point(fin.inner, rise * fin.height, 1, 1),
                                 p2 = point(outer, 0, 1, 0), p3 = point(outer, tip * fin.height, 0, 0);
                    add(out, first, fin_texture, {1, 1, 1, alpha}, true, {p0, p1, p2, p0, p2, p3});
                }
            }
        }
        // rn brawl.rs top_meshes (line 1032): the disc and the lines, which
        // rustnarok draws over everything with no depth test.
        for (const auto& disc : discs_) {
            const auto n = passes(disc.start_ms, now);
            if (n == 0 || n > blue_disc_last) continue;
            const float half = group_a::disc_half(n);
            const auto corner = [&](float x, float z, float u, float v) {
                return vertex({disc.at[0] + x * half, disc.at[1] + 5, disc.at[2] + z * half}, u, v);
            };
            const Vertex a = corner(1, 0, 0, 1), b = corner(0, 1, 1, 1), c = corner(-1, 0, 1, 0), d = corner(0, -1, 0, 0);
            out.push_back(Mesh{blast, {a, b, c, a, c, d},
                               {blue_disc_rgb[0], blue_disc_rgb[1], blue_disc_rgb[2], group_a::disc_alpha(blue_disc_rise, n) / 255}, true});
            out.back().on_top = true; // fx-rest
        }
        const auto top_from = out.size(); // fx-rest: the lines too
        for (const auto& lines : lines_) {
            const auto p = passes(lines.start_ms, now);
            if (p == 0) continue;
            const auto a = p;
            if (a > lines.last()) continue;
            const auto first = out.size();
            const float sin = sind(lines.heading), cos = cosd(lines.heading);
            const float side_sin = sind(lines.heading - 90), side_cos = cosd(lines.heading - 90);
            const float alpha = (lines.shot ? group_a::gold_alpha(a) : group_a::strip_alpha(a)) / 255;
            for (const auto& s : lines.strips) {
                const Vec3 middle{lines.from[0] + s.side * side_cos, lines.from[1] + 6, lines.from[2] + s.side * side_sin};
                const float head = s.at(a) + s.length - 100, tail = s.at(a) - 100;
                const auto place = [&](float along, float across, float u, float v) {
                    return vertex({middle[0] + cos * along - sin * across, middle[1], middle[2] + sin * along + cos * across}, u, v);
                };
                const auto& rgb = lines.shot ? shot_tints[s.colour] : strip_tints[s.colour];
                const Vertex p0 = place(head, -s.half, 0, 0), q = place(head, s.half, 0, 1), r = place(tail, s.half, 1, 1),
                             t = place(tail, -s.half, 1, 0);
                add(out, first, lines.shot ? gold_strip : strip, {rgb[0], rgb[1], rgb[2], alpha}, false, {p0, q, r, p0, r, t});
            }
        }
        for (auto i = top_from; i < out.size(); ++i) out[i].on_top = true;
    }

    body_glow::Glow glow(std::uint32_t unit, double now_ms) const override {
        body_glow::Glow out;
        // fx-rest: rn brawl.rs shaking (line 821), cloak_tint (line 717).
        out.shaking = std::ranges::any_of(shakes_, [&](const Shake& shake) {
            const auto p = passes(shake.start_ms, now_ms);
            return shake.unit == unit && p > 0 && p - 1 >= shake.first && p - 1 <= shake.last;
        });
        for (const auto& cloak : cloaks_) {
            if (cloak.unit != unit || passes(cloak.start_ms, now_ms) == 0) continue;
            const auto climbed = cloak.ended ? 8 * passes(*cloak.ended, now_ms) : 0u;
            if (50 + climbed < 255) out.alpha = float(50 + climbed) / 255;
            break;
        }
        // rn brawl.rs Brawl::glow (line 906): Marsh of Abyss' swing on ticks
        // 14 to 49 (fx-rest), then Sky Net Blow's red copies on ticks 0 to 16,
        // three phases a tick (the oldest first).
        for (const auto& swing : swings_) {
            const auto p = passes(swing.start_ms, now_ms);
            if (swing.unit != unit || p == 0 || p - 1 < 14 || p - 1 >= 50) continue;
            out.flags = body_glow::swing;
            out.param = p - 1 - 14;
            return out;
        }
        // Client batch 11: EF_SPINEDBODY (414) has no rustnarok or roBrowserLegacy
        // drawing. open-midgard src/world/RagEffect.cpp:23237-23241 (GPL,
        // behaviour only) sets the same body light bit as 466 (line 29142:
        // 0x40, BodyTime = stateCnt - 14 on ticks 14..49) with BodyTime =
        // 2 x stateCnt on ticks 0..17: the same turn, twice as fast. Read the
        // way brawl.rs reads 466 (one step a tick); an inference.
        for (const auto& swing : fast_swings_) {
            const auto p = passes(swing.start_ms, now_ms);
            if (swing.unit != unit || p == 0 || p - 1 >= 18) continue;
            out.flags = body_glow::swing;
            out.param = 2 * (p - 1);
            return out;
        }
        for (const auto& red : reds_) {
            if (red.unit != unit) continue;
            const auto p = passes(red.start_ms, now_ms);
            if (p == 0 || p - 1 > 16) continue;
            out.flags = body_glow::red;
            out.param = std::uint32_t(body_glow::copies_alpha(3 * (p - 1)));
            return out;
        }
        return out;
    }

    float turn(std::uint32_t unit, double now_ms) const override {
        // fx-rest: rn brawl.rs turned (line 894): 30 degrees a tick on ticks 0 to 47.
        float degrees = 0;
        for (const auto& spin : spins_) {
            if (spin.unit == unit) degrees += 30.0f * float(std::min(passes(spin.start_ms, now_ms), spin_ticks));
        }
        return degrees;
    }

    void forget_status(std::uint32_t unit, std::uint32_t status, double now_ms) override {
        // fx-rest: rn effects.rs forget_status (line 6361): Running's status
        // takes its start away and ends it (kicks.rs status, line 335); the
        // cloaks climb back to opaque (brawl.rs uncloak, line 703).
        if (status == run_efst) {
            std::erase(running_, unit);
            std::erase_if(runs_, [&](const Run& r) { return r.unit == unit; });
        }
        if (std::ranges::find(cloak_efsts, status) != cloak_efsts.end()) {
            for (auto& cloak : cloaks_) {
                if (cloak.unit == unit && !cloak.ended) cloak.ended = now_ms;
            }
        }
    }

    bool idle() const override {
        // A cloak lasts while its status does: it does not hold the test back.
        return hops_.empty() && hits_.empty() && runs_.empty() && prints_.empty() && fins_.empty() && tornados_.empty() &&
               lines_.empty() && discs_.empty() && reds_.empty() && shakes_.empty() && swings_.empty() && fast_swings_.empty() && spins_.empty();
    }

    void clear() override {
        hops_.clear();
        hits_.clear();
        runs_.clear();
        prints_.clear();
        fins_.clear();
        running_.clear();
        tornados_.clear();
        lines_.clear();
        discs_.clear();
        reds_.clear();
        shakes_.clear();
        swings_.clear();
        fast_swings_.clear();
        spins_.clear();
        cloaks_.clear();
    }

private:
    // rn brawl.rs Brawl::hops (line 568): four prims of four bands over the
    // feet at the start (rustnarok's ponytail: all take the feet at tick 0).
    void hops(const Start& s, const Rand& rand) {
        Hops hops{s.now_ms, {}};
        for (std::uint32_t made = 0; made < hop_prims; ++made) {
            for (int i = 0; i < 4; ++i) {
                Hop hop;
                hop.made = made;
                hop.delay = -int(rand(26));
                hop.alpha = float(125 + rand(51));
                hop.heading = float(rand(360));
                hop.radius = float(6 + rand(8));
                hop.centre = s.at;
                hops.bands.push_back(hop);
            }
        }
        hops_.push_back(std::move(hops));
    }

    // rn kicks.rs Kicks::hit (line 260) with the lines of advance (line 278) drawn now.
    void hit(const Start& s, const Rand& rand) {
        const Kick kind = s.id == hit_line_turn ? Kick::turn : Kick::down;
        Hit hit{kind, s.unit, s.at, s.now_ms, 0, {}, {}};
        const auto [first, last] = kick_ticks(kind);
        for (auto t = first; t <= last; ++t)
            for (int i = 0; i < 4; ++i) hit.waiting.push_back(Line::make(kind, rand));
        hits_.push_back(std::move(hit));
    }

    // rn brawl.rs Brawl::tornado (line 738); the turns of advance (line 859) drawn now.
    void tornado(Funnel kind, const Start& s, const Rand& rand) {
        Tornado t{kind, s.unit, s.at, s.now_ms, float(rand(360)), {}, {}};
        for (const auto [height, radius, drop] : {std::array<float, 3>{48, 14, 5}, std::array<float, 3>{28, 6, 5}}) {
            for (int k = 0; k < 4; ++k) {
                const float step = radius > 10 ? 2.0f : 1.0f;
                const float lean = 80.0f + float(rand(21));
                t.wisps.push_back({height - drop * float(k), 90.0f * float(k), radius - step * float(k), lean});
            }
        }
        float turn = t.first;
        for (std::uint32_t i = 0; i < t.last(); ++i) {
            turn += 3.0f + float(rand(3));
            t.turns.push_back(turn);
        }
        tornados_.push_back(std::move(t));
    }

    // rn brawl.rs Brawl::make_lines (line 786): 8 prims of 4 strips from the
    // caster's feet toward the target. rustnarok always has the target's feet
    // (game.rs aimed, line 2275); without one here the facing gives the way.
    void lines(const Start& s, const Rand& rand) {
        const bool shot = s.id == piercing_lines;
        Lines lines{shot, s.now_ms, s.at, 0, {}};
        for (std::size_t prim = 0; prim < strip_prims; ++prim) {
            for (int i = 0; i < 4; ++i) {
                Strip strip{};
                strip.side = float(15 + rand(11)) * (prim % 2 == 0 ? -1.0f : 1.0f);
                strip.phase = float(rand(200));
                strip.half = (shot ? 0.4f : 0.3f) + 0.1f * float(rand(4));
                strip.length = float((shot ? 30 : 20) + rand(31));
                strip.colour = std::size_t(rand(3));
                strip.speed = 1.5f + 0.1f * float(rand(21));
                strip.growth = shot ? 0.05f : 0.0f;
                lines.strips.push_back(strip);
            }
        }
        // rot_of facing: 0 south (-z), 90 east (+x), 180 north, 270 west.
        const Vec3 to = s.target ? *s.target : Vec3{s.at[0] + sind(s.facing), s.at[1], s.at[2] - cosd(s.facing)};
        lines.heading = float(group_a::bearing(to[0] - s.at[0], to[2] - s.at[2]));
        lines_.push_back(std::move(lines));
    }

    std::vector<Hops> hops_;
    std::vector<Hit> hits_;
    std::vector<Run> runs_;
    std::vector<Footprint> prints_;
    std::vector<Fins> fins_;
    std::vector<std::uint32_t> running_; // kicks.rs running: units with Running's status on
    std::vector<Tornado> tornados_;
    std::vector<Lines> lines_;
    std::vector<Disc> discs_;
    std::vector<Marked> reds_;
    std::vector<Shake> shakes_;  // fx-rest
    std::vector<Marked> swings_; // fx-rest
    std::vector<Marked> fast_swings_; // client batch 11: 414
    std::vector<Marked> spins_;  // fx-rest: Windmill's caster spin
    std::vector<Cloak> cloaks_;  // fx-rest
};
} // namespace

namespace group_a {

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

std::pair<float, std::uint32_t> hop_state(int e) {
    // rn fx/prims/brawl.rs hop_state (line 153): 8 a tick, a hop at 180.
    float phase = 0;
    std::uint32_t hops = 0;
    for (int i = 0; i < std::max(e, 0); ++i) {
        phase += 8;
        if (phase >= 180) {
            phase -= 180;
            ++hops;
        }
    }
    return {phase, hops};
}

int line_alpha(int start, std::uint32_t n) {
    // rn fx/prims/kicks.rs line_alpha (line 149).
    return std::max(0, start - 5 * int(n > 35 ? n - 35 : 0));
}

int print_alpha(std::uint32_t n) {
    // rn fx/prims/kicks.rs print_alpha (line 144).
    return std::max(0, 150 - int((n + 1) / 2));
}

float tornado_alpha(std::uint32_t a) {
    // rn fx/prims/brawl.rs tornado_alpha (line 336).
    if (a >= 1 && a <= 40) return float(a);
    if (a >= 41 && a <= 60) return 40;
    if (a == 0) return 0; // never drawn
    return std::max(0.0f, 40.0f - float(a - 60));
}

float wisp_alpha(std::uint32_t a) {
    // rn fx/prims/brawl.rs wisp_alpha (line 345).
    if (a >= 1 && a <= 11) return float(a);
    if (a >= 12 && a <= 50) return 11;
    if (a == 0) return 0;
    return std::max(0.0f, 11.0f - float(a - 50));
}

float strip_alpha(std::uint32_t a) {
    // rn fx/prims/brawl.rs strip_alpha (line 441).
    if (a >= 1 && a <= 10) return 12.0f * float(a);
    if (a >= 11 && a <= 20) return 120;
    if (a == 0) return 0;
    return std::max(0.0f, 120.0f - 4.0f * float(a - 20));
}

float gold_alpha(std::uint32_t a) {
    // rn fx/prims/brawl.rs gold_alpha (line 432).
    if (a >= 1 && a <= 10) return 20.0f * float(a);
    if (a >= 11 && a <= 20) return 200;
    if (a == 0) return 0;
    return std::max(0.0f, 200.0f - 2.0f * float(a - 20));
}

float disc_half(std::uint32_t n) {
    // rn fx/prims/brawl.rs disc_half (line 422).
    return 0.9f * 15.0f * std::pow(1.07f, float(n));
}

float disc_alpha(float rise, std::uint32_t n) {
    // rn fx/prims/brawl.rs disc_alpha (line 427).
    return n <= 10 ? rise * float(n) : std::max(0.0f, 10.0f * rise - float(n - 10));
}

} // namespace group_a

std::unique_ptr<Prim> make_group_a() { return std::make_unique<Group>(); }

} // namespace fx_proc
