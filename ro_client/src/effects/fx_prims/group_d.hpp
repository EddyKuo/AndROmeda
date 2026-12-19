#pragma once

// fx-proc group d: rustnarok-client (MIT OR Apache-2.0) src/fx/prims/
// cells.rs, ground.rs, walls.rs, spray.rs, wheels.rs, balls.rs,
// boomerang.rs, stone.rs, elemental.rs and monk.rs, for the effect IDs in
// group_d.cpp's list (see the .cpp for each piece's source line).

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <memory>

namespace fx_proc {
[[nodiscard]] std::unique_ptr<Prim> make_group_d();

// Pure pieces kept public for the tests.
namespace group_d {
// cells.rs sheet_profile: a sheet's rim height at point s (0..20), age n.
[[nodiscard]] float sheet_profile(std::uint32_t s, std::uint32_t n);
// cells.rs BlastKind::ticks: 4 a frame, the last frame not shown (92 or 32).
[[nodiscard]] std::uint32_t blast_ticks(int id);
// crowds.rs planted_alpha.
[[nodiscard]] float planted_alpha(std::uint32_t n, std::uint32_t life);
// ground.rs potion_height / potion_alpha / potion_spin / flash_size.
[[nodiscard]] float potion_height(std::uint32_t n);
[[nodiscard]] float potion_alpha(std::uint32_t n);
[[nodiscard]] float potion_spin(float spin, std::uint32_t n);
[[nodiscard]] std::array<float, 2> flash_size(std::uint32_t t);
// ground.rs padded_square: rustnarok pixel corners (y down) in QUAD_UV order.
[[nodiscard]] std::array<std::array<float, 2>, 4> padded_square(float spin, float half, bool mirrored);
// rustnarok pixel corners (y down, effects.rs QUAD_UV order (0,0),(1,0),(1,1),(0,1))
// to Square::corners (world units, y up, order (0,0),(1,0),(0,1),(1,1)).
[[nodiscard]] std::array<std::array<float, 2>, 4> eye_corners(const std::array<std::array<float, 2>, 4>& pixels);
// spray.rs dot_distance / dot_alpha.
[[nodiscard]] float dot_distance(std::uint32_t n);
[[nodiscard]] float dot_alpha(std::uint32_t n);
// tanji.rs bearing, boomerang.rs heading, actor.rs step_rot.
[[nodiscard]] int bearing(float dx, float dz);
[[nodiscard]] int heading(float dx, float dz);
[[nodiscard]] float step_rot(float dx, float dz);
// balls.rs fist_action, monk.rs claw_action.
[[nodiscard]] int fist_action(int d);
[[nodiscard]] int claw_action(std::uint32_t d);
// fx-rest: rn fx/prims/balls.rs fire_ball_turn (line 74): a ball's turn on the screen, whole degrees.
[[nodiscard]] float fire_ball_turn(float bearing, float yaw);
} // namespace group_d
} // namespace fx_proc
