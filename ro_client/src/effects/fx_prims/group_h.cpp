#include "effects/fx_prims/group_h.hpp"

#include "effects/fx_prims/group_b.hpp"
#include "effects/fx_procedural.hpp"

// rustnarok-client (MIT OR Apache-2.0) is cited as rn: paths under its src/.
// Reverberation (WM_REVERBERATION, skill 2414): rn fx/effects.txt lines 4539
// and 4540 "struck 2414 target 1569 / 1594", played on the target of its
// damage packet.
//   1569 REVERB_FX (rn fx/effects.rs line 4534): crowds.reverb_note, a white
//     note bobbing over the target for 150 ticks (rn fx/prims/crowds.rs
//     reverb_note line 244, quads line 323, note_layers line 186), and
//     holes.reverb, two violet ring triples at the target's feet on ticks 0
//     and 100 (rn fx/prims/holes.rs reverb line 319, meshes line 354,
//     paced_bands line 181 with REVERB line 130).
//   1594 REVERB_NOTES_FX (rn fx/effects.rs line 4678): notes.reverb, three
//     waves (ticks 0, 10, 20) of two prims (rev_note_01, rev_note_02) of
//     four bands, each band two notes that steer and drift out of the
//     target; only the first note of a band is drawn (rn fx/prims/notes.rs
//     advance line 248, Band::new line 191, step line 203, draws line 278).
// Not ported: the /mineffect pictures (rn's `min`), the sounds (the table's
// WAV row for 1569 plays them).

#include <algorithm>
#include <cmath>
#include <numbers>
#include <random>
#include <string>
#include <vector>

