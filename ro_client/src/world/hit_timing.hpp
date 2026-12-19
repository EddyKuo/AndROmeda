#pragma once

#include <algorithm>

// float57: when a normal attack's damage number appears and when a unit it
// killed starts to fall, after roBrowserLegacy src/Engine/MapEngine/Entity.js
// (read for behaviour only, GPL-3.0). GL-free so
// ro_client/tests/hit_timing_test.cpp can check it.
namespace client::hit_timing {

// Entity.js onEntityAction: attackMT is the packet's (else the unit's
// last, else AVG_ATTACK_SPEED 432), at most MAX_ATTACKMT 864.
inline int attack_mt(int packet_attack_motion_ms) {
    return std::min(packet_attack_motion_ms > 0 ? packet_attack_motion_ms : 432, 864);
}

// Entity.js onEntityAction (lines 736-830): every number of a ZC_NOTIFY_ACT
// is Damage.add(..., Renderer.tick + pkt.attackMT), i.e. it starts when the
// swing reaches its hit frame (EntityAction.js: animSpeed = attackMT /
// m_attackMotion), not when the packet arrives. A bow attack's attackMT is
// the arrow's landing time (bow.hitMs, skill_hit_effects.hpp bow_attack_for).
inline double number_delay_ms(int packet_attack_motion_ms, double bow_hit_ms) {
    return bow_hit_ms > 0 ? bow_hit_ms : double(attack_mt(packet_attack_motion_ms));
}

// Entity.js onEntityVanish (lines 380-407): a non-PC killed (VT.DEAD) while
// the hit that killed it is still on its way falls C_DEATH_SYNC_OFFSET
// 200 ms after that hit lands (_deathSyncTick, onEntityWillBeHitSub
// line 2815); a vanish that arrives after the hit plays the death at once.
// Returns the delay from `now`; 0 = now.
inline constexpr double death_sync_offset_ms = 200;
inline double death_delay_ms(double now, double sync_tick, bool player) {
    if (player || !(sync_tick > now)) return 0;
    return sync_tick - now + death_sync_offset_ms;
}

} // namespace client::hit_timing
