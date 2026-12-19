#pragma once

// A unit's weapon look (render-gaps, docs/9-archive/94-client-features/render-gaps.md §1).
//
// rathena at this PACKETVER sends the weapon's item ID in the look (for
// example 1701 for a bow), not a view ID, so the doll's weapon slot has to be
// turned into the view the appearance table is keyed by (iteminfo ClassNum,
// named by the client's weapontable.lub). roBrowserLegacy:
//  - src/Renderer/Entity/EntityView.js UpdateGeneric('weapon', 'getWeaponPath',
//    'getWeaponViewID'): first getWeaponPath(val); when that sprite does not
//    load, getWeaponPath(getWeaponViewID(val)); when that is the same path,
//    getWeaponPath(getWeaponType(val, true)) (the base type, keepLook).
//  - src/DB/Items/EquipmentRules.js getWeaponPath: id = getWeaponType(id),
//    then WeaponTable[id] || '_' + id; getWeaponViewID: below WeaponType.MAX
//    the ID itself, else the item's ClassNum, else getWeaponType.
//  - src/DB/Items/WeaponQueries.js getWeaponType.
// Swing and hit sounds go by getWeaponType(id, true) (getWeaponSound,
// getWeaponHitSound): skill_hit::weapon_type_of.

#include "ro/appearance.hpp"

#include <cstdint>
#include <optional>
#include <vector>

namespace weapon_look {

// WeaponType.MAX (src/DB/Items/WeaponType.js).
inline constexpr std::uint32_t weapon_type_max = 103;

// The view IDs UpdateGeneric tries, in order, without repeats:
// getWeaponType(val), getWeaponViewID(val), getWeaponType(val, true).
// Empty for 0 (nothing in hand).
[[nodiscard]] std::vector<std::uint32_t> candidates(const ro::AppearanceDb& db, std::uint32_t weapon);

// The first candidate the table has a sprite for on this body, or nullopt.
[[nodiscard]] std::optional<std::uint32_t> view_for(const ro::AppearanceDb& db, std::uint32_t weapon,
                                                    ro::BodyVariant variant, std::uint32_t body);

// The Appearance ID to put in the doll's weapon slot: view_for, else the look
// as it came (resolve() then lists it as a skipped part, as before).
[[nodiscard]] std::uint32_t doll_id(const ro::AppearanceDb& db, std::uint32_t weapon, ro::BodyVariant variant,
                                    std::uint32_t body);

// getWeaponType(id, true): the weapon type that picks WeaponSoundTable and
// WeaponHitSoundTable entries (0 for bare hands or an unknown item).
[[nodiscard]] std::uint32_t sound_type(const ro::AppearanceDb& db, std::uint32_t weapon);

// EquipmentRules.js getWeaponAction(id, job, sex): the attack motion 0, 1 or
// 2 from src/DB/Jobs/WeaponAction.js (by job, for some jobs also by sex 0
// female / 1 male, then by getWeaponType(id, true)); 0 when not listed.
// Table: weapon_action_table.inc (tools/datagen/gen_weapon_action.py).
[[nodiscard]] int attack_motion(std::uint32_t job, std::uint8_t sex, std::uint32_t weapon_type);
// EntityAction.js setAction(ATTACK) for a player: [ATTACK1, ATTACK2, ATTACK3]
// = action groups 5, 10, 11 (Entity.TYPE_PC). A bow is drawn only in some of
// them (an archer's bow ACT has frames in 32-39 and 80-87 only).
[[nodiscard]] unsigned attack_action(std::uint32_t job, std::uint8_t sex, std::uint32_t weapon_type);

} // namespace weapon_look
