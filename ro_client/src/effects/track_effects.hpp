#pragma once

// fx-family: the effects of roBrowserLegacy src/DB/Effects/EffectTable.js that
// are not plain rows (tools/datagen/build_appearance.py read_special_effects and
// func_rows write them as FUNC rows):
//  - Endure (effect 11, EF_ENDURE): DB/Effects/EndureEffect.js with the
//    motion of Renderer/Effects/EndureSim.js, a shrinking endure.tga and
//    alpha_down.tga streaks sliding in toward the caster;
//  - SoulStrike (effect 15, EF_SOULSTRIKE): DB/Effects/SoulStrikeEffect.js
//    and Renderer/Effects/SoulStrikeSim.js, one particle1 soul per hit flying
//    from the caster to the target with a trail of 12;
//  - Talk (295 EF_TALK_FROSTJOKE, 296 EF_TALK_SCREAM): the caster, when it is
//    the hero, says a random line of data/ba_frostjoke.txt / dc_scream.txt
//    out loud (ChatBox.onRequestTalk, public; DB/System/SystemDatabase.js
//    getRandomJoke / getRandomScream, DB/Loaders/TableLoader.js loadTable).
// Both drawn effects are ThreeDEffect.js rows with a track(age): the age is
// in client ticks (60 a second), sizes and offsets in sprite pixels (35 to a
// cell; offsets on the screen plane, y down), alpha 0..254.

#include "world/scene_clock.hpp"
#include "render/math.hpp"
#include "ro/appearance.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <map>
#include <optional>
#include <random>
#include <string>
#include <string_view>
#include <utility>
#include <vector>

namespace track_fx {

inline constexpr double tick_ms = 1000.0 / 60; // EffectPrimSim.js PRIM_TICK_MS

// EndureSim.js ENDURE.
struct EndureStreak {
    int spawn = 0, angle = 0, dist = 0, half_length = 0;
    float half_width = 0;
};
// One sample of a track: {offsetX, offsetY, sizeX, sizeY, alpha 0..254, angle}.
struct Sample {
    float offset_x = 0, offset_y = 0, size_x = 0, size_y = 0, alpha = 0, angle = 0;
};
[[nodiscard]] float prim_alpha(int k, int life);
[[nodiscard]] float ring_half_size(int k);
[[nodiscard]] std::optional<Sample> ring_at(double age);
// planStreaks: the streaks that show (born on ticks 0-41); random returns [0, 1).
[[nodiscard]] std::vector<EndureStreak> plan_streaks(const std::function<double()>& random);
[[nodiscard]] float streak_slide(int k);
[[nodiscard]] std::optional<Sample> streak_at(const EndureStreak& streak, double age);

// SoulStrikeSim.js SOUL.
inline constexpr int soul_life = 40, soul_trail = 12;
struct Soul {
    int spawn = 0;   // tick
    float bow = 0;   // degrees
};
[[nodiscard]] std::vector<Soul> plan_souls(int hits);
// Units from the caster's feet after n updates: x, y (map), up.
[[nodiscard]] std::array<float, 3> soul_at(const Soul& soul, std::array<float, 2> dir, float distance, int n);
// trailLook: alpha 0..254 and scale of trail step i (0 the soul).
[[nodiscard]] std::array<float, 2> trail_look(int i);
// SoulStrikeEffect.js soulProgress.
[[nodiscard]] float soul_progress(const std::array<float, 3>& p, std::array<float, 2> dir, float distance, int n);

// TableLoader.js loadTable(file, '\t', 1): "//" lines dropped, split on tabs,
// trimmed; the last piece is never handed over.
[[nodiscard]] std::vector<std::string> talk_table(std::string_view text);

} // namespace track_fx

class TrackEffects {
public:
    [[nodiscard]] static bool handles(std::string_view func);

    struct Start {
        std::uint32_t unit = 0;    // EF_Init_Par ownerAID
        bool hero = false;         // the owner is the hero (Talk)
        Vec3 at{};                 // the owner's feet, world units
        std::optional<Vec3> other; // the other unit's feet (otherPosition)
        int hits = 1;              // EF_Init_Par hitCount
        double now_ms = 0;
    };
    // Starts a row; returns a line for --trace.
    std::string start(const ro::EffectRow& row, const Start& start);

    // One sprite to draw: a texture (sizes in sprite pixels) or an effect
    // sprite's first frame (sizes in percent of its pixels).
    struct Quad {
        Vec3 point{};
        std::string texture, sprite;
        float offset_x = 0, offset_y = 0, size_x = 0, size_y = 0, angle = 0, alpha = 1;
    };
    // Every quad due now; the owner's feet by unit (nullopt: it left, the
    // play ends). Ended plays are dropped.
    void draw(double now_ms, const std::function<std::optional<Vec3>(std::uint32_t)>& feet,
              const std::function<void(const Quad&)>& emit);
    // Nothing playing (and no Talk in the last 2 s, so that --effect-test
    // does not say a line every frame; this project's own).
    void clear() { plays_.clear(), sounds_.clear(), lines_.clear(), quiet_until_ms_ = 0; } // everything at once
    [[nodiscard]] bool idle(double now_ms) const { return plays_.empty() && now_ms >= quiet_until_ms_; }
    // Corners on the screen plane (world units, for MapRenderer::draw_effect)
    // of a texture quad, or of a sprite frame w x h pixels with its origin.
    [[nodiscard]] static std::array<std::array<float, 2>, 4> corners(const Quad& quad, float units_per_pixel, int w = 0,
                                                                     int h = 0, int origin_x = 0, int origin_y = 0);

    // Reads a file from the GRFs (Talk's tables).
    std::function<std::optional<std::string>(const std::string&)> read_file;
    struct Sound {
        std::string name; // under data/wav/, with .wav
        double at_ms = 0;
        float x = 0, z = 0;
    };
    std::vector<Sound> take_sounds() { return std::exchange(sounds_, {}); }
    std::vector<std::string> take_lines() { return std::exchange(lines_, {}); }

private:
    struct Play {
        enum class Kind { endure, soul } kind = Kind::endure;
        std::uint32_t unit = 0;
        Vec3 anchor{};
        double start_ms = 0;
        std::string texture, streak_texture, sprite;
        std::vector<track_fx::EndureStreak> streaks;
        std::vector<track_fx::Soul> souls;
        std::array<float, 2> dir{0, 1};
        float distance = 0, rise = 0;
    };
    std::vector<Play> plays_;
    std::vector<Sound> sounds_;
    std::vector<std::string> lines_;
    std::map<std::string, std::vector<std::string>> tables_;
    std::mt19937 random_{client::scene_clock::seed()};
    double quiet_until_ms_ = 0;
};
