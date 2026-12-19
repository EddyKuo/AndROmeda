// skill-sweep: the steps before a skill that only works in a combo or on a
// trap (rathena SC_COMBO, SC_SMA, SC_USE_SKILL_SP_SPA, TargetType Trap). The
// Driver (skill_sweep.cpp) runs them after the target is found and casts the
// row's skill when they are done. No SDL / OpenGL here (tests/skill_sweep_test.cpp).
#pragma once

#include <cstdint>
#include <string>
#include <utility>
#include <vector>

namespace client::skill_sweep {

struct ComboStep {
    enum class Kind {
        say,          // a GM command (text)
        stance_on,    // cast skill on the hero unless status (EFST) is on; wait until it is
        stance_off,   // cast skill on the hero when status is on (a toggle: it goes off)
        attack,       // normal-attack the target until a combo window opens
                      // (skill: the Taekwon kick that must be made ready, 0: ZC_COMBODELAY)
        combo,        // cast skill on the target, wait for its ZC_COMBODELAY
        status,       // cast skill on the target, wait until status is on the hero, then wait_ms
        trap,         // place trap skill two cells from the hero, wait for its skill unit
    };
    Kind kind = Kind::say;
    std::uint16_t skill = 0;
    std::uint32_t status = 0; // EFST (roBrowserLegacy src/DB/Status/StatusConst.js)
    std::string text;
    int wait_ms = 0;
};

// The steps before skill (empty: none, cast as usual).
[[nodiscard]] std::vector<ComboStep> combo_chain(std::uint16_t skill);

// The monster to cast skill on: usual (--sweep-mob, DUMMY_100), or one that
// is not status immune for the skills that do nothing on such a target.
// DUMMY_100 is Class Boss (rathena db/re/mob_db.yml Id 2410), which
// mob.cpp MobDatabase::loadingFinished turns into MD_STATUSIMMUNE.
[[nodiscard]] std::uint32_t target_mob(std::uint16_t skill, std::uint32_t usual);

// Items to carry for a skill whose answer is a list of what can be made
// from them (rathena clif.cpp clif_arrow_create_list,
// clif_elementalconverter_list: an empty list opens nothing). Item ID, amount.
[[nodiscard]] std::vector<std::pair<std::uint32_t, int>> list_materials(std::uint16_t skill);

// How long a step may take before the sweep gives up on it and casts anyway.
[[nodiscard]] int combo_step_timeout_ms(const ComboStep& step);

// combo-window: the next skill goes this long after the window's delay ends
// (inference: the packet's trip to the client and the request's back to the
// server are well under rathena's 300 ms after the delay, status.cpp SC_COMBO).
inline constexpr double combo_cast_margin_ms = 60;

} // namespace client::skill_sweep