namespace fx_proc {

namespace {
constexpr float deg = std::numbers::pi_v<float> / 180;
float sind(float degrees) { return std::sin(degrees * deg); }
float cosd(float degrees) { return std::cos(degrees * deg); }
// rn notes.rs / crowds.rs PIXELS_PER_UNIT.
constexpr float pixels_per_unit = 7;
} // namespace

namespace group_h {

std::array<Band, 3> reverb_bands(std::uint32_t a) {
    // rn holes.rs REVERB (line 130).
    constexpr int gain = 24, cap = 240, loss = 15;
    std::array<Band, 3> bands{};
    bands[0].age = 0, bands[1].age = -10, bands[2].age = -20;
    int counter = 0;
    for (std::uint32_t pass = 0; pass <= a; ++pass) {
        for (std::size_t k = 0; k < 3; ++k) {
            auto& band = bands[k];
            if (!band.active) continue;
            band.age += 1;
            if (k == 0) counter += 1;
            if (band.age <= 0) continue;
            band.radius += 0.5f;
            if (band.radius > 7.0f) {
                band.alpha -= loss;
                if (band.alpha < 0) {
                    band.alpha = 0;
                    if (counter > 120) {
                        band.active = false;
                        continue;
                    }
                    band.age = 0;
                    band.radius = 0;
                }
            }
            if (band.age < 10) band.alpha = std::min(band.alpha + gain, cap);
            band.height = 6.001f * (band.age <= 10 ? sind(9.0f * float(band.age)) : 1.0f);
        }
    }
    return bands;
}

std::pair<int, bool> steer(int current, int target, int step) {
    const int d = current - target;
    if (d >= 0 && d < 180) {
        current -= step;
        return {current, current <= target};
    }
    if (d < -180) {
        current -= step;
        return {current, current <= target - 360};
    }
    current += step;
    return {current, current >= target};
}

float note_half(float sigma) { return 6.0f * sind(sigma) * 0.05f + 6.0f; }
float note_height(float tau) { return 6.0f - 3.0f * sind(tau); }
std::pair<float, float> note_phase(float bob, std::uint32_t n) {
    return {float(5 * n % 360), std::fmod(bob + float(n), 360.0f)};
}

} // namespace group_h

namespace {
using namespace group_h;
using Rand = std::function<std::uint32_t(std::uint32_t)>;
using Vertex = std::array<float, 5>;

constexpr int reverb_fx = 1569, reverb_notes_fx = 1594;
constexpr const char* melody = "data/texture/effect/new_reverberation/melody_a.bmp"; // rn crowds.rs REVERB_MELODY
constexpr const char* ring_white = "data/texture/effect/ring_white.tga";              // rn walls.rs RING_WHITE
// rn notes.rs REVERB_NOTES.
constexpr std::array<const char*, 2> note_pictures{"data/texture/effect/new_reverberation/rev_note_01.tga",
                                                   "data/texture/effect/new_reverberation/rev_note_02.tga"};
constexpr std::uint32_t note_life = 150;           // rn crowds.rs REVERB_LIFE
constexpr std::uint32_t reverb_life = 150;         // rn holes.rs REVERB_LIFE
constexpr std::uint32_t ring_ages = 142;           // rn holes.rs REVERB_AGES
constexpr float ring_rise = 2;                     // rn holes.rs RISE
constexpr std::array<float, 3> leans{2, 3, 4};     // rn holes.rs LEANS
constexpr std::array<float, 3> turns{0, 25, 50};   // rn holes.rs TURNS
constexpr std::array<std::uint32_t, 3> waves{0, 10, 20}; // rn notes.rs WAVES
constexpr std::uint32_t last_age = 146;            // rn notes.rs LAST_AGE

// rn fx/prims/sage.rs ring_point (line 108).
std::array<Vec3, 2> ring_point(Vec3 at, float angle, float radius, float height, float lean) {
    const float out = radius + height * cosd(lean);
    return {Vec3{at[0] + radius * cosd(angle), at[1], at[2] + radius * sind(angle)},
            Vec3{at[0] + out * cosd(angle), at[1] + height * sind(lean), at[2] + out * sind(angle)}};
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

int wrap(int angle) { return ((angle % 360) + 360) % 360; }

// rn notes.rs Note (one of a band's two).
struct Note {
    int target = 0, yaw = 0, pitch_target = 180, pitch = 180;
    Vec3 at{0, 5, 0};
    int alpha = 0;

    // rn notes.rs Note::turn (line 156), with no aim (Reverberation's).
    void turn(const Rand& rand) {
        auto [y, hit] = steer(yaw, target, 2);
        yaw = y;
        if (hit) target = int(rand(360));
        auto [p, hit_pitch] = steer(pitch, pitch_target, 1);
        pitch = p;
        if (hit_pitch) pitch_target = 175 + int(rand(11));
        yaw = wrap(yaw), target = wrap(target), pitch = wrap(pitch), pitch_target = wrap(pitch_target);
    }
    // rn notes.rs Note::drift (line 173).
    void drift(float speed, float sign) {
        at[0] += speed * cosd(float(yaw));
        at[2] += speed * sind(float(yaw));
        at[1] += sign * speed * sind(float(pitch));
    }
};

struct NoteBand {
    float speed = 0, size = 0;
    std::array<Note, 2> notes{};
    std::uint32_t age = 0;
    bool active = true;

    // rn notes.rs Band::new (line 191), Kind::Reverb: R(21), R(41), then the
    // four angles (yaw target, yaw for each note).
    static NoteBand make(const Rand& rand) {
        NoteBand band;
        band.speed = 0.4f + 0.001f * float(rand(21));
        band.size = 1.0f + 0.1f * float(rand(41));
        std::array<int, 4> angles{};
        for (auto& angle : angles) angle = int(rand(360));
        band.notes[0].target = angles[0], band.notes[0].yaw = angles[1];
        band.notes[1].target = angles[2], band.notes[1].yaw = angles[3];
        return band;
    }
    // rn notes.rs Band::step (line 203): up 25 a tick below age 50, down 3
    // past 60 (ended at 0).
    void step(const Rand& rand) {
        age += 1;
        for (auto& note : notes) note.turn(rand);
        for (auto& note : notes) {
            if (age < 50) {
                note.alpha = std::min(note.alpha + 25, 255);
            } else if (age > 60) {
                note.alpha -= 3;
                if (note.alpha < 0) {
                    note.alpha = 0;
                    active = false;
                }
            }
        }
        notes[0].drift(speed, 1);
        notes[1].drift(speed, -1);
    }
};

struct NotePrim {
    const char* texture;
    Vec3 at;
    double start_ms;
    std::uint32_t done = 0;
    std::vector<NoteBand> bands;
};

// rn notes.rs Source.
struct Source {
    std::uint32_t unit;
    double start_ms;
    Vec3 last;
    std::size_t waves = 0;
};

// rn crowds.rs Note with `reverb` set.
struct Melody {
    std::uint32_t unit;
    Vec3 at;
    double start_ms;
    float bob;
};

// rn holes.rs Triple with `reverb` set.
struct Triple {
    double start_ms, launched_ms;
    Vec3 at;
};

class Group final : public Prim {
public:
    explicit Group(Rand rand) : rand_(std::move(rand)) {}

    bool handles(int id) const override { return id == reverb_fx || id == reverb_notes_fx; }

    void start(const Start& s, const Rand& rand) override {
        if (s.id == reverb_fx) {
            // rn effects.rs line 4534: the note (bob R(360)), then the rings.
            melodies_.push_back({s.unit, s.at, s.now_ms, float(rand(360))});
            for (const std::uint32_t tick : {0u, 100u}) triples_.push_back({s.now_ms + tick * tick_ms, s.now_ms, s.at});
        } else {
            sources_.push_back({s.unit, s.now_ms, s.at});
        }
    }

    void advance(double now_ms, const PositionOf& position_of) override {
        // rn notes.rs advance (line 248): the waves whose ticks have come, at
        // the unit's feet then; the bands a tick at a time.
        for (auto& source : sources_) {
            if (source.unit && position_of) {
                if (const auto feet = position_of(source.unit)) source.last = *feet;
            }
            while (source.waves < waves.size() && passes(source.start_ms, now_ms) > waves[source.waves]) {
                const double start = source.start_ms + waves[source.waves] * tick_ms;
                for (const char* picture : note_pictures) {
                    NotePrim prim{picture, source.last, start, 0, {}};
                    for (int b = 0; b < 4; ++b) prim.bands.push_back(NoteBand::make(rand_));
                    prims_.push_back(std::move(prim));
                }
                ++source.waves;
            }
        }
        for (auto& prim : prims_) {
            const auto run = std::min(std::max(passes(prim.start_ms, now_ms), 1u) - 1, last_age);
            while (prim.done < run) {
                ++prim.done;
                for (auto& band : prim.bands) {
                    if (band.active) band.step(rand_);
                }
            }
        }
        std::erase_if(prims_, [&](const NotePrim& p) { return passes(p.start_ms, now_ms) > last_age + 2; });
        std::erase_if(sources_, [&](const Source& s) { return passes(s.start_ms, now_ms) > waves.back() + 1; });
        // rn crowds.rs advance: Reverberation's note goes after 150 ticks.
        std::erase_if(melodies_, [&](const Melody& m) { return passes(m.start_ms, now_ms) > note_life; });
        // rn holes.rs advance (line 336): cut 150 ticks after the effect started.
        std::erase_if(triples_, [&](const Triple& t) { return passes(t.launched_ms, now_ms) > reverb_life; });
    }

    void meshes(const Frame& frame, std::vector<Mesh>& out) const override {
        // rn holes.rs meshes (line 354): each live band a ring of 20 quads,
        // #6C1AFF at its alpha (per corner), added on, 2 over the feet; one
        // mesh a triple.
        for (const auto& triple : triples_) {
            const auto p = passes(triple.start_ms, frame.now_ms);
            if (p == 0 || p - 1 >= ring_ages || passes(triple.launched_ms, frame.now_ms) > reverb_life) continue;
            const Vec3 base{triple.at[0], triple.at[1] + ring_rise, triple.at[2]};
            const auto bands = reverb_bands(p - 1);
            Mesh mesh;
            mesh.texture = ring_white;
            mesh.additive = true;
            for (std::size_t k = 0; k < 3; ++k) {
                const auto& band = bands[k];
                if (!band.active || band.age <= 0 || band.radius <= 0) continue;
                std::vector<std::array<Vec3, 2>> points;
                for (int s = 0; s <= 20; ++s) {
                    points.push_back(ring_point(base, turns[k] + 18.0f * float(s), band.radius, band.height, leans[k]));
                }
                ring_quads(points, mesh.corners);
                mesh.colors.resize(mesh.corners.size(), {108.0f / 255, 26.0f / 255, 1, float(band.alpha) / 255});
            }
            if (!mesh.corners.empty()) out.push_back(std::move(mesh));
        }
    }

    void squares(const Frame& frame, std::vector<Square>& out) const override {
        // rn crowds.rs quads (line 323): the note over the target's feet,
        // turning (sigma) and bobbing (tau); its corners shake by R(16)
        // afresh each frame (here from an engine seeded by the tick, so a
        // frame draws the same twice).
        std::minstd_rand shake(std::uint32_t(frame.now_ms / tick_ms) + 1);
        const auto r16 = [&] { return float(shake() % 16); };
        for (const auto& melody_note : melodies_) {
            const auto n = passes(melody_note.start_ms, frame.now_ms);
            if (n == 0 || n > note_life) continue;
            const auto feet = feet_of(frame, melody_note.unit, melody_note.at);
            if (!feet) continue;
            const auto [sigma, tau] = note_phase(melody_note.bob, n);
            const float half = note_half(sigma) * pixels_per_unit;
            const float c0 = tau;
            const float c1 = std::fmod(c0 + 85 + r16(), 360.0f);
            const float c2 = std::fmod(c1 + 85 + r16(), 360.0f);
            const float c3 = std::fmod(c2 + 85 + r16(), 360.0f);
            std::array<std::array<float, 2>, 4> px{};
            const std::array<float, 4> cs{c0, c1, c2, c3};
            for (std::size_t i = 0; i < 4; ++i) px[i] = {half * cosd(cs[i]), half * sind(cs[i])};
            const auto corners = group_b::from_screen(px);
            const Vec3 centre{(*feet)[0], (*feet)[1] + note_height(tau), (*feet)[2]};
            // rn crowds.rs note_layers (line 186): white at 120 added on, then
            // four white copies at 60, 0.2 along x and z.
            out.push_back({melody, centre, 0, {1, 1, 1, 120.0f / 255}, true, corners});
            for (const auto& [dx, dz] : std::array<std::array<float, 2>, 4>{{{0.2f, 0}, {-0.2f, 0}, {0, 0.2f}, {0, -0.2f}}}) {
                out.push_back({melody, {centre[0] + dx, centre[1], centre[2] + dz}, 0, {1, 1, 1, 60.0f / 255}, true, corners});
            }
        }
        // rn notes.rs draws (line 278): the first note of each band, white,
        // added on, the picture mirrored, over everything (rn's rise is taken
        // off again by its drawer, so none here).
        for (const auto& prim : prims_) {
            for (const auto& band : prim.bands) {
                if (!band.active) continue;
                const float half = band.size * pixels_per_unit;
                std::array<std::array<float, 2>, 4> px{};
                const std::array<float, 4> angles{225, 315, 45, 135};
                for (std::size_t i = 0; i < 4; ++i) px[i] = {-half * cosd(angles[i]), half * sind(angles[i])};
                const auto& note = band.notes[0];
                if (note.alpha < 1) continue;
                Square sq{prim.texture, {prim.at[0] + note.at[0], prim.at[1] + note.at[1], prim.at[2] + note.at[2]}, 0,
                          {1, 1, 1, float(note.alpha) / 255}, true, group_b::from_screen(px)};
                sq.on_top = true;
                out.push_back(std::move(sq));
            }
        }
    }

    bool idle() const override { return melodies_.empty() && triples_.empty() && sources_.empty() && prims_.empty(); }
    void clear() override {
        melodies_.clear();
        triples_.clear();
        sources_.clear();
        prims_.clear();
    }

private:
    static std::optional<Vec3> feet_of(const Frame& frame, std::uint32_t unit, Vec3 at) {
        if (!unit) return at;
        if (!frame.position_of || !*frame.position_of) return std::nullopt;
        return (*frame.position_of)(unit);
    }

    Rand rand_;
    std::vector<Melody> melodies_;
    std::vector<Triple> triples_;
    std::vector<Source> sources_;
    std::vector<NotePrim> prims_;
};
} // namespace

std::unique_ptr<Prim> make_group_h() {
    auto engine = std::make_shared<std::minstd_rand>(0x5EED7);
    return std::make_unique<Group>([engine](std::uint32_t n) { return n ? std::uint32_t((*engine)() % n) : 0u; });
}

std::unique_ptr<Prim> make_group_h(std::function<std::uint32_t(std::uint32_t)> rand) {
    return std::make_unique<Group>(std::move(rand));
}

} // namespace fx_proc
