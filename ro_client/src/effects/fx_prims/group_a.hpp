#pragma once

// fx-proc group a: the Monk line's and the Taekwon kicks' shapes drawn in code,
// ported from rustnarok-client (MIT OR Apache-2.0) src/fx/prims/brawl.rs and
// src/fx/prims/kicks.rs (see the .cpp for each piece's source line).
//
// Effect IDs: 330 HIT_LINE, 429 HIT_LINE_TURN, 431 HIT_LINE_DOWN, 435
// STORM_KICK, 439 CHEMICAL, 442 RUN_START, 443 RUN_STATUS, 460
// HURRICANE_RAGE, 461 SEVEN_WIND, 548 RED_HIT, 623 PIERCING_LINES, 894
// GROUND_SHAKE.

#include "effects/fx_proc_types.hpp"

#include <cstdint>
#include <memory>
#include <utility>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_a();

// The pure numbers of the ported prims (exposed for the test).
namespace group_a {
// rn fx/prims/tanji.rs bearing: the whole degrees of (dx, dz), 0 along +x, 180 for no length.
[[nodiscard]] int bearing(float dx, float dz);
// brawl.rs hop_state: the head phase and hop count of a Storm Blast line at age e.
[[nodiscard]] std::pair<float, std::uint32_t> hop_state(int e);
// kicks.rs line_alpha and print_alpha.
[[nodiscard]] int line_alpha(int start, std::uint32_t n);
[[nodiscard]] int print_alpha(std::uint32_t n);
// brawl.rs tornado_alpha, wisp_alpha, strip_alpha, gold_alpha, disc_half, disc_alpha.
[[nodiscard]] float tornado_alpha(std::uint32_t a);
[[nodiscard]] float wisp_alpha(std::uint32_t a);
[[nodiscard]] float strip_alpha(std::uint32_t a);
[[nodiscard]] float gold_alpha(std::uint32_t a);
[[nodiscard]] float disc_half(std::uint32_t n);
[[nodiscard]] float disc_alpha(float rise, std::uint32_t n);
} // namespace group_a

} // namespace fx_proc
