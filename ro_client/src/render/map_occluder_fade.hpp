#pragma once

#include "render/math.hpp"

#include <SDL3/SDL_opengl.h>

#include <algorithm>
#include <array>
#include <vector>

// See-through for map models standing between the camera and the player,
// after roBrowserLegacy src/Renderer/Map/OccluderFade.js and
// src/Renderer/Effects/Shaders/GLSL/OccluderFade.glsl. Each frame the models
// are drawn again without colour or depth writes inside an occlusion query,
// keeping only fragments in a thin capsule from the eye to the player; any
// sample passing means the view is blocked, and the fade eases in (150 ms) or
// out (300 ms). roBrowserLegacy's default (Preferences/Graphics.js) is off.
enum class OccluderFadeSetting { off, dither, alpha };

// Shader modes (uOccluderFadeMode).
namespace occluder_mode {
constexpr int off = 0, dither = 1, alpha_opaque = 2, alpha_blend = 3, query = 4;
}

class OccluderFade {
public:
    OccluderFade() = default;
    ~OccluderFade();
    OccluderFade(const OccluderFade&) = delete;
    OccluderFade& operator=(const OccluderFade&) = delete;

    OccluderFadeSetting setting = OccluderFadeSetting::off;
    Vec3 focus{}; // the followed unit's feet, world units
    // hd2d (311-hd2d.md §3.2): more points to keep in sight, each with its own
    // capsule from the eye (the dialog close-up: hero and NPC, feet and
    // head). The first is `focus`; one target is the classic fade.
    static constexpr int max_targets = 4;
    std::array<Vec3, max_targets> targets{};
    int target_count = 1;
    void set_targets(const std::vector<Vec3>& points) {
        target_count = std::clamp(int(points.size()), 1, max_targets);
        for (int i = 0; i < target_count; ++i) targets[i] = i < int(points.size()) ? points[i] : Vec3{};
        focus = targets[0];
    }

    // beginFrame: collect the last query, ease the strength and take the eye
    // from the view matrix. now_ms is a steady clock.
    void begin_frame(const Mat4& view, double now_ms);
    [[nodiscard]] bool active() const { return setting != OccluderFadeSetting::off; }
    [[nodiscard]] bool fading() const { return active() && strength_ > 0.001f; }
    [[nodiscard]] int opaque_mode() const;
    [[nodiscard]] bool needs_blend_pass() const { return fading() && setting == OccluderFadeSetting::alpha; }
    // Wraps the line of sight draw; false when the previous query is still
    // in flight (renderQuery skips the pass then).
    bool begin_query();
    void end_query();

    [[nodiscard]] float strength() const { return strength_; }
    [[nodiscard]] Vec3 eye() const { return eye_; }

    // Radii in world units: QUERY_RADIUS 0.7 cells, occluderFadeRadius 5
    // cells, occluderFadeOpacity 0.25.
    static constexpr float query_radius = 0.7f * 5, fade_radius = 5.0f * 5, fade_opacity = 0.25f;
    // entity-fx: GraphicsOption occluderFadeOpacity / occluderFadeRadius (world units).
    float opacity = fade_opacity, radius = fade_radius;

private:
    GLuint query_ = 0;
    bool pending_ = false, hit_ = false;
    float strength_ = 0;
    double last_ms_ = -1;
    Vec3 eye_{};
};

// GLSL for the model fragment shader: occluder_fade(world, alpha) returns
// false when the fragment must be discarded. Distances are world units here
// (the GLSL file's cells times 5).
extern const char* const occluder_fade_glsl;
