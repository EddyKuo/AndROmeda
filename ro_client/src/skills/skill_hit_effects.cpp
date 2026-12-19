#include "skills/skill_hit_effects.hpp"

#include <algorithm>

namespace skill_hit {

std::vector<Cue> damage_cues(const ro::SkillEffects& effects, const SkillDamage& packet) {
    std::vector<Cue> cues;
    const auto add = [&](const std::vector<std::string>& ids, bool on_caster, double delay, int hits = 1) {
        if (!ids.empty()) cues.push_back({&ids, on_caster, delay, hits});
    };
    const double attack = std::clamp(packet.attack_motion, 1, 9999); // Entity.js: "FIXME: cap value ?"
    // Entity.js: if (pkt.damage && target && !(srcEntity == dstEntity && pkt.action == SkillAction.SKILL))
    constexpr int action_skill = 6, action_splash = 5;
    if (packet.target_known && packet.damage != 0 && !(packet.same_unit && packet.action == action_skill)) {
        for (int i = 0; i < packet.count; ++i) {
            // spamSkillBeforeHit(SKID, targetID, Renderer.tick + C_MULTIHIT_DELAY * i, AID)
            const double before = multi_hit_delay_ms * i;
            add(effects.before_hit, false, before);
            add(effects.before_hit_on_caster, true, before);
            // addDamage(i, Renderer.tick + attackMT + C_MULTIHIT_DELAY * i) -> spamSkillHit
            const double at = attack + multi_hit_delay_ms * i;
            if (effects.hit_once && i > 0) continue;
            add(effects.hit, false, at);
            if (i == 0) add(effects.first_hit, false, at);
            add(effects.hit_on_caster, true, at);
        }
    }
    // spamSkillDamage(SKID, targetID, Renderer.tick, AID, undefined, count)
    const int hits = std::max(packet.count, 1);
    add(effects.damage_on_caster, true, 0, hits);
    add(effects.damage_on_target, false, 0, hits);
    // if (srcEntity && dstEntity && pkt.action != SkillAction.SPLASH)
    if (packet.source_known && packet.target_known && packet.action != action_splash) {
        add(effects.release, false, 0);           // spamSkillRelease(..., Renderer.tick, ...)
        add(effects.on_target, false, attack);    // spamSkill(..., Renderer.tick + attackMT, ...)
        add(effects.on_caster, true, attack);
    }
    return cues;
}

std::vector<LevelPick> success_by_level(const ro::SkillEffects& effects, int level) {
    std::vector<LevelPick> out;
    if (level <= 0) return out;
    const auto pick = [&](const std::vector<std::string>& list, bool on_caster) {
        if (list.empty()) return;
        const auto& id = list[std::size_t(std::min<std::size_t>(std::size_t(level), list.size()) - 1)];
        if (!id.empty() && id != "0") out.push_back({id, on_caster}); // JS: if (effectId)
    };
    pick(effects.success_on_caster_by_level, true);
    pick(effects.success_on_target_by_level, false);
    return out;
}

std::uint32_t weapon_type_of(const ro::AppearanceDb& db, std::uint32_t weapon) {
    constexpr std::uint32_t type_max = 103; // WeaponType.MAX
    const auto real = [&](std::uint32_t type) {
        const auto mapped = db.weapon_type(type); // WeaponTypeExpansion, else the type (0 past 30)
        return mapped ? mapped : type;
    };
    if (weapon < type_max) return real(weapon);
    if (const auto item = db.item_appearance(weapon)) return real(item->view_id);
    // Not in the item table: the JS ranges by item ID.
    for (const std::uint32_t id : {13157u, 13158u, 13159u, 13172u, 13177u}) if (weapon == id) return 19; // GUN_GATLING
    for (const std::uint32_t id : {13154u, 13155u, 13156u, 13167u, 13168u, 13169u, 13173u, 13178u})
        if (weapon == id) return 20; // GUN_SHOTGUN
    for (const std::uint32_t id : {13160u, 13161u, 13162u, 13174u, 13179u}) if (weapon == id) return 21; // GUN_GRANADE
    struct Range {
        std::uint32_t min, max, type;
    };
    static constexpr Range ranges[]{{1100, 1149, 2},   {1150, 1199, 3},   {1200, 1249, 1},   {1250, 1299, 16},
                                    {1300, 1349, 6},   {1350, 1399, 7},   {1400, 1449, 4},   {1450, 1499, 5},
                                    {1500, 1549, 8},   {1550, 1599, 15},  {1600, 1699, 10},  {1700, 1749, 11},
                                    {1750, 1799, 0},   {1800, 1849, 12},  {1900, 1949, 13},  {1950, 1999, 14},
                                    {20000, 20999, 23}, {13000, 13099, 1}, {13100, 13149, 17}, {13150, 13199, 18},
                                    {13300, 13399, 22}, {13400, 13499, 2}, {18100, 18499, 11}, {21000, 21999, 3}};
    for (const auto& range : ranges) {
        if (weapon >= range.min && weapon <= range.max) return range.type;
    }
    return 0;
}

bool is_bow(std::uint32_t weapon_type) {
    return weapon_type == 11 || (weapon_type >= 73 && weapon_type <= 77);
}

double pc_attack_motion(std::uint32_t job, std::uint8_t sex) {
    switch (job) {
    case 0:    // NOVICE
    case 4001: // NOVICE_H
    case 4023: // NOVICE_B
    case 23:   // SUPERNOVICE
    case 4045: // SUPERNOVICE_B
    case 4190: // SUPERNOVICE2
    case 4191: // SUPERNOVICE2_B
    case 4307: // HYPER_NOVICE
        if (sex == 1) return 5.85;
        break;
    default: break;
    }
    return 6;
}

BowTiming bow_attack_timing(double hit_frame, double motion_speed) {
    constexpr double arrow_frame_ms = 24, flight_frames = 8; // ArrowFlight.js
    const double release = hit_frame * motion_speed * arrow_frame_ms;
    return {release, release + flight_frames * arrow_frame_ms};
}

BowTiming bow_attack_for(std::uint32_t job, std::uint8_t sex, int attack_motion_ms) {
    // Entity.js onEntityAction: attackMT (the packet's, else 432), at most
    // MAX_ATTACKMT = 864; factorOfmotionSpeed = attackMT / AVG_ATTACK_SPEED.
    constexpr double average = 432, most = average * 2;
    const double attack = std::min(attack_motion_ms > 0 ? double(attack_motion_ms) : average, most);
    return bow_attack_timing(pc_attack_motion(job, sex), attack / average);
}

} // namespace skill_hit
