#pragma once

// A unit's shield look, and how often a part the doll cannot draw is logged.
//
// rathena 1c33058 map_session_data::update_look (src/map/pc.cpp LOOK_SHIELD)
// sends the left hand's item_data view_id when set (only an AliasName sets it,
// src/map/itemdb.cpp), else the item ID (nameid). So a modern shield such as
// 460040 arrives as its item ID, a class number (1 Guard .. 4 Mirror Shield)
// only for aliased items or old saves. roBrowserLegacy 2f9a9d6c
// src/DB/Items/EquipmentRules.js:
//  - getShieldViewID: up to 500 the ID itself, else the item's ClassNum.
//  - getShieldPath: an item ID above 2000 first uses a sprite named after the
//    item (data/sprite/방패/<job>/<job>_<sex>_<id>_방패), else the view ID's
//    ShieldTable name; src/Renderer/Entity/EntityView.js UpdateGeneric
//    retries with getShieldViewID when the item sprite does not load.
//  - isShield / isShieldItem: an ID above 500 outside the shield item ranges
//    (2100-2199, 28900-28999, 460000-469999) is an off-hand weapon of a
//    dual wielder; getShieldPath then returns getWeaponPath. Our appearance
//    table has no off-hand weapon sprites in the shield slot yet, so such a
//    look draws nothing here.
// AppearanceDb::equip_id does the item-sprite-then-ClassNum part.

#include "ro/appearance.hpp"

#include <cstdint>
#include <set>
#include <tuple>
#include <utility>

namespace doll_look {

// isShield(id) without the off-hand flag: 1..500, an item the table puts in
// the shield slot, or an ID in the official client's shield item ranges.
[[nodiscard]] bool is_shield(const ro::AppearanceDb& db, std::uint32_t look);

// The Appearance ID for the doll's shield slot: 0 for nothing (no shield or an
// off-hand weapon), a class number as sent, a shield item as its own sprite
// or its ClassNum, else the look as sent (resolve() then lists it as skipped).
[[nodiscard]] std::uint32_t shield_id(const ro::AppearanceDb& db, std::uint32_t look, ro::BodyVariant variant,
                                      std::uint32_t body);

// Skipped parts and palettes are reported once per (slot, ID) for the whole
// run, not on every look refresh: the first unit to show it is named, later
// ones are counted silently. inference: the client has no other log level.
class SkipLog {
public:
    // True the first time this slot and ID are seen.
    [[nodiscard]] bool first(ro::DollSlot slot, std::uint32_t id, bool palette = false);
    [[nodiscard]] std::size_t size() const { return seen_.size(); }

private:
    std::set<std::tuple<bool, ro::DollSlot, std::uint32_t>> seen_;
};

} // namespace doll_look
