#include "world/camera_rig.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace camera_rig {

namespace {

float length(Vec3 v) { return std::sqrt(v[0] * v[0] + v[1] * v[1] + v[2] * v[2]); }
Vec3 minus(Vec3 a, Vec3 b) { return {a[0] - b[0], a[1] - b[1], a[2] - b[2]}; }
float mix(float a, float b, float t) { return a + (b - a) * t; }
float clamp_fov(float fov) { return std::isfinite(fov) ? std::clamp(fov, min_fov, max_fov) : classic_fov; }

constexpr float degrees = std::numbers::pi_v<float> / 180;

bool npc_in_range(const Settings& s, const Input& in) {
    if (!s.dialog || !in.dialog_npc) return false;
    const Vec3 to = minus(*in.dialog_npc, in.hero);
    return length({to[0], 0, to[2]}) <= dialog_max_cells * in.cell;
}

// The close-up's pitch and drawn distance once settled.
float close_pitch(const Input& in, std::optional<float> pitch) {
    return std::min(in.pitch, pitch.value_or(in.dialog_pitch.value_or(dialog_pitch)));
}

// The aim's offset from the hero for the close-up at `pitch`: the middle of
// the pair, lifted, then moved forward by drop_shift.
Vec3 offset_at(const Settings& s, const Input& in, float pitch) {
    const Vec3 to = minus(*in.dialog_npc, in.hero);
    Vec3 out{to[0] / 2, to[1] / 2 + dialog_lift, to[2] / 2};
    if (in.screen_drop > 0) {
        const float fov = clamp_fov(s.fov);
        const float shift = drop_shift(in.screen_drop, pitch, framed_distance(std::min(in.distance, dialog_distance), fov), fov);
        out[0] += std::sin(in.yaw * degrees) * shift;
        out[2] += std::cos(in.yaw * degrees) * shift;
    }
    return out;
}

// The NPC the close-up frames, when there is one near enough.
std::optional<Vec3> dialog_goal(const Settings& s, const Input& in) {
    if (!npc_in_range(s, in)) return std::nullopt;
    return offset_at(s, in, close_pitch(in, std::nullopt));
}

} // namespace

float approach(double dt_ms, double tau_ms) {
    if (tau_ms <= 0) return 1;
    if (!(dt_ms > 0)) return 0;
    return float(1.0 - std::exp(-dt_ms / tau_ms));
}

float drop_shift(float drop, float pitch, float distance, float fov) {
    drop = std::clamp(drop, 0.0f, max_screen_drop);
    if (drop <= 0) return 0;
    const float t = std::tan(clamp_fov(fov) * degrees / 2), p = pitch * degrees;
    const float below = std::sin(p) + drop * std::cos(p) * t;
    return below > 1e-4f ? drop * distance * t / below : 0;
}

Vec3 close_up_eye(const Settings& s, const Input& in, float pitch) {
    const Vec3 offset = npc_in_range(s, in) ? offset_at(s, in, pitch) : Vec3{};
    const float fov = clamp_fov(s.fov);
    const float d = framed_distance(std::min(in.distance, dialog_distance), fov);
    const float y = in.yaw * degrees, p = pitch * degrees;
    const Vec3 forward{std::sin(y) * std::cos(p), -std::sin(p), std::cos(y) * std::cos(p)};
    return {in.hero[0] + offset[0] - forward[0] * d, in.hero[1] + offset[1] - forward[1] * d,
            in.hero[2] + offset[2] - forward[2] * d};
}

float screen_y(const Settings& s, const Input& in, float pitch, Vec3 point) {
    const Vec3 eye = close_up_eye(s, in, pitch);
    const float y = in.yaw * degrees, p = pitch * degrees;
    const Vec3 forward{std::sin(y) * std::cos(p), -std::sin(p), std::cos(y) * std::cos(p)};
    // Camera up: perpendicular to forward in the vertical plane of the view.
    const Vec3 up{std::sin(y) * std::sin(p), std::cos(p), std::cos(y) * std::sin(p)};
    const Vec3 rel = minus(point, eye);
    const float depth = rel[0] * forward[0] + rel[1] * forward[1] + rel[2] * forward[2];
    const float height = rel[0] * up[0] + rel[1] * up[1] + rel[2] * up[2];
    const float t = std::tan(clamp_fov(s.fov) * degrees / 2);
    return depth > 1e-3f ? height / (depth * t) : 0;
}

float fit_drop(const Settings& s, const Input& in, float pitch, float band_top, float band_bottom) {
    const auto targets = sight_targets(s, in);
    if (targets.empty()) return 0;
    Input flat = in;
    flat.screen_drop = 0;
    float top = -1e9f, bottom = 1e9f;
    for (const auto& point : targets) {
        const float v = screen_y(s, flat, pitch, point);
        top = std::max(top, v), bottom = std::min(bottom, v);
    }
    return std::clamp((top + bottom) / 2 - (band_top + band_bottom) / 2, 0.0f, max_screen_drop);
}

std::vector<Vec3> sight_targets(const Settings& s, const Input& in) {
    if (!npc_in_range(s, in)) return {};
    const Vec3 h = in.hero, n = *in.dialog_npc;
    return {{h[0], h[1] + sight_low, h[2]}, {h[0], h[1] + sight_high, h[2]},
            {n[0], n[1] + sight_low, n[2]}, {n[0], n[1] + sight_high, n[2]}};
}

