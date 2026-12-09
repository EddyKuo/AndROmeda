#include "skills/skill_flow.hpp"

#include <algorithm>
#include <cmath>

namespace skill_flow {

namespace {
constexpr double multi_hit_delay_ms = 200; // Entity.js C_MULTIHIT_DELAY (PLUSATTACKED_MOTIONTIME)
constexpr int action_skill = 6;            // Entity.js SkillAction.SKILL (clif.hpp e_damage_type)

bool blue_combo(std::uint16_t skill) {
    // Entity.js SkillBlueCombo: TK_STORMKICK, TK_DOWNKICK, TK_TURNKICK,
    // TK_COUNTER, TK_JUMPKICK, SR_RAMPAGEBLASTER (DB/Skills/SkillConst.js).
    for (const std::uint16_t id : {413, 415, 417, 419, 421, 2332}) {
        if (skill == id) return true;
    }
    return false;
}
} // namespace

std::vector<Number> damage_numbers(const SkillDamage& packet) {
    std::vector<Number> out;
    // if (pkt.damage && target && !(srcEntity == dstEntity && pkt.action == SkillAction.SKILL))
    if (!packet.damage || !packet.target_known || (packet.same_unit && packet.action == action_skill)) return out;
    const int count = std::max(packet.count, 1);
    const double attack = std::clamp(packet.attack_motion, 1, 9999); // Entity.js caps attackMT to 1..9999
    const bool combo = !packet.target_is_player && count > 1;
    const bool blue = blue_combo(packet.skill);
    // Damage.add: damage < 0 is not shown; Math.floor(pkt.damage / pkt.count).
    if (packet.damage < 0) return out;
    for (int i = 0; i < count; ++i) {
        const double at = attack + multi_hit_delay_ms * i;
        const auto each = std::int64_t(std::floor(double(packet.damage) / count));
        const bool last = i + 1 == count;
        if (!combo && blue) {
            out.push_back({at, each, last ? Kind::combo_final : Kind::combo, true});
        } else {
            out.push_back({at, each, Kind::damage, false});
        }
        if (combo) {
            const auto total = std::int64_t(std::floor(double(packet.damage) / count * (i + 1)));
            out.push_back({at, total, last ? Kind::combo_final : Kind::combo, blue});
        }
    }
    return out;
}

double life_ms(Kind kind) {
    // Damage.add: obj.delay = 1500, COMBO 3000.
    return kind == Kind::combo || kind == Kind::combo_final ? 3000 : 1500;
}

ro::Rgba color(Kind kind, bool target_is_player) {
    // Damage.add: SP blue, HEAL green, ENEMY (a player hit) red, COMBO
    // yellow (0.9, 0.9, 0.15), else white (COMBO_B white too).
    if (kind == Kind::heal) return {0, 255, 0, 255};
    if (target_is_player && kind != Kind::miss) return {255, 0, 0, 255};
    if (kind == Kind::combo || kind == Kind::combo_final) return {230, 230, 38, 255};
    return {255, 255, 255, 255};
}

bool heal_in_level(std::uint16_t skill) {
    constexpr std::uint16_t al_heal = 28, ab_cheal = 2043, ab_highnessheal = 2051; // SkillConst.js
    return skill == al_heal || skill == ab_cheal || skill == ab_highnessheal;
}

int failure_message(std::uint16_t skill, std::int32_t num, int cause) {
    // Skill.js onSkillResult (only when pkt.result is 0).
    constexpr std::uint16_t nv_basic = 1, al_warp = 27, tf_steal = 50, tf_poison = 52, cg_tarotcard = 489;
    int error = 0;
    if (num) {
        switch (skill) {
        case nv_basic: error = num < 7 ? 159 + num : num == 7 ? 383 : 0; break;
        case al_warp: error = 214; break;
        case tf_steal: error = 205; break;
        case tf_poison: error = 207; break;
        default: error = 204; break;
        }
    }
    if (skill == cg_tarotcard) return 204;
    switch (cause) {
    case 1: return 202;
    case 2: return 203;
    case 3: return 808;
    case 4: return 219;
    case 5: return 233;
    case 6: return 239;
    case 7: return 246;
    case 8: return 247;
    case 9: return 580;
    case 10: return 285;
    case 13: return 1398;
    case 71: return 1536;
    case 83: return 661;
    default: return error;
    }
}

bool shows_skill_name(std::uint16_t skill, int unit_kind) {
    if (unit_kind != 0 && unit_kind != 1 && (unit_kind < 7 || unit_kind > 10)) return false;
    // Entity.js SkillNameDisplayExclude (ids from DB/Skills/SkillConst.js).
    static constexpr std::uint16_t excluded[]{
        51,   135,  389,  2033, 2247, 2274, 2287, 2290, 3001, // hiding
        318,  326,                                           // BA_FROSTJOKE, DC_SCREAM
        2519, 2520, 2415, 2416,                              // 3rd job extra skills
        2218, 2219, 2220, 2221, 2225, 2226, 2227, 2228};     // WL_TETRAVORTEX_*, WL_SUMMON_ATK_*
    for (const auto id : excluded) {
        if (skill == id) return false;
    }
    return true;
}

} // namespace skill_flow
