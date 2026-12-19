#pragma once

// A cast that was cancelled (ZC_DISPEL; skill-polish,
// docs/9-archive/94-client-features/skill-polish.md §2). roBrowserLegacy
// src/Engine/MapEngine/Entity.js onEntityCastCancel:
//  - EffectManager.remove(null, GID, [12, 1709, 54, 55, 56, 57, 58, 59, 830,
//    2368, 454, 60, 513, 831, 840, 841, 842, 843, 845]): those effect IDs
//    whose owner (EF_Init_Par ownerAID) is the caster;
//  - EffectManager.removeCastLoops(GID) (src/Renderer/EffectManager.js): every
//    row marked castLoop whose owner is the caster;
//  - LockOnTarget / MagicTarget / MagicRing owned by the caster (EF_LOCKON
//    is owned by the cast's target in onEntityCastSkill, so it stays, as in
//    JS).

#include "effects/effect_order.hpp"

#include "ro/appearance.hpp"

#include <cstdint>
#include <string_view>

namespace cast_cancel {

// Entity.js onEntityCastCancel's list.
[[nodiscard]] bool listed(std::string_view effect_id);
// Whether the playing row goes when the caster's cast is cancelled.
[[nodiscard]] bool removes(const ro::EffectRow& row, const effect_order::Tag& tag, std::uint32_t caster);

// fx-rest: whether a skill packet (ZC_NOTIFY_SKILL, ZC_USE_SKILL,
// ZC_NOTIFY_GROUNDSKILL) ends the caster's cast bar. roBrowserLegacy keeps the
// bar until it runs out or ZC_DISPEL comes (Entity.js onEntityCastCancel is
// its only cast.clean()); this client ends it early only when the packet is
// the cast skill itself, so another skill's packet in the middle of a cast
// (an autocast, a status skill, AG_ASTRAL_STRIKE's hits) leaves the bar.
[[nodiscard]] constexpr bool ends_cast(std::uint16_t cast_skill, std::uint16_t packet_skill) {
    return cast_skill == packet_skill;
}

} // namespace cast_cancel
