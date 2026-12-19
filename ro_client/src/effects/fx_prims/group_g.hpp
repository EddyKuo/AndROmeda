#pragma once

// fx-proc group g: Cold Slower's thrown snowflakes (791 EF_COLDTHROW,
// NC_COLDSLOWER), ported from rustnarok-client (MIT OR Apache-2.0)
// src/fx/prims/snow.rs. See the .cpp.

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <memory>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_g();

namespace group_g {
// rn fx/prims/tanji.rs bearing (line 40): whole degrees of (dx, dz), the
// first degree whose cosine is at most dx / length; 180 for no length.
[[nodiscard]] int bearing(float dx, float dz);
// rn snow.rs Flake::step (line 70): the flake's alpha (0..255) after n steps
// from 0: up 25 a step below n 10, down 5 a step past n 40.
[[nodiscard]] int flake_alpha(std::uint32_t n);
// rn snow.rs flake_corners (line 42): the square's corners in sprite pixels
// (y down), in rustnarok's quad order: uv (0,0), (1,0), (1,1), (0,1).
[[nodiscard]] std::array<std::array<float, 2>, 4> flake_corners(float r, float spin);
} // namespace group_g

} // namespace fx_proc
