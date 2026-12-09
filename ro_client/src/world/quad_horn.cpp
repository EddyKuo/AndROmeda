#include "world/quad_horn.hpp"

#include <algorithm>

namespace quad_horn {

Pose pose(const Params& p, double age_ms) {
    Pose out{p.height, p.offset_z};
    const double speed = std::max(1.0, p.speed_ms) / 1000;
    const bool ends = p.duration_ms > 0;
    // QuadHorn.js keeps animating until _endAnimation, even past the end.
    // Each animation ends the first frame its value passes the limit, so at
    // a given age it has ended when the value is past it now; animation 0
    // starts ended, any other number never ends.
    const auto ended_at = [&](double seconds) {
        const double lerp = seconds / speed;
        switch (p.animation) {
        case 0: return true;
        case 1: return lerp > p.height;
        case 2: return lerp > p.offset_z;
        case 3: return lerp > p.height / 2;
        case 4: return lerp >= 1.0;
        default: return false;
        }
    };
    const double seconds = age_ms / 1000;
    if (!ended_at(seconds)) {
        const double lerp = seconds / speed;
        switch (p.animation) {
        case 1: out.height = float(lerp); break;            // grow up
        case 2:                                              // move up
        case 3: out.offset_z = float(lerp); break;           // move up, over the ground a bit
        case 4: {                                            // emerge from riseDistance below, decelerating
            const double eased = 1 - (1 - lerp) * (1 - lerp);
            out.offset_z = float(p.offset_z - p.rise * (1 - eased));
            break;
        }
        default: break;
        }
    }
    if (!ends) return out;
    // fadeOut: alpha x clamp((endTick - tick) / fadeOut, 0, 1).
    if (p.fade_out_ms > 0) out.alpha = float(std::clamp((p.duration_ms - age_ms) / p.fade_out_ms, 0.0, 1.0));
    if (age_ms > p.duration_ms) {
        // Past endTick: animationOut sinks the whole spike (its offsetZ
        // replaced by -deltaEnd / speed x height) until it is below
        // -(height + offsetZ); otherwise (or with its animation unfinished)
        // it is removed.
        if (p.animation_out && ended_at(seconds)) {
            const double sink = -((age_ms - p.duration_ms) / 1000 / speed) * p.height;
            out.offset_z = float(sink);
            out.done = sink < -(p.height + p.offset_z);
        } else {
            out.done = true;
        }
    }
    return out;
}

} // namespace quad_horn
