#pragma once

// fx-rest group e: rustnarok-client (MIT OR Apache-2.0) src/fx/world_fx
// sprite cards (star.rs soul sprites, ninja.rs Kunai Explosion's burst,
// summoner.rs catnip meteors) and the status bodies of src/actor.rs
// status_body (Marionette's pink glow). See the .cpp.

#include "effects/fx_proc_types.hpp"

#include <cstdint>
#include <memory>
#include <optional>
#include <vector>
#include <array>
#include <cstddef>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_e();

namespace group_e {
// rn world_fx card stepping: the frame shown on tick e for `delay` ticks a
// frame (world_fx.rs Card::step), nullopt past the last of `frames` when it
// stops at its end (End::Stop).
[[nodiscard]] std::optional<int> card_frame(std::uint32_t e, std::uint32_t delay, int frames, bool stops);
// rn fx/effects.rs Band (line 1418), without the arc (the blooms are whole circles).
struct Band {
    float turn, radius, lean, height, alpha;
};
// rn effects.rs aura_ticks (line 1624) for 564 and 826 with no cast time.
[[nodiscard]] std::uint32_t aura_ticks(int id);
// rn effects.rs bloom (line 1769) for 12-style auras (gain 10, restart lean 74).
[[nodiscard]] std::optional<Band> bloom(std::size_t set, std::size_t band, std::uint32_t ticks, std::uint32_t age);
// rn effects.rs band_mesh (line 1444) with bloom_height (line 1799): 120 corners.
void band_corners(Vec3 at, const Band& band, std::size_t index, std::uint32_t age, std::vector<std::array<float, 5>>& out);
} // namespace group_e

} // namespace fx_proc
