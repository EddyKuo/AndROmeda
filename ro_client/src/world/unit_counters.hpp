#pragma once

// Small per-unit counters the map server sends to the area or the master:
// a summon's HP bar (ZC_SUMMON_HP_INIT 0x0b6b / ZC_SUMMON_HP_UPDATE 0x0b6c)
// and the Shadow Scars on a unit (ZC_TARGET_SPIRITS 0x0b68). Pure logic, no
// GL, so ro_client/tests/unit_counters_test.cpp can check it.

#include <cstdint>
#include <map>

namespace summon_bars {

// rathena map.hpp:499: SP_HP is 5 (the only VarId clif_summon_hp_bar sends,
// clif.cpp:23539-23556).
inline constexpr std::uint16_t var_hp = 5;

struct Bar {
    std::int32_t hp = 0;
    std::int32_t max_hp = 0;
};

// clif_summon_init (rathena clif.cpp:23520-23537): to the master when an ABR
// or bionic summon (AI_ABR / AI_BIONIC) comes into view (clif_spawn BL_MOB,
// clif.cpp:1735-1736), with its HP and max HP.
inline void init(std::map<std::uint32_t, Bar>& bars, std::uint32_t id, std::uint32_t hp, std::uint32_t max_hp) {
    bars[id] = {std::int32_t(hp), std::int32_t(max_hp)};
}

// clif_summon_hp_bar (clif.cpp:23539-23556; mob.cpp:2786-2788 on damage,
// 3878-3881 on heal): the new HP. A var other than SP_HP, or a summon never
// initialised (no max HP to draw against), changes nothing.
[[nodiscard]] inline bool update(std::map<std::uint32_t, Bar>& bars, std::uint32_t id, std::uint16_t var,
                                 std::uint32_t value) {
    if (var != var_hp) return false;
    const auto found = bars.find(id);
    if (found == bars.end()) return false;
    found->second.hp = std::int32_t(value);
    return true;
}

} // namespace summon_bars

namespace shadow_scars {

// EF_CRITICALWOUND (roBrowserLegacy src/DB/Effects/EffectConst.js:689), the
// effect rustnarok-client plays when a unit's Shadow Scars rise
// (src/fx/effects.rs:2588-2589, src/events.rs:1380-1386; MIT OR Apache-2.0).
inline constexpr std::uint32_t effect_rise = 677;
// EFST_SHADOW_SCAR (rathena status.hpp efst_type, counted: 1195). rathena sends
// ZC_TARGET_SPIRITS only when a scar is added (unit_addshadowscar,
// unit.cpp:4258-4276); the last one running out ends SC_SHADOW_SCAR
// (unit_shadowscar_timer, unit.cpp:4247-4248), so its icon going off clears
// the count.
inline constexpr std::uint32_t efst_shadow_scar = 1195;

// rustnarok-client src/main.rs:4333-4336 shadow_scars_rose: keep the new
// amount; true when it went up (an effect to play). 0 forgets the unit.
[[nodiscard]] inline bool set(std::map<std::uint32_t, std::uint16_t>& scars, std::uint32_t unit,
                              std::uint16_t amount) {
    const auto found = scars.find(unit);
    const std::uint16_t last = found == scars.end() ? 0 : found->second;
    if (amount == 0) scars.erase(unit);
    else scars[unit] = amount;
    return amount > last;
}

} // namespace shadow_scars
