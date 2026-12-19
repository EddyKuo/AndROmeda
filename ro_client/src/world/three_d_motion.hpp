#pragma once

#include <array>
#include <optional>
#include <random>

// Per-instance motion rules of roBrowserLegacy 3D effect rows that the
// generic ThreeDEffect.js fields do not cover:
// - soulStrikePattern / drainPattern (ThreeDEffect.js constructor, lines
//   418-449): each soul or drain particle starts on a point of a 2-cell
//   circle and gets its own retreat, arc and angle;
// - duration "arrowFlightBetween" (ef_arrow_projectile, EffectTable.js;
//   src/Renderer/Effects/ArrowFlight.js): the arrow's flight time from its
//   distance.
namespace three_d_motion {

struct SoulShape {
    float dx = 0, dy = 0;  // added to the start point (cells)
    float retreat = 0, arc = 0;
    float angle = 0;       // added to the angle (degrees)
};

// ThreeDEffect.js: soulStrikePattern takes hitIndex from the instance's
// start tick, floor((startTick / duration) % 5), for duplicate 0 and copies
// it to the later duplicates (the module's _soulStrikeFirstEffect, shared by
// every effect); drainPattern uses duplicate + 1 for each copy and adds
// randBetween(0, 2) to retreat and arc. retreat and arc are the row's.
[[nodiscard]] std::optional<SoulShape> soul_shape(bool soul_strike, bool drain, int duplicate, double start_ms,
                                                  double duration_ms, float retreat, float arc, std::mt19937& random);

// ArrowFlight.js arrowFlightMs: 8 frames of 24 ms; under 40 client units
// (8 cells) the arrow flies 5 units a frame instead.
[[nodiscard]] double arrow_flight_ms(double cells);
// arrowFlightBetween: from the other side (cells: x, y, up) to here; at
// least 1 ms.
[[nodiscard]] double arrow_flight_between(const std::array<float, 3>& other);

} // namespace three_d_motion
