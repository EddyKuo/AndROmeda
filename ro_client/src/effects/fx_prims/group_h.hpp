#pragma once

// fx-proc group h: Reverberation (WM_REVERBERATION, skill 2414) on its target,
// ported from rustnarok-client (MIT OR Apache-2.0):
//   1569: the white note over the target (src/fx/prims/crowds.rs reverb_note)
//         and two violet ring triples at its feet (src/fx/prims/holes.rs reverb);
//   1594: 24 small notes drifting out of the target (src/fx/prims/notes.rs,
//         Kind::Reverb).
// See the .cpp.

#include "effects/fx_proc_types.hpp"

#include <array>
#include <cstdint>
#include <functional>
#include <memory>

namespace fx_proc {

[[nodiscard]] std::unique_ptr<Prim> make_group_h();
// With the random numbers given (tests).
[[nodiscard]] std::unique_ptr<Prim> make_group_h(std::function<std::uint32_t(std::uint32_t)> rand);

namespace group_h {
// rn holes.rs Band: one ring band at a prim age.
struct Band {
    bool active = true;
    int age = 0;
    float radius = 0;
    int alpha = 0;
    float height = 0;
};
// rn holes.rs paced_bands with REVERB's pace (gain 24 to 240, loss 15): the
// three bands after the prim's tick a (a + 1 ticks run).
[[nodiscard]] std::array<Band, 3> reverb_bands(std::uint32_t a);
// rn notes.rs steer: one step toward a target, whole degrees; the new angle
// and whether it got there.
[[nodiscard]] std::pair<int, bool> steer(int current, int target, int step);
// rn crowds.rs note_half / note_height / note_phase.
[[nodiscard]] float note_half(float sigma);
[[nodiscard]] float note_height(float tau);
[[nodiscard]] std::pair<float, float> note_phase(float bob, std::uint32_t n);
} // namespace group_h

} // namespace fx_proc
