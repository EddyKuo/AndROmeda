#pragma once
// Whether a unit's name and HP bar are still drawn over it.
//
// roBrowserLegacy Entity.js remove(VT.DEAD) (behaviour only, GPL): a dead
// monster, NPC or summon plays DIE and fades over remove_delay 5000 ms, but
// clean() takes its life bar and name display away at once; a player keeps
// them (no clean for TYPE_PC) while lying dead. Without this the dead
// Poring's bar and name stayed on and followed the DIE frames' sprite top,
// which climbs up the screen as the body falls apart (report 2026-12-14:
// "HP 往上跑" after killing a Poring).
namespace client::unit_labels {

/// fading: the unit is in its remove fade (Online::start_death set remove_in_ms).
[[nodiscard]] constexpr bool shown(bool player, bool fading) { return player || !fading; }

} // namespace client::unit_labels
