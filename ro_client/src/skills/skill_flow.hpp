#pragma once

// The skill packets' numbers and messages (skill-flow,
// docs/3-features/32-skills/321-skill-flow.md §2). roBrowserLegacy:
//  - src/Engine/MapEngine/Entity.js onEntityUseSkillToAttack (addDamage),
//    onEntityUseSkill (heal amounts in the level field) and
//    onEntityCastSkill (the cast pose);
//  - src/Engine/MapEngine/Skill.js onSkillResult (the failure message);
//  - src/Renderer/Effects/Damage.js (colours and how long each shows).

#include "ro/texture.hpp"

#include <cstdint>
#include <string>
#include <vector>

namespace skill_flow {

// Damage.TYPE: what a number is, for its colour, time and motion.
enum class Kind : std::uint8_t { damage, heal, miss, combo, combo_final };

struct Number {
    double delay_ms = 0;  // Damage.add startTick - Renderer.tick
    std::int64_t amount = 0;
    Kind kind = Kind::damage;
    bool blue = false;    // Damage.TYPE.COMBO_B (SkillBlueCombo)
};

// ZC_NOTIFY_SKILL: the numbers Entity.js adds. Only with damage, the target
// in sight and not a SKILL action on oneself; one per hit of damage / count
// (floored) at attackMT + 200 i; on a non-player target with count > 1 also
// the running total (COMBO, the last one COMBO_FINAL).
struct SkillDamage {
    std::uint16_t skill = 0;
    std::int64_t damage = 0;
    int count = 1, attack_motion = 0, action = 0;
    bool target_known = false, target_is_player = false, same_unit = false;
};
[[nodiscard]] std::vector<Number> damage_numbers(const SkillDamage& packet);

// Damage.js: how long a number shows (combo 3000, others 1500 ms; the miss
// text moves over 800 ms but stays as long).
[[nodiscard]] double life_ms(Kind kind);
// Damage.add colours: heal green, damage to a player red, combo yellow,
// else white; Damage.color[3] = 1 - perc fades all of them.
[[nodiscard]] ro::Rgba color(Kind kind, bool target_is_player);

// Entity.js onEntityUseSkill: AL_HEAL, AB_HIGHNESSHEAL and AB_CHEAL send the
// amount healed in the level field (rathena skills/acolyte/heal.cpp,
// highnessheal.cpp, coluceoheal.cpp clif_skill_nodamage).
[[nodiscard]] bool heal_in_level(std::uint16_t skill);

// Skill.js onSkillResult: the msgstringtable row for ZC_ACK_TOUSESKILL
// (skill, NUM = btype, cause), 0 for none. 1536 takes the item name and NUM.
[[nodiscard]] int failure_message(std::uint16_t skill, std::int32_t num, int cause);

// Entity.js onEntityCastSkill / onEntityUseSkill / onEntityUseSkillToAttack:
// "<skill name> !!" over the caster's head (srcEntity.dialog.set), except
// for the skills in SkillNameDisplayExclude (hiding, talking, 3rd job extra
// hits). unit_kind is clif_bl_type (0 PC, 1 disguised, 7 pet, 8 homunculus,
// 9 mercenary, 10 elemental show it; monsters do not).
[[nodiscard]] bool shows_skill_name(std::uint16_t skill, int unit_kind);

} // namespace skill_flow
