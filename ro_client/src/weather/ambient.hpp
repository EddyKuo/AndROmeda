#pragma once

// hd2d phase 2: ambient weather (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md
// Step 5), this client's own (no roBrowserLegacy or EffectTable source).
//
// - Dust: 100 small motes (doc 27: 80..120) in a box around the hero. They
//   drift and sway slowly; one that leaves the box comes back in on the
//   other side (wrap), so walking never empties the air. Warm white by day,
//   yellow-green at night (night.hpp, the fireflies doc 27 §1 item 5 asks
//   for). Drawn additive and depth tested with a soft dot made here.
// - Sunbeams: 8 slanted soft quads (doc 27: 6..10) along the map's light
//   direction (MapRenderer light_direction), drifting slowly, faded where
//   they come near the camera or cross the hero.
//
// The numbers below are 推論 (picked by eye on payon and prt_church,
// 311-hd2d.md §4.11). Units: world units (5 to a cell), Y up; times in ms.
// Kept without GL so ro_ambient_test can check the wrap and the fades;
// weather/ambient_draw.cpp turns them into weather quads.

#include "render/math.hpp"

#include "ro/texture.hpp"

#include <cstdint>
#include <random>
#include <vector>

namespace ambient {

inline constexpr int dust_count = 100;
inline constexpr float dust_half = 90;              // box half width round the hero (18 cells; the view at fov 24)
inline constexpr float dust_low = 2, dust_high = 40; // height over the hero's ground
inline constexpr int beam_count = 8;
inline constexpr float beam_half = 110;             // beams' feet within this of the hero
inline constexpr float fade_ms = 1500;              // switching on or off

// v moved into [centre - half, centre + half): the box follows the hero.
float wrap(float v, float centre, float half);

struct Mote {
    Vec3 pos{};            // world; y relative to the hero's ground
    Vec3 drift{};          // units per second
    float size = 0.6f;     // world units, half width of the dot
    float phase = 0;       // sway and twinkle
};

class Dust {
public:
    void start(std::uint32_t seed, Vec3 hero);
    // Moves every mote by dt and wraps it into the box round the hero.
    void update(double dt_ms, Vec3 hero, double now_ms);
    [[nodiscard]] const std::vector<Mote>& motes() const { return motes_; }
    // 0.35..1: a slow twinkle.
    [[nodiscard]] static float twinkle(const Mote& m, double now_ms);
    [[nodiscard]] bool started() const { return !motes_.empty(); }

private:
    std::vector<Mote> motes_;
    std::mt19937 random_;
};

struct Beam {
    Vec3 foot{};     // on the ground, world
    float width = 12, height = 70, phase = 0;
};

class Sunbeams {
public:
    void start(std::uint32_t seed, Vec3 hero);
    // A sideways drift (wind), wrapped round the hero.
    void update(double dt_ms, Vec3 hero);
    // 2026-12-09 user: the beams should visibly move. Brightness breathes
    // (0.45..1) and the width sways (0.8..1.2) over a few seconds, each beam
    // on its own phase, on top of the drift.
    static float shimmer(const Beam& b, double now_ms);
    static float sway(const Beam& b, double now_ms);
    [[nodiscard]] const std::vector<Beam>& beams() const { return beams_; }
    [[nodiscard]] bool started() const { return !beams_.empty(); }

private:
    std::vector<Beam> beams_;
    std::mt19937 random_;
};

// The beam's 4 corners (foot left, foot right, top left, top right): the
// top towards the light (light points to the light, Y up), the width
// across the axis and the view (toward: world direction to the camera).
std::array<Vec3, 4> beam_corners(const Beam& b, Vec3 light, Vec3 toward);

// 0..1 for a beam: fades in the last 60 units before the eye (eye_depth)
// and where its foot is within 18 units of the hero.
float beam_fade(float eye_depth, float hero_distance);

// Colours (rgb, alpha); night per night.hpp.
std::array<float, 4> dust_color(bool night);
std::array<float, 4> beam_color(bool night);

// The soft dot (32 x 32, white, alpha a Gaussian falloff) and the beam
// (16 x 64, white, alpha soft across and faded at both ends).
ro::TextureImage dot_texture();
ro::TextureImage beam_texture();

// The separate default-off map option (GraphicsOptions::ambient_auto):
// which maps get dust and sunbeams by themselves (推論, 311-hd2d.md §4.11).
struct MapAmbient {
    bool dust = false, beams = false;
};
MapAmbient for_map(const std::string& map);

} // namespace ambient
