#pragma once

#include <algorithm>
#include <cmath>

// review client#11, user decision (2026-12-08): the frame's time step after a
// stall (a long load, the window dragged, a breakpoint).
//
// Walking keeps the whole step: roBrowserLegacy moves units on absolute time
// (src/Renderer/Entity/EntityWalk.js reads Renderer.tick), so after a stall
// a unit is where the server has it, and so are the hero and the actors here
// (Hero::update, Motion::update), the cast bars and the unit removal timers.
//
// What only animates (the map clock for model and water animation, the camera
// follow, damage numbers, speech bubbles and emotes over heads) takes at most
// animation_step_cap ms, so a stall does not make it jump. 250 ms is the cap
// roBrowserLegacy puts on the same kind of per-frame step
// (src/Renderer/Effects/CloudWeatherEffect.js:234, GroundAura.js:142,
// Level99Bubble.js:348: Math.min(tick - lastTick, 250)).
namespace frame_step {

inline constexpr double animation_step_cap = 250.0;

// A negative, NaN or infinite step (a clock that went back, a bad reading)
// counts as 0.
[[nodiscard]] inline double animation(double ms) {
    if (!std::isfinite(ms) || ms <= 0) return 0;
    return std::min(ms, animation_step_cap);
}

} // namespace frame_step
