#pragma once

// When a skill's effects play around a damage packet, and the bow's normal
// attack timing (skill-hit-items).
//
// roBrowserLegacy src/Engine/MapEngine/Entity.js onEntityUseSkillToAttack and
// onEntityAction, src/Renderer/EffectManager.js spamSkill / spamSkillHit /
// spamSkillBeforeHit / spamSkillRelease / spamSkillDamage / spamSkillSuccess,
// src/Renderer/Effects/ArrowFlight.js bowAttackTiming, and
// src/DB/Items/EquipmentRules.js getPCAttackMotion / isBow.

#include "ro/appearance.hpp"

#include <cstdint>
#include <functional>
#include <string>
#include <vector>

namespace skill_hit {

// Entity.js C_MULTIHIT_DELAY (PLUSATTACKED_MOTIONTIME): the gap between the
// hits of one packet.
inline constexpr double multi_hit_delay_ms = 200;

// One list of effect IDs to play: on the caster or on the target, delay_ms
// after the packet arrived (EffectManager.spam startTick - Renderer.tick).
// hits: EF_Init_Par hitCount (spamSkillDamage hands the packet's count).
struct Cue {
    const std::vector<std::string>* ids = nullptr;
    bool on_caster = false;
    double delay_ms = 0;
    int hits = 1;
};

// What onEntityUseSkillToAttack looks at in ZC_NOTIFY_SKILL.
struct SkillDamage {
    bool source_known = false, target_known = false; // EntityManager.get found them
    bool same_unit = false;                           // srcEntity == dstEntity
    int action = 0;                                   // SkillAction (5 SPLASH, 6 SKILL)
    std::int64_t damage = 0;
    int count = 1;          // the packet's hit count
    int attack_motion = 0;  // attackMT (ms), clamped to 1..9999 as Entity.js does
};

// The cues for one damage packet, in the order Entity.js spams them:
//  - for every hit i (only when the target is in sight, the packet has
//    damage, and it is not a skill on oneself): beforeHitEffectId (target) and
//    beforeHitEffectIdOnCaster at 200 i; then at attackMT + 200 i
//    hitEffectId (only hit 0 with hitEffectOnce), firstHitEffectId (hit 0)
//    on the target and hitEffectIdOnCaster on the caster;
//  - damageEffectIdOnCaster / damageEffectIdOnTarget at once;
//  - when both units are in sight and the action is not SPLASH:
//    releaseEffectId on the target at once, effectId on the target and
//    effectIdOnCaster on the caster at attackMT (spamSkill).
[[nodiscard]] std::vector<Cue> damage_cues(const ro::SkillEffects& effects, const SkillDamage& packet);

// spamSkillSuccess, the parts picked by level: successEffectIdOnCasterByLevel
// and successEffectIdOnTargetByLevel (index level - 1, a level past the end
// plays the last; nothing for level 0). Returned as one-ID lists in out.
struct LevelPick {
    std::string id;
    bool on_caster = false;
};
[[nodiscard]] std::vector<LevelPick> success_by_level(const ro::SkillEffects& effects, int level);

// EquipmentRules.js isBow: BOW (11) and the bows WeaponTypeExpansion maps
// to it (CrossBow 73, Arbalest 74, Kakkung 75, Hunter_Bow 76, Bow_Of_Rudra 77).
[[nodiscard]] bool is_bow(std::uint32_t weapon_type);

// WeaponQueries.js getWeaponType(id, realType = true): a unit's weapon look
// is either a weapon type (view) or, from rathena at this PACKETVER, the
// item ID; an item is looked up by its ClassNum (iteminfo), then by the JS
// item ID ranges. WeaponTypeExpansion applies to both (db.weapon_type).
[[nodiscard]] std::uint32_t weapon_type_of(const ro::AppearanceDb& db, std::uint32_t weapon);

// EquipmentRules.js getPCAttackMotion for a single weapon: 5.85 for a male
// (sex 1) Novice, Super Novice or Hyper Novice, else 6. The dual-wield and
// Assassin cases are left out: neither can hold a bow (推論: only used for
// bows here).
[[nodiscard]] double pc_attack_motion(std::uint32_t job, std::uint8_t sex);

// ArrowFlight.js bowAttackTiming: the arrow leaves at the attack motion's hit
// frame (hitFrame x motionSpeed frames of 24 ms) and the hit lands 8 arrow
// frames (192 ms) later. Entity.js: motionSpeed = attackMT / 432
// (AVG_ATTACK_SPEED), attackMT capped at 864 (MAX_ATTACKMT).
struct BowTiming {
    double release_ms = 0, hit_ms = 0;
};
[[nodiscard]] BowTiming bow_attack_timing(double hit_frame, double motion_speed);
[[nodiscard]] BowTiming bow_attack_for(std::uint32_t job, std::uint8_t sex, int attack_motion_ms);

// Things to do later, in order of their time: the client's startTick
// (Renderer.tick + delay) for work that this project does at once otherwise.
template <class... Args>
class Deferred {
public:
    void at(double due_ms, std::function<void(Args...)> run) { items_.push_back({due_ms, std::move(run)}); }
    // Runs (and drops) everything due by now; what it adds runs next time.
    void run_due(double now_ms, Args... args) {
        auto items = std::move(items_);
        items_.clear();
        std::vector<Item> later;
        for (auto& item : items) {
            if (item.due_ms <= now_ms) item.run(args...);
            else later.push_back(std::move(item));
        }
        for (auto& item : items_) later.push_back(std::move(item));
        items_ = std::move(later);
    }
    void clear() { items_.clear(); }
    [[nodiscard]] std::size_t size() const { return items_.size(); }

private:
    struct Item {
        double due_ms;
        std::function<void(Args...)> run;
    };
    std::vector<Item> items_;
};

} // namespace skill_hit
