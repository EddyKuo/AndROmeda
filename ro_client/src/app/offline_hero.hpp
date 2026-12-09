#pragma once

#include <cstdint>
#include <optional>

// fx-func: offline (no server) the hero has no unit ID, so effects that act
// on a unit (FUNC Body, CasterStrobe, CasterMarks, Talk, the attachedEntity
// rows) had nothing to follow under --effect-test / --effect-sweep. They are
// played on the hero under this stand-in ID instead, the same one
// --lock-on-test and --status-test use (client_stack.cpp, render_world.cpp).
inline constexpr std::uint32_t offline_hero_unit = 0xfffffffeu;

// The unit an --effect-test / --effect-sweep play is on: none on a chosen
// cell (--effect-cell), the hero online (its own ID) and offline (the
// stand-in).
[[nodiscard]] constexpr std::uint32_t effect_test_unit(std::optional<std::uint32_t> online_self, bool on_cell) {
    if (on_cell) return 0;
    return online_self ? *online_self : offline_hero_unit;
}

// Whether an effect's owner is the hero (EffectTable.js 295 / 296 Talk).
[[nodiscard]] constexpr bool is_hero_unit(std::uint32_t unit, std::optional<std::uint32_t> online_self) {
    return unit != 0 && unit == (online_self ? *online_self : offline_hero_unit);
}
