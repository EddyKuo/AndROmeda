#include "effects/level99_bubble.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace {

constexpr float cell = 5;                  // world units in a cell
constexpr float game_to_cells = 0.1f * 2.2f; // Level99Bubble.js GAME_TO_WORLD (cells)
constexpr float scale_mult = 0.6f;         // debugConfig.scaleMult
constexpr float drift = 0.15f;             // REF_DRIFT_K
constexpr float alpha_offset = 20, alpha_gain = 30; // REF_ALPHA_OFFSET, REF_ALPHA_GAIN
constexpr float base_lift = 0.05f;         // BASE_LIFT (cells)
constexpr double step_ms = 25;             // RAG_TICK_MS
constexpr float deg = std::numbers::pi_v<float> / 180;

// ANCHOR_SIGNS and ANCHOR_PHASE_OFFSETS: B_pre, B_now, T_pre, T_now.
constexpr int signs[4][2]{{1, 1}, {-1, -1}, {1, -1}, {-1, 1}};
constexpr int phase_of[4][2]{{0, 2}, {4, 6}, {8, 10}, {12, 14}};

float wrap_degrees(float angle) {
    angle = std::fmod(angle, 360.0f);
    return angle < 0 ? angle + 360 : angle;
}

} // namespace

Level99Bubble::Level99Bubble(int flag1, std::mt19937& seeds) : flag1_(flag1), random_(seeds()) {
    // Level99Bubble.js constructor: blue radius 2.4, ghost 3.2 (one column,
    // falling 0.6 from up to 60), white 0.8.
    ghost_ = flag1 == 11 || flag1 == 3;
    base_radius_ = flag1 == 1 ? 2.4f : ghost_ ? 3.2f : 0.8f;
    fall_ = ghost_ ? 0.6f : 0.15f;
    seed_max_ = ghost_ ? 60.0f : 99.0f;
    reset_y_ = ghost_ ? -60.0f : -30.0f;
    columns_.resize(ghost_ ? 1 : 4);
    for (auto& column : columns_) {
        for (int p = 0; p < 16; ++p) {
            column.phases[std::size_t(p)] = random(0, 360);
            column.targets[std::size_t(p)] = random(0, 360);
        }
        for (auto& anchor : column.anchors) anchor = {0, random(0, seed_max_), 0}; // createAnchor
    }
}

float Level99Bubble::random(float low, float high) {
    return std::uniform_real_distribution<float>(low, high)(random_);
}

void Level99Bubble::advance_phase(float& current, float& target, float scale) {
    // advancePhase: 2-3 degrees a step toward a random target, a new target
    // once there.
    const float diff = std::fmod(target - current + 540.0f, 360.0f) - 180;
    const float step = (2 + random(0, 1)) * scale;
    if (std::abs(diff) <= step) {
        current = target;
        target = random(0, 360);
    } else {
        current = wrap_degrees(current + (diff > 0 ? step : diff < 0 ? -step : 0));
    }
}

void Level99Bubble::advance(double now_ms) {
    // render: stepScale = min(tick - lastTick, 250) / 25.
    const double dt = last_ms_ < 0 ? 0 : std::min(now_ms - last_ms_, 250.0);
    last_ms_ = now_ms;
    const float scale = float(std::max(0.0, dt) / step_ms);
    if (scale <= 0) return;
    for (auto& column : columns_) {
        for (int i = 0; i < 16; ++i) advance_phase(column.phases[std::size_t(i)], column.targets[std::size_t(i)], scale);
        for (int a = 0; a < 4; ++a) {
            // updateAnchor: jitter once out of the ground (y < 0), fall by v,
            // start again from a random height below -30.
            auto& anchor = column.anchors[std::size_t(a)];
            const int pa = phase_of[a][0], pb = phase_of[a][1];
            if (anchor.y < 0) {
                anchor.x += float(signs[a][0]) * drift * std::sin(column.phases[std::size_t(pa)] * deg) * scale;
                anchor.z += float(signs[a][1]) * drift * std::sin(column.phases[std::size_t(pb)] * deg) * scale;
            }
            anchor.y -= fall_ * scale;
            if (anchor.y < reset_y_) {
                anchor = {0, random(0, seed_max_), 0};
                column.phases[std::size_t(pa)] = random(0, 360);
                column.targets[std::size_t(pa)] = random(0, 360);
                column.phases[std::size_t(pb)] = random(0, 360);
                column.targets[std::size_t(pb)] = random(0, 360);
            }
        }
    }
}

std::vector<Level99Bubble::Quad> Level99Bubble::quads(Vec3 base) const {
    std::vector<Quad> out;
    for (const auto& column : columns_) {
        for (const auto& anchor : column.anchors) {
            if (anchor.y > 0) continue; // still in the ground
            // computeAlpha: clamp(250 + 30 (y + 20), 0, 250) / 255.
            const float alpha = std::clamp(250 + alpha_gain * (anchor.y + alpha_offset), 0.0f, 250.0f) / 255;
            if (alpha <= 0) continue;
            // basePos is 0.05 cells over the ground; the GL frame's Y is down.
            out.push_back({{base[0] + anchor.x * game_to_cells * cell,
                            base[1] + (base_lift - anchor.y * game_to_cells) * cell,
                            base[2] + anchor.z * game_to_cells * cell},
                           alpha});
        }
    }
    return out;
}

float Level99Bubble::radius() const { return base_radius_ * game_to_cells * scale_mult * cell; }

std::array<float, 3> Level99Bubble::color() const {
    // pickColor: blue (80, 80, 255), ghost grey 0.85, else white.
    if (flag1_ == 1) return {80.0f / 255, 80.0f / 255, 1};
    if (ghost_) return {0.85f, 0.85f, 0.85f};
    return {1, 1, 1};
}
