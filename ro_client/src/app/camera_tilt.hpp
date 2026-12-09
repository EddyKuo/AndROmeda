#pragma once
// Right-button camera tilt, the way the original client does it:
// Shift + right drag (up/down) tilts, Shift + wheel tilts a step, and
// Shift + right double click tilts back. Plain right drag still turns.
//
// Sources (rustnarok-client is MIT OR Apache-2.0):
// - rustnarok-client/src/main.rs CameraGoal::steer / drag_frame: with Shift the
//   vertical drag tilts, half a degree a pixel, dragging down tilts down.
// - rustnarok-client/src/main.rs pitch_range: outdoors 50..65 degrees, with
//   Ctrl held 25..65; WHEEL_TILT 5; PITCH_RESET 50; CAMERA_DOUBLE_CLICK 500 ms.
// - roBrowserLegacy/src/Renderer/Camera.js processMouseAction / onMouseDown:
//   the same keys (Shift tilts, Shift + double click resets the tilt);
//   behaviour only, no code taken (GPL-3.0).
// The client has no indoor table yet, so the outdoor limits always apply.
//
// This client's own choice (asked for 2026-12-08): no lock to the original
// 50..65 range. The tilt goes from 5 degrees (almost level with the ground)
// to 89 (almost straight down), with or without Ctrl; 0 and 90 are left out
// because the view would then lie in the ground or lose its up direction
// (world.hpp Camera::update, look_at with up = +Y).

#include <algorithm>

namespace camera_tilt {

inline constexpr float degrees_per_pixel = 0.5f; // drag_frame: dy / 2
inline constexpr float wheel_step = 5.0f;        // WHEEL_TILT
inline constexpr float reset_pitch = 50.0f;      // PITCH_RESET
inline constexpr unsigned double_click_ms = 500; // CAMERA_DOUBLE_CLICK

struct Range {
    float low, high;
};

inline constexpr Range range{5.0f, 89.0f};
// rustnarok-client pitch_range(indoor = false, ctrl) was 50..65 (25..65 with
// Ctrl); now the same wide range either way. `ctrl` is kept for the callers.
[[nodiscard]] constexpr Range limits(bool /*ctrl*/) { return range; }

// A drag `dy` pixels down from where the tilt started (`from`).
// Larger pitch looks more straight down (world.hpp Camera::update).
[[nodiscard]] constexpr float drag(float from, float dy, bool ctrl) {
    const auto r = limits(ctrl);
    return std::clamp(from + dy * degrees_per_pixel, r.low, r.high);
}

// One wheel notch: toward the user (`rows` > 0) tilts down, away flatter.
[[nodiscard]] constexpr float wheel(float pitch, float rows, bool ctrl) {
    const auto r = limits(ctrl);
    const float step = rows > 0 ? wheel_step : rows < 0 ? -wheel_step : 0.0f;
    return std::clamp(pitch + step, r.low, r.high);
}

} // namespace camera_tilt
