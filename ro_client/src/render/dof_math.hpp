#pragma once

// hd2d phase 2: depth of field (docs/9-archive/91-plans/916-hd2d-camera-and-postprocess.md
// §2.2, Step 3). The numbers the DoF shader in post_process.cpp uses, kept
// here without GL so ro_dof_math_test can check them; the shader repeats
// the same formulas (dof_source there names each function).
//
// - Depth: the scene's depth buffer value d (0..1) back to the eye distance,
//   for the projection world.hpp Camera::update makes (near 10, far 5000).
// - Circle of confusion (0..1): nothing within `clear` world units of the
//   focus depth, then growing over `range` units; a tilt-shift term may
//   add blur by how far a pixel is above or below the focus on screen.
// - Gather: 16 taps on a Vogel disk (golden-angle spiral) of the pixel's
//   own radius. A tap nearer the eye than the pixel counts only as far as
//   its own blur reaches the pixel, so a sharp hero does not bleed into the
//   blurred ground behind him (doc 27 §2.2 item 3).

#include <algorithm>
#include <array>
#include <cmath>

namespace dof {

inline constexpr float near_plane = 10, far_plane = 5000; // world.hpp Camera::update
inline constexpr int taps = 16;                           // doc 27 §2.2 item 3
inline constexpr float golden_angle = 2.39996323f;        // pi * (3 - sqrt 5)

// Eye distance (world units) of a depth buffer value; the inverse of
// math.hpp perspective()'s depth for near / far.
inline float linear_depth(float d, float n = near_plane, float f = far_plane) {
    const float z = 2 * d - 1;
    return 2 * n * f / (f + n - z * (f - n));
}

// The depth buffer value of an eye distance (perspective(): the same map
// forward), for tests and for the focus seen from C++.
inline float buffer_depth(float eye, float n = near_plane, float f = far_plane) {
    const float z = (f + n - 2 * n * f / eye) / (f - n);
    return z * 0.5f + 0.5f;
}

inline float smoothstep(float a, float b, float x) {
    const float t = std::clamp((x - a) / (b - a), 0.0f, 1.0f);
    return t * t * (3 - 2 * t);
}

struct Params {
    float focus = 250;      // eye distance of the focus (world units)
    float focus_y = 0.5f;   // the focus on screen, 0 bottom .. 1 top
    float clear = 35;       // half width of the sharp band (doc 27: 35 units, 7 cells)
    float range = 160;      // units from the band's edge to full blur (doc 27: 160)
    float tilt = 0;         // 0..1, the tilt-shift term's most
    float max_radius = 8;   // pixels at full blur
};

// Options to Params (graphics_option.hpp dofStrength, dofAperture, dofTilt).
// Strength: full blur is strength * 16 px at an 800 px tall scene (doc 27
// suggests 6..10 px; 0.5 gives 8). Aperture: a wider one narrows the range
// from 260 (0) to 60 (1) units; 0.5 gives doc 27's 160. 推論 for both
// scales, picked by eye on prontera and payon (311-hd2d.md §4.10).
inline Params params(float strength, float aperture, float tilt, int scene_h) {
    Params p;
    p.max_radius = std::clamp(strength, 0.0f, 1.0f) * 16.0f * float(std::max(scene_h, 1)) / 800.0f;
    p.range = 260.0f - 200.0f * std::clamp(aperture, 0.0f, 1.0f);
    p.tilt = std::clamp(tilt, 0.0f, 1.0f);
    return p;
}

// The tilt-shift mask: 0 within 0.15 of the screen height from the focus
// line, 1 from 0.5 away (doc 27 §2.2 item 2 used abs(vUv.y - 0.52); here
// the focus's own line, which moves with the close-up's drop).
inline float tilt_mask(float uv_y, float focus_y) { return smoothstep(0.15f, 0.5f, std::abs(uv_y - focus_y)); }

// 0..1 blur of a pixel at eye distance z, screen height uv_y.
inline float coc(float z, float uv_y, const Params& p) {
    const float by_depth = std::clamp((std::abs(z - p.focus) - p.clear) / std::max(p.range, 1.0f), 0.0f, 1.0f);
    return std::clamp(std::max(by_depth, tilt_mask(uv_y, p.focus_y) * p.tilt), 0.0f, 1.0f);
}

// Tap i of n on the unit disk (Vogel: radius sqrt((i + 0.5) / n), angle
// i times the golden angle).
inline std::array<float, 2> vogel(int i, int n = taps) {
    const float r = std::sqrt((float(i) + 0.5f) / float(n)), a = float(i) * golden_angle;
    return {r * std::cos(a), r * std::sin(a)};
}

// Weight of a tap offset_px from the pixel. A tap nearer the eye than the
// pixel counts as much as its own blur covers the pixel (a sharp one not
// at all); a tap at or behind the pixel's depth counts fully.
inline float tap_weight(float tap_z, float pixel_z, float tap_radius_px, float offset_px) {
    if (tap_z >= pixel_z) return 1;
    return std::clamp(tap_radius_px - offset_px + 1.0f, 0.0f, 1.0f);
}

} // namespace dof
