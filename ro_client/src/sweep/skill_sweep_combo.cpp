// skill-sweep: the combo and trap steps (skill_sweep_combo.hpp).
#include "sweep/skill_sweep_combo.hpp"

namespace client::skill_sweep {

namespace {

using Kind = ComboStep::Kind;

ComboStep say(std::string text) { return {Kind::say, 0, 0, std::move(text), 0}; }
ComboStep stance_on(std::uint16_t skill, std::uint32_t efst) { return {Kind::stance_on, skill, efst, {}, 0}; }
ComboStep stance_off(std::uint16_t skill, std::uint32_t efst) { return {Kind::stance_off, skill, efst, {}, 0}; }
ComboStep attack(std::uint16_t kick = 0) { return {Kind::attack, kick, 0, {}, 0}; }
ComboStep combo(std::uint16_t skill) { return {Kind::combo, skill, 0, {}, 0}; }
ComboStep status(std::uint16_t skill, std::uint32_t efst, int wait_ms) { return {Kind::status, skill, efst, {}, wait_ms}; }
ComboStep trap(std::uint16_t skill) { return {Kind::trap, skill, 0, {}, 0}; }

// Monk combos. MO_CHAINCOMBO needs SC_COMBO from MO_TRIPLEATTACK (rathena
// skill.cpp skill_check_condition_castbegin), which a normal attack starts
// by chance (battle.cpp battle_weapon_attack, triple_rate 30 in renewal);
// MO_COMBOFINISH needs it from MO_CHAINCOMBO, CH_TIGERFIST and CH_CHAINCRUSH
// from MO_COMBOFINISH. skill.cpp skill_combo opens each next window only
// with the next skill learned and spirit spheres left (MO_COMBOFINISH
// >= 1 for CH_TIGERFIST, >= 2 for CH_CHAINCRUSH), so five first
// (MO_CALLSPIRITS' most, ACMD_FUNC(spiritball)).
std::vector<ComboStep> monk(int depth) {
    std::vector<ComboStep> steps{say("@spiritball 5"), attack()};
    if (depth >= 1) steps.push_back(combo(272)); // MO_CHAINCOMBO
    if (depth >= 2) steps.push_back(combo(273)); // MO_COMBOFINISH
    return steps;
}

// Taekwon kicks: the kick's stance on and the others off (the stances are
// toggles, StatusSkillImpl end_if_running; skill.cpp skill_additional_effect
// tries READYSTORM, READYDOWN, READYTURN, READYCOUNTER in that order and a
// window for another kick cancels the combo, skill_check_condition_castbegin
// "Cancel combo wait"), then normal attacks until the kick is made ready.
// EFST_STORMKICK_ON 135, DOWNKICK_ON 137, TURNKICK_ON 139, COUNTER_ON 141
// (rathena db/re/status.yml Icon; StatusConst.js numbers).
std::vector<ComboStep> taekwon(std::uint16_t kick) {
    struct Stance {
        std::uint16_t stance, kick;
        std::uint32_t efst;
    };
    static constexpr Stance stances[]{{412, 413, 135}, {414, 415, 137}, {416, 417, 139}, {418, 419, 141}};
    std::vector<ComboStep> steps;
    for (const auto& s : stances) {
        if (s.kick != kick) steps.push_back(stance_off(s.stance, s.efst));
    }
    for (const auto& s : stances) {
        if (s.kick == kick) steps.push_back(stance_on(s.stance, s.efst));
    }
    steps.push_back(attack(kick));
    return steps;
}

} // namespace

std::vector<ComboStep> combo_chain(std::uint16_t skill) {
    switch (skill) {
    case 272: return monk(0); // MO_CHAINCOMBO
    case 273: return monk(1); // MO_COMBOFINISH
    case 371:                 // CH_TIGERFIST
    case 372: return monk(2); // CH_CHAINCRUSH (also after MO_COMBOFINISH, skill.cpp)
    case 413:                 // TK_STORMKICK
    case 415:                 // TK_DOWNKICK
    case 417:                 // TK_TURNKICK
    case 419: return taekwon(skill); // TK_COUNTER
    // SR_FALLENEMPIRE needs SC_COMBO from SR_DRAGONCOMBO (skill.cpp
    // skill_check_condition_castbegin), opened by skill_combo.
    case 2329: return {combo(2326)};
    // SJ_SOLARBURST needs SC_COMBO from SJ_PROMINENCEKICK (skill.cpp), which
    // needs State Sunstance: SJ_SUNSTANCE, EFST_SUNSTANCE 1040.
    case 2592: return {stance_on(2591, 1040), combo(2593)};
    // SL_SMA needs SC_SMA (skill.cpp skill_check_condition_castbegin), which
    // SL_STUN at level 7 or more gives on a hit (skill_attack) for
    // SL_SMA's Duration1 (3000 ms, skill_db.yml); EFST_SMA_READY 159. Then
    // SL_STUN's AfterCastActDelay (500 ms) has to pass.
    case 469: return {status(468, 159, 600)};
    // SP_SWHOO needs SC_USE_SKILL_SP_SPA (skill.cpp), which SP_SPA gives
    // (skills/taekwon/espa.cpp) for 5000 ms; EFST_USE_SKILL_SP_SPA 1062.
    // SP_SPA and SP_SWHOO take souls (ACMD_FUNC(soulball)).
    case 2604: return {say("@soulball 5"), status(2602, 1062, 100)};
    // TargetType Trap: cast on a trap's skill unit (rathena clif.cpp
    // clif_parse_UseSkillToPos drops a ground cast without INF_GROUND_SKILL).
    // HT_REMOVETRAP takes only the caster's own traps
    // (skills/archer/removetrap.cpp); HT_SPRINGTRAP springs HT_TALKIEBOX too
    // (springtrap.cpp). HT_TALKIEBOX costs a Booby_Trap (1065).
    case 124:
    case 131: return {say("@item 1065 5"), trap(125)};
    // HT_POWER needs SC_COMBO from AC_DOUBLE (rathena skill.cpp
    // skill_check_condition_castbegin, case HT_POWER: refused without a
    // word); AC_DOUBLE opens it for 2000 ms when HT_POWER is learned
    // (skill_combo, case AC_DOUBLE).
    case 499: return {combo(46)};
    default: return {};
    }
}

std::uint32_t target_mob(std::uint16_t skill, std::uint32_t usual) {
    switch (skill) {
    // SA_ELEMENTWATER / GROUND / FIRE / WIND: "Only works on monsters (Except
    // status immune monsters)", returns with no packet (rathena skills/mage
    // elementalchangewater.cpp and the three like it).
    case 1008:
    case 1017:
    case 1018:
    case 1019:
    // KG_KYOMU, KG_KAGEMUSYA: StatusSkillImpl, sc_start fails on a status
    // immune target (skills/ninja/emptyshadow.cpp, shadowwarrior.cpp).
    case 3024:
    case 3025:
        // MM_MAGIC_SEAL (mob_db.yml Id 2938): Ai 06 (does not move or
        // attack), no Class (not Boss), 10,000,000 HP, no mob skills.
        return 2938;
    // HT_POWER hits only Brute, Doram and Insect targets (rathena
    // skills/archer/beaststrafing.cpp castendDamageId); DUMMY_100 is none.
    // NIHILITY_ZEM (mob_db.yml Id 2035): Insect, Ai 06, 200,500 HP, no Class,
    // no mob skills.
    // GS_CRACKER: SC_STUN at 65 - 5 x distance % (at least 30,
    // skills/gunslinger/cracker.cpp); a Boss resists it (status.yml Stun
    // BossResist), and so do VIT and a higher level (MM_MAGIC_SEAL is 140,
    // VIT 30). NIHILITY_ZEM is level 90, VIT 0.
    case 499:
    case 508: return 2035;
    default: return usual;
    }
}

std::vector<std::pair<std::uint32_t, int>> list_materials(std::uint16_t skill) {
    switch (skill) {
    // AC_MAKINGARROW: Jellopy (909) makes Arrows (rathena db/create_arrow_db.yml).
    case 147: return {{909, 5}};
    // SA_CREATECON: Blank Scroll (7433) and Red Blood (990) make a Fire
    // Elemental Converter (db/re/produce_db.txt line 392).
    case 1007: return {{7433, 5}, {990, 5}};
    default: return {};
    }
}

int combo_step_timeout_ms(const ComboStep& step) {
    switch (step.kind) {
    case Kind::say: return 0;
    // Triple Attack 30%, a kick 15-20% a hit (skill_additional_effect).
    case Kind::attack: return 30000;
    // SP_SPA's cast: 500 ms + FixedCastTime 1000 (skill_db.yml).
    case Kind::status: return 6000;
    default: return 4000;
    }
}

} // namespace client::skill_sweep
