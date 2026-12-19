// combo-window: when the hero may use its next combo skill.
//
// rathena opens a combo with SC_COMBO on the caster:
//  - skill.cpp skill_combo (after MO_TRIPLEATTACK, MO_CHAINCOMBO,
//    MO_COMBOFINISH, CH_TIGERFIST, SR_DRAGONCOMBO, SJ_PROMINENCEKICK, ...)
//    also sends ZC_COMBODELAY (0x01d2, clif_combo_delay) with delay = the
//    caster's canact delay (at least its attack motion). A skill before that
//    is refused (clif.cpp clif_parse_skill_toid: canact_tick ->
//    USESKILL_FAIL_SKILLINTERVAL); SC_COMBO lasts delay + 300 ms
//    (status.cpp SC_COMBO: tick += 300 * combo_delay_rate / 100, rathena
//    conf/battle/skill.conf combo_delay_rate 100).
//  - skill.cpp skill_additional_effect: a normal attack in a Taekwon stance
//    starts SC_COMBO with the kick (TK_STORMKICK, ...) and no ZC_COMBODELAY;
//    status.cpp (SC_COMBO start) then sends clif_skill_nodamage of the stance
//    (TK_READYSTORM, ...) on the caster, a ZC_USE_SKILL from the hero to the
//    hero. Turning the stance on sends the same packet, so a reader that
//    wants the kick has to start looking only once it attacks.
//
// What the official client shows for a combo window is not in the reference
// clients: roBrowserLegacy registers ZC_COMBODELAY (PacketRegister.js) but
// nothing handles it; rustnarok-client draws its own bar (src/draw.rs,
// "how the official client shows a combo window isn't knowable"). So only
// the time is kept here (Online::hero_combo), for the skill sweep.
#pragma once

#include <cstdint>

namespace client::combo_window {

// rathena skill.cpp skill_is_combo: skills cast in a combo keep the attack
// going (unit.cpp unit_skilluse_id2 "Stop attack on non-combo skills") and
// take the attacked unit (ud->target) as their target.
[[nodiscard]] constexpr bool is_combo_skill(std::uint16_t skill) {
    switch (skill) {
    case 271:  // MO_EXTREMITYFIST
    case 272:  // MO_CHAINCOMBO
    case 273:  // MO_COMBOFINISH
    case 371:  // CH_TIGERFIST
    case 372:  // CH_CHAINCRUSH
    case 413:  // TK_STORMKICK
    case 415:  // TK_DOWNKICK
    case 417:  // TK_TURNKICK
    case 419:  // TK_COUNTER
    case 421:  // TK_JUMPKICK
    case 499:  // HT_POWER
    case 2326: // SR_DRAGONCOMBO
    case 2329: // SR_FALLENEMPIRE
    case 2330: // SR_TIGERCANNON
    case 2343: // SR_GATEOFHELL
        return true;
    default:
        return false;
    }
}

// The kick a Taekwon stance readies (status.cpp SC_COMBO start: TK_STORMKICK
// -> clif_skill_nodamage TK_READYSTORM, ...); 0 for any other skill.
[[nodiscard]] constexpr std::uint16_t kick_of_stance(std::uint16_t skill) {
    switch (skill) {
    case 412: return 413; // TK_READYSTORM -> TK_STORMKICK
    case 414: return 415; // TK_READYDOWN -> TK_DOWNKICK
    case 416: return 417; // TK_READYTURN -> TK_TURNKICK
    case 418: return 419; // TK_READYCOUNTER -> TK_COUNTER
    default: return 0;
    }
}

// status.cpp SC_COMBO: the window stays open this long after the delay.
inline constexpr double after_delay_ms = 300;

// The hero's last combo window (ms on the client clock, SDL_GetTicks).
struct Window {
    double opened_ms = -1; // when the packet came (-1: never)
    double delay_ms = 0;   // ZC_COMBODELAY delay (0 for a Taekwon kick)
    std::uint16_t kick = 0; // a Taekwon kick window: that kick (0: ZC_COMBODELAY)

    [[nodiscard]] bool opened_since(double ms) const { return opened_ms >= 0 && opened_ms >= ms; }
    // The first moment the next skill is not refused for the canact delay.
    [[nodiscard]] double usable_from() const { return opened_ms + delay_ms; }
    // When SC_COMBO ends. A kick's window is 2000 - 4 AGI - 2 DEX + 300 ms
    // (skill.cpp skill_additional_effect); the AGI / DEX are not used here,
    // so only the 300 ms every window has is counted (inference: a lower bound).
    [[nodiscard]] double closes_ms() const { return opened_ms + delay_ms + after_delay_ms; }
    [[nodiscard]] bool open(double now_ms) const { return opened_ms >= 0 && now_ms < closes_ms(); }
};

} // namespace client::combo_window
