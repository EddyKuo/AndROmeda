// skill-motion (docs/3-features/32-skills/325-skill-motion.md): the action chains
// Online starts on units for attacks, hurts and deaths, after roBrowserLegacy
// src/Engine/MapEngine/Entity.js (read for behaviour only, GPL-3.0).
#include "net/online.hpp"
#include "world/weapon_look.hpp"

namespace client {

skill_action::Caster Online::caster_of(std::uint32_t unit) const {
    skill_action::Caster caster;
    const int kind = unit_kind(unit);
    caster.kind = kind < 0 ? skill_action::Kind::pc : skill_action::Kind(kind);
    if (const auto look = look_of(unit)) {
        caster.job = look->job;
        if (db) caster.weapon_type = skill_hit::weapon_type_of(*db, look->weapon);
    }
    caster.player_attack = unsigned(player_attack_action(unit));
    return caster;
}

// EntityAction.js Init: READYFIGHT is 4 for TYPE_PC (and DISGUISED); every
// other type leaves it -1, which setAction plays as IDLE.
actor_motion::Step Online::ready_step(std::uint32_t unit) const {
    actor_motion::Step step;
    if (is_player(unit)) {
        step.player_action = step.other_action = 4;
        step.repeat = true;
    } else {
        step.idle = true;
    }
    return step;
}

std::vector<actor_motion::Step> Online::attack_steps(std::uint32_t unit, int attack_mt, double hold_ms) const {
    // Entity.js onEntityAction: setAction({action: ATTACK, speed: animSpeed,
    // next: {delay: tick + pkt.attackMT, action: READYFIGHT}}). animSpeed is
    // attackMT / m_attackMotion for a player (attackMT already capped at
    // MAX_ATTACKMT 864 and defaulted to 432 = AVG_ATTACK_SPEED), 0 (the ACT's
    // own delay, EntityRender.js getAnimationDelay) for anything else.
    actor_motion::Step swing;
    swing.player_action = player_attack_action(unit);
    swing.other_action = 2; // EntityAction.js: a monster's ATTACK
    if (is_player(unit)) {
        const auto look = look_of(unit);
        const double motion = look ? skill_hit::pc_attack_motion(look->job, look->sex) : 6.0;
        const int capped = std::min(attack_mt > 0 ? attack_mt : 432, 864);
        swing.speed = double(capped) / motion;
        // EntityAction.js setAction(ATTACK): DB.getAttackSlice (the monk line, Doram).
        skill_action::apply_attack_slice(swing, caster_of(unit));
    }
    auto ready = ready_step(unit);
    ready.not_before = hold_ms;
    return {swing, ready};
}

std::vector<actor_motion::Step> Online::hurt_steps(std::uint32_t unit, int attacked_mt) const {
    // Entity.js onEntityWillBeHitSub impendingAttack: HURT at the ACT's
    // speed, then READYFIGHT ("Wiggle-wiggle", IDLE for non-players) with
    // delay: pkt.attackedMT, a relative delay counted from the clip's end
    // (EntityAction.js setAction: under 1000000000 means Date.now() + delay).
    actor_motion::Step hurt;
    hurt.player_action = 6;
    hurt.other_action = 3;
    auto after = ready_step(unit);
    after.after_end = std::max(attacked_mt, 0);
    return {hurt, after};
}

void Online::schedule_hurts(std::uint32_t target, double attack_ms, int attacked_mt, int count, bool left) {
    // Entity.js onEntityWillBeHitSub: one HURT per hit at attackMT + 200 i
    // (C_MULTIHIT_DELAY, PLUSATTACKED_MOTIONTIME), the left hand's at
    // attackMT + 350 i; the last hit's time is kept (_deathSyncTick) so a
    // death from it waits for it (onEntityVanish).
    constexpr double multihit = 200;
    const int hits = std::max(count, 1);
    const double now = double(SDL_GetTicks());
    const double last = attack_ms + multihit * (left ? 1.75 : 1.0) * double(hits - 1);
    auto& sync = death_sync_[target];
    sync = std::max(sync, now + last);
    for (int i = 0; i < hits; ++i) {
        for (const double at : left ? std::initializer_list<double>{attack_ms + multihit * i, attack_ms + multihit * 1.75 * i}
                                    : std::initializer_list<double>{attack_ms + multihit * i}) {
            // The whole damage is dealt with the first hit, and that is when the server stops the walk.
            const bool stops = i == 0 && at == attack_ms;
            later.at(now + at, [this, target, attacked_mt, stops](Character& hero_now) {
                auto* struck = body_of(target, hero_now);
                if (!struck || struck->dead()) return;
                if (stops && struck->walking()) {
                    struck->halt();
                    if (feed && struck == &hero_now) tap().stopped({int(struck->cell.x), int(struck->cell.y)});
                }
                struck->play(hurt_steps(target, attacked_mt));
            });
        }
    }
}

void Online::start_death(std::uint32_t unit) {
    const auto it = actors_.find(unit);
    if (it == actors_.end() || !it->second.dying) return;
    // Entity.js remove(VT.DEAD): DIE once (the last frame held), and for a
    // non-PC a fade over remove_delay 5000 ms (EntityRender.js renderLayer
    // alpha 1 - (now - remove_tick) / remove_delay), then removed
    // (EntityManager.js).
    it->second.motion.path.clear();
    it->second.motion.die(8, 4);
    it->second.dying = false;
    // A dead player stays lying in view (no remove_tick for TYPE_PC) until
    // it is revived or leaves.
    if (is_player(unit)) return;
    it->second.remove_delay_ms = 5000;
    it->second.remove_in_ms = 5000;
}

} // namespace client