float clear_close_up_pitch(const Settings& s, const Input& in, const Blocked& blocked) {
    const auto targets = sight_targets(s, in);
    if (targets.empty() || in.pitch <= dialog_pitch) return std::min(in.pitch, dialog_pitch);
    const Vec3 side{std::cos(in.yaw * degrees) * sight_side, 0, -std::sin(in.yaw * degrees) * sight_side};
    const auto seen = [&](Vec3 eye, Vec3 point) {
        const Vec3 to = minus(point, eye);
        const float len = length(to);
        if (len <= sight_margin) return true;
        const float keep = (len - sight_margin) / len;
        return !blocked(eye, {eye[0] + to[0] * keep, eye[1] + to[1] * keep, eye[2] + to[2] * keep});
    };
    for (float pitch = dialog_pitch; pitch < in.pitch; pitch += pitch_step) {
        const Vec3 eye = close_up_eye(s, in, pitch);
        const bool clear = std::ranges::all_of(targets, [&](Vec3 p) {
            return seen(eye, p) && seen(eye, {p[0] + side[0], p[1], p[2] + side[2]}) &&
                   seen(eye, {p[0] - side[0], p[1], p[2] - side[2]});
        });
        if (clear) return pitch;
    }
    return in.pitch;
}

float framed_distance(float distance, float fov) {
    const float half = std::numbers::pi_v<float> / 360;
    return distance * std::tan(classic_fov * half) / std::tan(clamp_fov(fov) * half);
}

void Rig::add_trauma(float amount) {
    if (std::isfinite(amount)) trauma_ = std::clamp(trauma_ + amount, 0.0f, 1.0f);
}

Pose Rig::step(const Settings& s, const Input& in, double dt_ms, double now_ms) {
    const auto goal = dialog_goal(s, in);
    if (!has_ || in.map != map_) {
        // First frame or a new map: everything where it is going.
        has_ = true;
        map_ = in.map;
        follow_ = s.smooth ? in.hero : in.classic_aim;
        dialog_offset_ = goal.value_or(Vec3{});
        dialog_weight_ = goal ? 1.0f : 0.0f;
        in_dialog_ = bool(goal), user_moved_ = false;
        dialog_user_pitch_ = in.pitch, dialog_user_distance_ = in.distance;
        fov_ = clamp_fov(s.fov);
        last_hero_ = in.hero;
        trauma_ = 0;
        return pose(s, in, now_ms);
    }
    if (!s.smooth) follow_ = in.classic_aim;
    else if (length(minus(in.hero, last_hero_)) > snap_cells * in.cell) follow_ = in.hero; // a warp
    else {
        const float t = approach(dt_ms, tau_follow_ms);
        for (int i = 0; i < 3; ++i) follow_[i] += (in.hero[i] - follow_[i]) * t;
    }
    last_hero_ = in.hero;

    if (goal && !in_dialog_) {
        in_dialog_ = true, user_moved_ = false;
        dialog_user_pitch_ = in.pitch, dialog_user_distance_ = in.distance;
    } else if (!goal) {
        in_dialog_ = false;
    }
    // The user zoomed or tilted during the dialog: theirs from now on.
    if (in_dialog_ && (in.pitch != dialog_user_pitch_ || in.distance != dialog_user_distance_)) user_moved_ = true;
    const float lens = approach(dt_ms, tau_lens_ms);
    const Vec3 offset_goal = goal.value_or(Vec3{});
    for (int i = 0; i < 3; ++i) dialog_offset_[i] += (offset_goal[i] - dialog_offset_[i]) * lens;
    dialog_weight_ = mix(dialog_weight_, goal && !user_moved_ ? 1.0f : 0.0f, lens);
    fov_ = mix(fov_, clamp_fov(s.fov), lens);
    trauma_ = s.shake ? std::max(0.0f, trauma_ - trauma_decay * float(std::max(dt_ms, 0.0)) / 1000) : 0.0f;
    return pose(s, in, now_ms);
}

Vec3 Rig::shake(const Settings& s, double now_ms) const {
    if (!s.shake || trauma_ <= 0) return {};
    // 推論: three unrelated sines of 7 to 10 Hz, so the shake has no pattern
    // and is the same on every machine (no random numbers).
    const float a = shake_units * trauma_ * trauma_;
    const double t = now_ms / 1000;
    return {a * float(std::sin(t * 2 * std::numbers::pi * 9.1)), a * 0.6f * float(std::sin(t * 2 * std::numbers::pi * 7.3 + 1.1)),
            a * float(std::sin(t * 2 * std::numbers::pi * 10.3 + 2.3))};
}

Pose Rig::pose(const Settings& s, const Input& in, double now_ms) const {
    Pose out;
    Vec3 follow = follow_, offset = dialog_offset_;
    float weight = dialog_weight_, fov = fov_;
    if (!has_) {
        const auto goal = dialog_goal(s, in);
        follow = s.smooth ? in.hero : in.classic_aim;
        offset = goal.value_or(Vec3{});
        weight = goal ? 1.0f : 0.0f;
        fov = clamp_fov(s.fov);
    }
    const Vec3 shaken = shake(s, now_ms);
    for (int i = 0; i < 3; ++i) out.aim[i] = follow[i] + offset[i] + shaken[i];
    out.pitch = mix(in.pitch, close_pitch(in, std::nullopt), weight);
    out.fov = fov;
    out.distance = framed_distance(mix(in.distance, std::min(in.distance, dialog_distance), weight), fov);
    return out;
}

} // namespace camera_rig
