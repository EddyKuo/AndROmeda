#include "effects/effect_row_fields.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace effect_fields {

double number(const ro::EffectRow& row, const char* key, double fallback) {
    const auto found = row.numbers.find(key);
    return found == row.numbers.end() ? fallback : found->second;
}

bool flag(const ro::EffectRow& row, const char* key) { return number(row, key) != 0; }

void start(Instance& instance, const ro::EffectRow& row, std::optional<int> owner_direction, std::mt19937& random) {
    if (instance.ready) return;
    instance.ready = true;
    // Cylinder.js: angleX += Math.floor(Math.random() * effect.angleXRandom), ...
    constexpr const char* keys[3]{"angleXRandom", "angleYRandom", "angleZRandom"};
    for (std::size_t i = 0; i < 3; ++i) {
        const double range = number(row, keys[i]);
        if (range > 0) {
            instance.angle_add[i] = float(std::floor(std::uniform_real_distribution<double>(0, 1)(random) * range));
        }
    }
    // EffectManager.js: direction = attachedEntity && ownerEntity ? ownerEntity.direction : 0.
    instance.source_direction = row.attached && owner_direction ? *owner_direction : 0;
    // TwoDEffect.js: pulsePhase = sizePulse ? getRandomIntInclusive(0, 359) : 0.
    if (number(row, "sizePulseAmount") != 0) instance.pulse_phase = std::uniform_int_distribution<int>(0, 359)(random);
}

std::optional<float> two_d_alpha(const ro::EffectRow& row, double age_ms, double duration_ms, float alpha_max) {
    const double fade_in = std::max(0.0, number(row, "fadeInMs"));
    const auto out = row.numbers.find("fadeOutStartMs");
    const double fade_out = out != row.numbers.end() && out->second >= 0 ? out->second : -1;
    if (fade_in <= 0 && fade_out < 0) return std::nullopt;
    double alpha = alpha_max;
    if (fade_in > 0 && age_ms < fade_in) {
        alpha = age_ms * alpha_max / fade_in;
    } else if (fade_out >= 0 && age_ms > fade_out) {
        alpha = (duration_ms - age_ms) * alpha_max / std::max(duration_ms - fade_out, 1.0);
    } else if (flag(row, "fadeIn") && age_ms < duration_ms / 4) {
        alpha = age_ms * alpha_max / (duration_ms / 4);
    } else if (flag(row, "fadeOut") && age_ms > duration_ms / 2 + duration_ms / 4) {
        alpha = (duration_ms - age_ms) * alpha_max / (duration_ms / 4);
    }
    return float(std::clamp(alpha, 0.0, 1.0));
}

float two_d_pulse(const ro::EffectRow& row, const Instance& instance, double age_ms) {
    const double amount = number(row, "sizePulseAmount");
    if (amount == 0) return 1;
    const double phase = instance.pulse_phase + age_ms / (1000.0 / 60) * number(row, "sizePulseDegPerTick");
    return float(1 + amount * std::sin(phase * std::numbers::pi / 180));
}

std::array<float, 3> cylinder_angles(const ro::EffectRow& row, const Instance& instance) {
    auto angles = row.cylinder_shape.angle;
    for (std::size_t i = 0; i < 3; ++i) angles[i] += instance.angle_add[i];
    // Cylinder.js: rotateWithSource -> angleY += 180 + direction * -45.
    if (flag(row, "rotateWithSource")) angles[1] += 180 + float(instance.source_direction) * -45;
    return angles;
}

CameraTurn cylinder_camera(const ro::EffectRow& row, float camera_pitch, float camera_yaw) {
    CameraTurn turn;
    const bool with_camera = flag(row, "rotateWithCamera"), fixed = flag(row, "fixedPerspective");
    if (!with_camera && !fixed) return turn;
    turn.active = true;
    const auto& pos = row.cylinder_shape.pos;
    float magic = pos[1];
    if (fixed) {
        // vcRad = (Camera.angle[0] - 180) deg: the camera's pitch (Camera.js
        // range 230 -> 50, this project's default pitch).
        turn.pitch = camera_pitch;
        const float vc = camera_pitch * std::numbers::pi_v<float> / 180;
        if (pos[2] != 0) {
            turn.offset[2] += pos[2] * std::cos(vc) - pos[1] * std::sin(vc);
            magic = pos[1] * std::sin(vc) + pos[2] * std::sin(vc);
        }
    }
    // hcRad = Camera.angle[1] deg: the camera's turn (the yaw the 3D rows'
    // rotateWithCamera use in main.cpp). As in Cylinder.js, posZ is only
    // used in the fixedPerspective branch above.
    turn.yaw = camera_yaw;
    const float hc = camera_yaw * std::numbers::pi_v<float> / 180;
    if (pos[0] != 0 || pos[1] != 0) {
        turn.offset[0] += pos[0] * std::cos(hc) - magic * std::sin(hc);
        turn.offset[1] += magic * std::cos(hc) + pos[0] * std::sin(hc);
    }
    return turn;
}

SpritePlay sprite_play(const ro::EffectRow& row, double action_delay_ms) {
    SpritePlay play;
    play.action = std::size_t(std::max(0.0, number(row, "frame")));
    // EntityAttachments.js: Math.max(1, attachment.delay || action.delay || 100).
    const double delay = number(row, "delayFrame");
    play.frame_ms = std::max(1.0, delay > 0 ? delay : action_delay_ms > 0 ? action_delay_ms : 100.0);
    play.stop_at_end = flag(row, "stopAtEnd");
    return play;
}

} // namespace effect_fields
