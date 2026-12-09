// skill_hit_effects: cue timing checked against roBrowserLegacy
// src/Engine/MapEngine/Entity.js onEntityUseSkillToAttack / onEntityAction,
// src/Renderer/EffectManager.js and src/Renderer/Effects/ArrowFlight.js.
#include "skills/skill_hit_effects.hpp"

#include <cmath>
#include <cstdio>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(double a, double b) { return std::abs(a - b) < 1e-6; }
int count(const std::vector<skill_hit::Cue>& cues, const std::vector<std::string>& ids) {
    int n = 0;
    for (const auto& cue : cues) n += cue.ids == &ids;
    return n;
}
} // namespace

int main() {
    // Double Strafe: damageEffectIdOnCaster 16, damageEffectIdOnTarget
    // ef_arrow_projectile, hitEffectId 0, firstHitEffectId 1.
    ro::SkillEffects strafe;
    strafe.damage_on_caster = {"16"};
    strafe.damage_on_target = {"ef_arrow_projectile"};
    strafe.hit = {"0"};
    strafe.first_hit = {"1"};
    auto cues = skill_hit::damage_cues(strafe, {true, true, false, 8, 120, 2, 400});
    check(count(cues, strafe.hit) == 2, "hit per hit");
    check(count(cues, strafe.first_hit) == 1, "first hit once");
    for (const auto& cue : cues) {
        if (cue.ids == &strafe.first_hit) check(near(cue.delay_ms, 400) && !cue.on_caster, "first hit at attackMT");
        if (cue.ids == &strafe.damage_on_target) check(near(cue.delay_ms, 0) && cue.hits == 2, "damage cue now, 2 hits");
    }
    check(near(cues[0].delay_ms, 400) && near(cues[2].delay_ms, 600), "second hit 200 ms later");

    // Fire Ball: hitEffectOnce.
    ro::SkillEffects ball;
    ball.hit = {"49", "1"};
    ball.hit_once = true;
    cues = skill_hit::damage_cues(ball, {true, true, false, 8, 50, 3, 300});
    check(count(cues, ball.hit) == 1, "hitEffectOnce");

    // Water Ball: beforeHitEffectIdOnCaster 116, hitEffectIdOnCaster 117.
    ro::SkillEffects water;
    water.before_hit_on_caster = {"116"};
    water.hit_on_caster = {"117"};
    cues = skill_hit::damage_cues(water, {true, true, false, 8, 10, 3, 500});
    check(count(cues, water.before_hit_on_caster) == 3 && count(cues, water.hit_on_caster) == 3, "water ball per hit");
    check(cues[0].on_caster && near(cues[0].delay_ms, 0) && near(cues[2].delay_ms, 200), "before hit 200 apart");
    check(near(cues[1].delay_ms, 500), "hit on caster at attackMT");

    // A miss: no hit cues; release and effectId still play (not SPLASH).
    ro::SkillEffects shower;
    shower.release = {"ef_arrow_projectile"};
    shower.hit = {"0", "1"};
    shower.on_target = {"5"};
    cues = skill_hit::damage_cues(shower, {true, true, false, 8, 0, 1, 300});
    check(count(cues, shower.hit) == 0 && count(cues, shower.release) == 1, "miss: release only");
    cues = skill_hit::damage_cues(shower, {true, true, false, 5, 10, 1, 300});
    check(count(cues, shower.release) == 0 && count(cues, shower.on_target) == 0 && count(cues, shower.hit) == 1,
          "splash: no release, no effectId");
    cues = skill_hit::damage_cues(shower, {true, false, false, 8, 10, 1, 300});
    check(cues.empty(), "target out of sight");

    // successEffectIdOn...ByLevel: index level - 1, the last past the end.
    ro::SkillEffects grenade;
    grenade.success_on_caster_by_level = {"a", "b", "c"};
    check(skill_hit::success_by_level(grenade, 2).at(0).id == "b", "by level 2");
    check(skill_hit::success_by_level(grenade, 9).at(0).id == "c", "by level past the end");
    check(skill_hit::success_by_level(grenade, 0).empty(), "level 0");

    // Bows: an archer (6 frames) at attackMT 432 lets go at 144 ms, lands at 336.
    auto bow = skill_hit::bow_attack_for(3, 1, 432);
    check(near(bow.release_ms, 144) && near(bow.hit_ms, 336), "archer at 432");
    bow = skill_hit::bow_attack_for(3, 0, 2000); // capped at 864
    check(near(bow.release_ms, 288) && near(bow.hit_ms, 480), "attackMT capped");
    check(near(skill_hit::pc_attack_motion(0, 1), 5.85) && near(skill_hit::pc_attack_motion(0, 0), 6), "novice motion");
    check(skill_hit::is_bow(11) && skill_hit::is_bow(75) && !skill_hit::is_bow(1) && !skill_hit::is_bow(78), "isBow");

    // Deferred: runs what is due, keeps the rest, and what a run adds.
    skill_hit::Deferred<int&> later;
    int value = 0;
    later.at(10, [&](int& v) { v += 1; later.at(5, [](int& w) { w += 100; }); });
    later.at(20, [](int& v) { v += 10; });
    later.run_due(15, value);
    check(value == 1 && later.size() == 2, "deferred first run");
    later.run_due(25, value);
    check(value == 111 && later.size() == 0, "deferred second run");

    if (failures) return 1;
    std::puts("skill_hit_effects ok");
    return 0;
}
