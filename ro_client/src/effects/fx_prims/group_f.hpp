#pragma once

// status-fx group f: the status looks rustnarok-client (MIT OR Apache-2.0)
// draws in code and this client did not: the Star Emperor's stance glyphs
// (1214-1217, fx/world_fx/star.rs), Moonlight Fantasy's fog puffs (1005,
// fx/world_fx/ninja.rs), Tuna Party's tuna (1097, fx/world_fx/summoner.rs),
// Zangetsu's blue copies (1003, src/actor.rs status_body) and the dark grey
// of Kyomu / Gensou (963, fx/prims/guard.rs). See the .cpp.

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <memory>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_f();

namespace group_f {
// rn world_fx/star.rs Glyphs: glyph i's centre over the feet after n updates
// (radius 8, 10 up, a turn of 0.02 rad an update, 120 degrees apart).
[[nodiscard]] Vec3 glyph_centre(Vec3 feet, int i, std::uint32_t n);
// rn world_fx/ninja.rs Piece::step for the fog (1005): puff i's offset from
// the feet in the camera-yawed frame (x right, y up, z away) and its alpha
// (0..255) after n updates, its bob phase p (whole degrees, drawn 0..359).
struct Puff {
    Vec3 offset;
    float half;  // the square's half side, quad k
    float alpha; // 0..255
};
[[nodiscard]] Puff fog_puff(int i, int k, int p, std::uint32_t n);
// rn world_fx/summoner.rs tuna_frame (line 133): the frame of 8 for the
// orbit angle a (radians) against the camera's longitude (degrees).
[[nodiscard]] int tuna_frame(float a, float longitude);
// rn world_fx/ninja.rs yawed (world_fx.rs line 224): an offset in the
// camera-yawed frame (x along the camera's right on the ground, y up, z away
// from the camera) added to a point; right is the camera's right on the
// ground (x, z).
[[nodiscard]] Vec3 yawed(Vec3 point, Vec3 offset, std::array<float, 2> right);
} // namespace group_f

} // namespace fx_proc
