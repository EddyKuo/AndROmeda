// actor_motion.hpp: roBrowserLegacy setAction / calcAnimation timing.
#include "world/actor_motion.hpp"

#include <algorithm>
#include <cmath>

namespace actor_motion {
namespace {

struct Timing {
    std::size_t size = 1, count = 1;
    double delay = 150;
};

Timing timing_of(const Step& step, const ClipOf& clip_of) {
    const auto clip = clip_of(step);
    Timing out;
    out.size = std::max<std::size_t>(clip.frames, 1);
    // calcAnimation: animation.length overrides the count, animation.speed the delay.
    out.count = step.length > 0 ? std::size_t(step.length) : out.size;
    out.delay = step.speed > 0 ? step.speed : clip.delay_ms > 0 ? clip.delay_ms : 150;
    return out;
}

// calcAnimation's no-repeat branch ends the clip (and sets `next`) once
// floor(t / delay) >= count - 1: the last frame's own delay is not waited.
double clip_end(const Step& step, const Timing& t) {
    if (!step.play || step.repeat) return -1;
    return double(t.count - 1) * t.delay;
}

std::size_t frame_at(const Step& step, const Timing& t, double since) {
    const auto first = std::size_t(std::max(step.frame, 0));
    if (!step.play) return first % t.size; // play === false: the set frame
    const auto tick = std::size_t(std::max(0.0, std::floor(since / t.delay)));
    if (step.repeat) return (tick % t.count + first) % t.size;
    if (tick >= t.count - 1) return std::min(first + t.count - 1, t.size - 1); // stays on the last frame
    return std::min((tick % t.count + first) % t.size, t.size - 1);
}

} // namespace

double next_start(std::span<const Step> steps, std::size_t index, double started, const ClipOf& clip_of) {
    if (index + 1 >= steps.size()) return -1;
    const auto& next = steps[index + 1];
    if (next.cut >= 0) return started + next.cut;
    const auto t = timing_of(steps[index], clip_of);
    const double end = clip_end(steps[index], t);
    if (end < 0) return -1; // a repeated or held action never calls its next
    return std::max(started + end + next.after_end, started + next.not_before);
}

Where locate(std::span<const Step> steps, double elapsed, const ClipOf& clip_of) {
    Where out;
    if (steps.empty()) {
        out.idle = true;
        return out;
    }
    double started = 0;
    std::size_t index = 0;
    while (true) {
        if (steps[index].idle) {
            out.step = index;
            out.idle = true;
            out.since = elapsed - started;
            return out;
        }
        const double next = next_start(steps, index, started, clip_of);
        if (next < 0 || elapsed < next) break;
        started = next;
        ++index;
    }
    out.step = index;
    out.since = std::max(0.0, elapsed - started);
    out.frame = frame_at(steps[index], timing_of(steps[index], clip_of), out.since);
    return out;
}

double hold_delay(int attack_mt) { return attack_mt > 0 ? std::max(attack_mt, 400) : 400; }

} // namespace actor_motion
