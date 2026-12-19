#pragma once

// fx-proc group b: rustnarok-client (MIT OR Apache-2.0) src/fx/prims/guard.rs
// domes, strip bursts and flickers, circle.rs, radar.rs, mechanic.rs Magnetic
// Field, walls.rs pulse streaks and first.rs Detecting's ring (see the .cpp).

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <memory>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_b();
// The same with the draws made after start() (Magnetic Field's arcs as they
// come, the rays' and arcs' shake and colours each frame) taken from `rand`
// instead of the group's own engine (tests pass |_| 0 as rustnarok's do).
[[nodiscard]] std::unique_ptr<Prim> make_group_b(std::function<std::uint32_t(std::uint32_t)> rand);

namespace group_b {
// rn fx/prims/guard.rs dome_alpha, dome_grow, dome_turn (lines 204-220).
[[nodiscard]] float dome_alpha(std::uint32_t n);
[[nodiscard]] float dome_grow(std::uint32_t n);
[[nodiscard]] float dome_turn(float facing, std::uint32_t n);
// rn fx/prims/shards.rs coin_alpha (line 64).
[[nodiscard]] float coin_alpha(std::uint32_t n);
// rn fx/prims/burst.rs alpha (line 183).
[[nodiscard]] float burst_alpha(std::uint32_t n, float start, float step, float max, std::uint32_t fade, std::uint32_t life);
// rn fx/prims/circle.rs turn, half, venom_alpha, venom_half (lines 66-86).
[[nodiscard]] float circle_turn(float first, std::uint32_t n);
[[nodiscard]] float circle_half(std::uint32_t n);
[[nodiscard]] float venom_alpha(std::uint32_t n);
[[nodiscard]] float venom_half(std::uint32_t n);
// rn fx/prims/first.rs ring_half(a, 17) = detecting_half (line 1034).
[[nodiscard]] float detecting_half(std::uint32_t a);
// rn fx/prims/first.rs ring_half (line 1039): SIDE_SLIDE uses slow = 10.
[[nodiscard]] float ring_half(std::uint32_t a, std::uint32_t slow);
// rn fx/prims/radar.rs heading (line 84).
[[nodiscard]] int radar_heading(float facing);
// rn fx/prims/mechanic.rs profile (line 59).
[[nodiscard]] float profile(std::uint32_t s);
// rn fx/prims/tanji.rs bearing (line 40).
[[nodiscard]] int bearing(float dx, float dz);
// rustnarok screen-pixel quad corners (y down, in effects.rs QUAD_UV order
// (0,0), (1,0), (1,1), (0,1)) as Square::corners (world units, y up, in the
// order (0,0), (1,0), (0,1), (1,1)): 7 px a world unit (PIXELS_PER_UNIT).
[[nodiscard]] std::array<std::array<float, 2>, 4> from_screen(const std::array<std::array<float, 2>, 4>& px);
} // namespace group_b

} // namespace fx_proc
