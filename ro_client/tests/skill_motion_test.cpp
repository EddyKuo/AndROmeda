// skill-motion: the action timeline (actor_motion.hpp) and the skill action
// chains (skill_action.hpp steps), against roBrowserLegacy EntityAction.js /
// EntityRender.js / SkillAction.js (docs/3-features/32-skills/325-skill-motion.md).
#include "world/actor_motion.hpp"
#include "skills/skill_action.hpp"

#include <cmath>
#include <cstdio>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
bool near(double a, double b) { return std::abs(a - b) < 1e-6; }

using actor_motion::Clip;
using actor_motion::Step;

// Every action: 8 frames of 100 ms, but action 4 (READYFIGHT) 4 frames of 200 ms.
Clip clips(const Step& step) { return step.player_action == 4 ? Clip{4, 200} : Clip{8, 100}; }
} // namespace

int main() {
    using actor_motion::locate;
    using actor_motion::next_start;

    // One played action: frame = t / delay, the last frame from (count - 1) x delay on, held.
    {
        Step once;
        once.player_action = 5;
        const std::vector<Step> steps{once};
        check(locate(steps, 0, clips).frame == 0, "once: frame 0 at 0");
        check(locate(steps, 250, clips).frame == 2, "once: frame 2 at 250 ms (ACT speed, not stretched)");
        check(locate(steps, 700, clips).frame == 7, "once: last frame at 700 ms");
        check(locate(steps, 5000, clips).frame == 7 && !locate(steps, 5000, clips).idle, "once: held, next false");
    }
    // speed overrides the delay; frame / length pick a slice (makeSliceAttackAction 13, 2 of 16 frames).
    {
        Step slice;
        slice.player_action = 5;
        slice.frame = 13, slice.length = 2, slice.speed = 30;
        const auto sixteen = [](const Step&) { return Clip{16, 100}; };
        const std::vector<Step> steps{slice};
        check(locate(steps, 0, sixteen).frame == 13, "slice starts on frame 13");
        check(locate(steps, 29, sixteen).frame == 13, "slice: 30 ms a frame");
        check(locate(steps, 30, sixteen).frame == 14, "slice: frame 14 at 30 ms");
        check(locate(steps, 1000, sixteen).frame == 14, "slice: holds frame 14");
    }
    // play false stays on its frame (KN_AUTOCOUNTER, MO_INVESTIGATE frame 4) and never calls next.
    {
        Step held;
        held.player_action = 12, held.frame = 4, held.play = false;
        Step ready;
        ready.player_action = 4, ready.repeat = true;
        const std::vector<Step> steps{held, ready};
        check(locate(steps, 0, clips).frame == 4 && locate(steps, 9000, clips).step == 0, "held frame 4, no next");
        check(next_start(steps, 0, 0, clips) < 0, "held: next never starts");
    }
    // makeAttackSkillAction: ATTACK at the ACT's speed, last frame held until tick + holdDelay, then READYFIGHT.
    {
        Step swing;
        swing.player_action = 5;
        Step ready;
        ready.player_action = 4, ready.repeat = true, ready.not_before = actor_motion::hold_delay(1200);
        const std::vector<Step> steps{swing, ready};
        check(near(actor_motion::hold_delay(0), 400) && near(actor_motion::hold_delay(300), 400) &&
                  near(actor_motion::hold_delay(1200), 1200),
              "holdDelay = max(attackMT, 400), 400 without one");
        check(locate(steps, 1000, clips).step == 0 && locate(steps, 1000, clips).frame == 7, "held to holdDelay");
        const auto at = locate(steps, 1200 + 450, clips);
        check(at.step == 1 && at.frame == 2, "READYFIGHT repeats from holdDelay on");
        check(locate(steps, 1200 + 800 * 3 + 10, clips).step == 1, "READYFIGHT stays (until walking)");
        // A clip longer than holdDelay: the next starts as the clip ends.
        std::vector<Step> quick = steps;
        quick[1].not_before = 400;
        check(near(next_start(quick, 0, 0, clips), 700), "next waits for the clip's end");
    }
    // Hurt: the next delay is relative (attackedMT after the clip's end), then IDLE.
    {
        Step hurt;
        hurt.player_action = 6;
        Step stand;
        stand.idle = true, stand.after_end = 288;
        const std::vector<Step> steps{hurt, stand};
        check(near(next_start(steps, 0, 0, clips), 700 + 288), "hurt: attackedMT after the clip");
        check(!locate(steps, 900, clips).idle && locate(steps, 1000, clips).idle, "hurt: then stand");
    }
    // cut: the cast pose ends with the cast time whatever its clip does.
    {
        Step pose;
        pose.player_action = 12, pose.play = false;
        Step stand;
        stand.idle = true, stand.cut = 1500;
        const std::vector<Step> steps{pose, stand};
        check(!locate(steps, 1499, clips).idle && locate(steps, 1500, clips).idle, "cast pose for the cast time");
    }

    using namespace skill_action;
    const Caster knight{Kind::pc, 7, 5, 2};
    // SM_BASH (5): ATTACK by weapon, READYFIGHT at holdDelay.
    {
        const auto s = steps(5, knight, 600);
        check(s && s->size() == 2 && (*s)[0].player_action == 5 && (*s)[0].play && (*s)[1].player_action == 4 &&
                  (*s)[1].repeat && near((*s)[1].not_before, 600),
              "bash: ATTACK then READYFIGHT at max(attackMT, 400)");
        const auto mob = steps(5, Caster{Kind::mob, 1002, 5, 0}, 0);
        check(mob && mob->size() == 2 && (*mob)[0].other_action == 2 && (*mob)[1].idle && near((*mob)[1].not_before, 400),
              "bash by a monster: ATTACK 2, then IDLE (READYFIGHT -1)");
    }
    // DEFAULT (SKILL) then IDLE, not READYFIGHT.
    {
        const auto s = steps(14, Caster{Kind::pc, 9, 5, 0}, 0);
        check(s && s->size() == 2 && (*s)[0].player_action == 12 && (*s)[1].idle && near((*s)[1].not_before, 400),
              "default: SKILL, IDLE at 400 ms");
    }
    // KN_AUTOCOUNTER (61): ATTACK held on frame 0, no next.
    {
        const auto s = steps(61, knight, 0);
        check(s && s->size() == 1 && !(*s)[0].play && (*s)[0].frame == 0, "auto counter: held ATTACK frame 0");
    }
    // MO_INVESTIGATE (266): SKILL held on frame 4. MO_BLADESTOP (269): SKILL frame 3 held (its 3000 ms next never runs).
    {
        const Caster monk{Kind::pc, 15, 5, 12};
        const auto s = steps(266, monk, 0);
        check(s && s->size() == 1 && (*s)[0].player_action == 12 && (*s)[0].frame == 4 && !(*s)[0].play,
              "investigate: SKILL frame 4 held");
        const auto b = steps(269, monk, 0);
        check(b && b->size() == 2 && (*b)[0].frame == 3 && !(*b)[0].play && near((*b)[1].not_before, 3000),
              "blade stop: SKILL frame 3 held");
        // MO_TRIPLEATTACK (263) with a knuckle: frames 5..8; with a mace the whole clip.
        const auto t = steps(263, monk, 0);
        check(t && (*t)[0].frame == 5 && (*t)[0].length == 4, "triple attack slice 5, 4 with a knuckle");
        const auto mace = steps(263, Caster{Kind::pc, 15, 5, 8}, 0);
        check(mace && (*mace)[0].frame == 0 && (*mace)[0].length == 0, "triple attack: no slice with a mace");
        // A monk's plain ATTACK (SM_BASH) gets getAttackSlice {0, 5} bare-handed.
        const auto bash = steps(5, Caster{Kind::pc, 15, 5, 0}, 0);
        check(bash && (*bash)[0].length == 5, "monk ATTACK slice 0, 5");
    }
    // AS_SONICBLOW (136): ATTACK, 7 more at 30 ms a frame, then READYFIGHT at once.
    {
        const auto s = steps(136, Caster{Kind::pc, 12, 5, 16}, 1000);
        check(s && s->size() == 9, "sonic blow: 8 swings + READYFIGHT");
        check(s && near((*s)[0].speed, 0) && near((*s)[1].speed, 30) && near((*s)[7].speed, 30), "swing speeds");
        check(s && (*s)[8].player_action == 4 && near((*s)[8].not_before, 0), "then READYFIGHT at once");
        if (s) {
            // 8-frame clips: the first swing 700 ms, each next 7 x 30 = 210 ms.
            check(near(next_start(*s, 0, 0, clips), 700) && near(next_start(*s, 1, 700, clips), 910),
                  "swing timing from the clips");
        }
    }
    // AC_SHOWER (47): ATTACK at 50 ms a frame.
    {
        const auto s = steps(47, Caster{Kind::pc, 11, 5, 11}, 0);
        check(s && near((*s)[0].speed, 50) && (*s)[1].player_action == 4, "arrow shower speed 50");
    }
    // Dances: SKILL frames 1..3 at 250 ms, repeated.
    {
        const auto s = steps(306, Caster{Kind::pc, 19, 5, 0}, 0);
        check(s && s->size() == 1 && (*s)[0].frame == 1 && (*s)[0].length == 3 && near((*s)[0].speed, 250) &&
                  (*s)[0].repeat,
              "dance loop");
    }
    // AL_INCAGI (29): IDLE; NV_BASIC (1): false (kept).
    {
        const auto s = steps(29, Caster{Kind::pc, 4, 5, 0}, 0);
        check(s && s->size() == 1 && (*s)[0].idle, "increase agi: idle");
        check(!steps(1, knight, 0), "basic skill: keep");
    }

    if (failures) std::fprintf(stderr, "%d failure(s)\n", failures);
    else std::puts("skill_motion_test: all passed");
    return failures ? 1 : 0;
}
