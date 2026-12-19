#pragma once

// fx-proc group i (client batch 11): effects the effect table had no rows for
// and rustnarok-client (MIT OR Apache-2.0) draws in code: Sprinkle Sand's
// specks (310, fx/prims/first.rs), Shadow Trampling's square (991) and
// Swirling Petal's cherry petals (1002, fx/world_fx/ninja.rs); and from
// open-midgard's behaviour Ki Explosion's bands (514). See the .cpp.

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <memory>
#include <vector>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_i();
// With the draws taken from `rand` (tests pass |_| 0 as rustnarok's do).
[[nodiscard]] std::unique_ptr<Prim> make_group_i(std::function<std::uint32_t(std::uint32_t)> rand);

namespace group_i {
// rn fx/prims/first.rs sparkle_alpha (line 178): 0 at age 1, +15 a tick to
// 135 at age 10, then 3 less a tick.
[[nodiscard]] float sparkle_alpha(std::uint32_t a);
// Client batch 12: EF_GI_EXPLOSION (514) band `band` (0..3) on tick `process`
// (1..300): triangles {x, y, z, u, v} round the feet (open-midgard
// RenderHealCasting behaviour; see the .cpp).
[[nodiscard]] std::vector<std::array<float, 5>> gi_band(int band, int rot_start, std::uint32_t process);
} // namespace group_i

} // namespace fx_proc
