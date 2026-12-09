#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <set>
#include <vector>

// The halo and after-images a unit's statuses put on its body, after
// roBrowserLegacy src/Renderer/Entity/EntityRender.js (renderElement picks
// the options, renderSecondBody draws them) and EntityState.js
// (_stateToVirtue: which EFST turns on which OPT3 bit). body_effects.cpp
// draws them.
namespace second_body {

// EFST numbers (roBrowserLegacy src/DB/Status/StatusConst.js; the same in
// rathena src/map/status.hpp efst_type).
inline constexpr std::uint32_t efst_assumptio = 110, efst_assumptio2 = 473;
inline constexpr std::uint32_t efst_bunsinjyutsu = 207, efst_hallucination_walk = 334;

struct Options {
    bool halo = false;  // enableHalo: OPT3 ASSUMPTIO
    bool trail = false; // enableTrail: OPT3 ENERGYCOAT, BUNSIN, HALLUCINATIONWALK, QUICKEN, OVERTHRUST,
                        // EXPLOSIONSPIRITS or BERSERK
    // blurType: BUNSIN 5, else HALLUCINATIONWALK 3, else the entity's
    // _blurType (only EF_MAKEBLUR sets it, to 1) or 1. roBrowserLegacy has
    // no status giving 4; it stays reachable through blur_test.
    int blur_type = 1;
};
// statuses: the EFST on the unit (may be null). blur_test, when set,
// forces enableTrail with that blurType (--blur-test, this project's test
// switch).
[[nodiscard]] Options from_statuses(const std::set<std::uint32_t>* statuses, std::optional<int> blur_test = {});

// renderSecondBody's trail rules for one blur type.
struct Rule {
    double interval_ms = 80;    // 560 for 3 and 5
    std::size_t max_shots = 5;  // 1 for 4 (performanceMode halves it; not used here)
    double duration_ms = 400;   // 800 for 3 and 4
    bool white = false;         // 3, 4, 5: white instead of the body's colour
    bool expires = true;        // 4 keeps its one picture
};
[[nodiscard]] Rule rule(int blur_type);
// Whether to take a new snapshot this frame: 1 and 3 while walking, 4 once,
// 5 while attacking (or using a skill), each at most once per interval.
[[nodiscard]] bool capture(int blur_type, bool walking, bool attacking, std::size_t shots, double since_last_ms);
// A snapshot's alpha at age ms: 0.4 (1 - age / duration), doubled for 3;
// nothing when it is too old or below 0.05 (except type 4).
[[nodiscard]] std::optional<float> alpha(int blur_type, double age_ms);

// status-fx: two more statuses that leave copies of the unit behind it, after
// rustnarok-client (MIT OR Apache-2.0) src/actor.rs (roBrowserLegacy draws
// neither): Kagemusya (KG_KAGEMUSYA, EFST 656, effect 1004 KAGEMUSYA, line
// 2414) and Warg Dash (RA_WUGDASH, EFST 358, its blur 166, effects.txt line
// 5510; WARG_DASH, line 2705).
inline constexpr std::uint32_t efst_wugdash = 358, efst_kagemusya = 656;
enum class Ghost { shadow, dash };
struct GhostRule {
    std::uint32_t every_ticks; // a copy every this many 16 ms ticks
    std::array<float, 3> tint; // 0..1, the copy's colour
    float behind;              // world units behind the unit's facing
};
// actor.rs SHADOW_TINT #C0C0C0 / SHADOW_BEHIND 5 (lines 2416-2417), a copy
// every tick (step_blur, line 2914); Warg Dash: blur_colour [225, 225, 255]
// (line 2694) and a copy every 10 ticks, moving or not (line 2969).
[[nodiscard]] GhostRule ghost_rule(Ghost kind);
// The copies the unit's statuses leave (Kagemusya first).
[[nodiscard]] std::vector<Ghost> ghosts(const std::set<std::uint32_t>* statuses);
// The effect ID a ghost status stands for (rustnarok effects.txt `status`
// rows: 656 -> 1004 line 5532, 358 -> 166 line 5510); 0 for other statuses.
// Drawn on the body here, not as an effect: the skill sweep counts it as
// played (sweep/skill_sweep.cpp observe).
[[nodiscard]] int ghost_effect(std::uint32_t efst);
// A copy's alpha (0..1) at its age: actor.rs shadow_alpha (line 2668),
// 100 - 16 (t + 1) of 255, and ghost_alpha (line 2685), 180 - 8 (t + 1),
// t the whole ticks since it was left; nothing once it reaches 0.
[[nodiscard]] std::optional<float> ghost_alpha(Ghost kind, double age_ms);
// Where a copy stands from the feet (x, z), behind a unit facing direction
// (0 south, as actor.rs leave_ghost line 3000 turns it).
[[nodiscard]] std::array<float, 2> ghost_offset(Ghost kind, unsigned direction);

} // namespace second_body
