#pragma once

// How a unit's one-shot actions play over time (skill-motion,
// docs/3-features/32-skills/325-skill-motion.md). The model follows roBrowserLegacy
// (read for behaviour only, GPL-3.0; no code copied):
//  - src/Renderer/Entity/EntityAction.js setAction: an action option is
//    {action, frame, length, speed, repeat, play, next}. frame is the first
//    frame, length the number of frames (else the clip's), speed the ms a
//    frame (else the ACT's delay); play false stays on `frame`.
//  - src/Renderer/Entity/EntityRender.js calcAnimation: a played, not
//    repeated action shows min(t / delay, count - 1) + frame; when the body
//    reaches its last frame it stays there (play = false) and `next` is set.
//  - setAction with next.delay: an absolute tick (tick + holdDelay, from
//    SkillAction.js) waits until then; a small number (attackedMT in
//    Entity.js onEntityWillBeHitSub) waits that long from the clip's end.
//    The waiting action is taken in EntityRender.js renderEntity
//    (animation.save once animation.delay has passed).
// A Step is one setAction option; a list of steps is an option and its
// `next` chain. Pure code, unit tested (tests/skill_motion_test.cpp).

#include <cstddef>
#include <functional>
#include <span>

namespace actor_motion {

struct Step {
    std::size_t player_action = 0, other_action = 0; // ACT action group (players / other bodies)
    int frame = 0;      // option.frame: the first frame shown
    int length = 0;     // option.length: frames played (0: the clip's count)
    double speed = 0;   // option.speed: ms a frame (0: the ACT's delay)
    bool repeat = false;
    bool play = true;   // false: stays on `frame` (KN_AUTOCOUNTER, the cast pose)
    // setAction(IDLE): the one-shot is over and the unit stands (walks, sits)
    // as usual from here.
    bool idle = false;
    // When this step takes over from the previous one (only one of these
    // applies; all 0: at once when the previous clip ends):
    double not_before = 0; // next.delay = tick + X: X ms after the previous step started, not before its clip ends
    double after_end = 0;  // next.delay = X (relative): X ms after the previous step's clip ended
    double cut = -1;       // >= 0: X ms after the previous step started, whatever its clip does
                           // (the end of a cast, a fast move's arrival: outside events)
};

// The body ACT action a step plays: its frame count and ms a frame
// (Action.delay; ro_core paperdoll interval x 24).
struct Clip {
    std::size_t frames = 1;
    double delay_ms = 150;
};

// Where a chain is `elapsed` ms after its first step began.
struct Where {
    std::size_t step = 0;  // the step shown
    std::size_t frame = 0; // its frame in the body clip
    bool idle = false;     // reached an idle step: draw the usual stand / walk / sit
    double since = 0;      // ms since the shown step began
};

using ClipOf = std::function<Clip(const Step&)>;
[[nodiscard]] Where locate(std::span<const Step> steps, double elapsed, const ClipOf& clip_of);

// When the step after `index` takes over, in ms from the chain's start;
// negative when it never does (the last step, a repeated or held one).
[[nodiscard]] double next_start(std::span<const Step> steps, std::size_t index, double started, const ClipOf& clip_of);

// SkillAction.js holdDelay: max(attackMT, 400) when the packet has one, else 400.
[[nodiscard]] double hold_delay(int attack_mt);

} // namespace actor_motion
