#pragma once

// EffectTable.js row fields that change how one row is drawn (skill-hit-items,
// docs/9-archive/94-client-features/skill-hit-items.md §4):
//  - 2D rows (roBrowserLegacy src/Renderer/Effects/TwoDEffect.js twoDAlpha /
//    twoDPulse): fadeInMs, fadeOutStartMs, sizePulse;
//  - CYLINDER rows (src/Renderer/Effects/Cylinder.js constructor and render):
//    angleXRandom / angleYRandom / angleZRandom, rotateWithSource,
//    rotateWithCamera, fixedPerspective;
//  - SPR rows (src/Renderer/EffectManager.js spamSprite ->
//    src/Renderer/Entity/EntityAttachments.js add / render): direction,
//    stopAtEnd, delayFrame.
// The row's fields come from ro::EffectRow::numbers (booleans as 0 / 1;
// tools/datagen/build_appearance.py flattens sizePulse to sizePulseAmount and
// sizePulseDegPerTick).

#include "ro/appearance.hpp"

#include <array>
#include <cstddef>
#include <optional>
#include <random>

namespace effect_fields {

// What a row picks once, when it starts (the JS constructors):
// Cylinder.js angle*Random (Math.floor(Math.random() * n), added to angle*),
// the source's direction for rotateWithSource (EffectManager.js: the owner
// entity's direction when attachedEntity, else 0), and TwoDEffect.js
// pulsePhase (getRandomIntInclusive(0, 359) when sizePulse is set).
struct Instance {
    bool ready = false;
    std::array<float, 3> angle_add{};
    int source_direction = 0;
    double pulse_phase = 0;
};
void start(Instance& instance, const ro::EffectRow& row, std::optional<int> owner_direction, std::mt19937& random);

[[nodiscard]] double number(const ro::EffectRow& row, const char* key, double fallback = 0);
[[nodiscard]] bool flag(const ro::EffectRow& row, const char* key);

// TwoDEffect.js twoDAlpha, for a row with fadeInMs or fadeOutStartMs; nullopt
// when it has neither (the caller keeps its fadeIn / fadeOut quarters).
[[nodiscard]] std::optional<float> two_d_alpha(const ro::EffectRow& row, double age_ms, double duration_ms,
                                               float alpha_max);
// TwoDEffect.js twoDPulse: 1 + amount * sin(phase + age / (1000 / 60) * degPerTick).
[[nodiscard]] float two_d_pulse(const ro::EffectRow& row, const Instance& instance, double age_ms);

// Cylinder.js: the angles in degrees, with the random part and
// rotateWithSource (angleY += 180 + direction * -45).
[[nodiscard]] std::array<float, 3> cylinder_angles(const ro::EffectRow& row, const Instance& instance);

// Cylinder.js render, rotateWithCamera / fixedPerspective: after the row's own
// rotation the matrix turns by Rx(Camera.angle[0] - 180) (fixedPerspective
// only) then Ry(Camera.angle[1]), and posX / posY (with fixedPerspective also
// posZ) turn with the camera. Angles in degrees; offsets in cells, in
// Cylinder.js's frame (x, y on the ground, z up).
struct CameraTurn {
    bool active = false;
    std::optional<float> pitch; // fixedPerspective: Camera.angle[0] - 180
    float yaw = 0;              // Camera.angle[1]
    std::array<float, 3> offset{};
};
[[nodiscard]] CameraTurn cylinder_camera(const ro::EffectRow& row, float camera_pitch, float camera_yaw);

// EntityAttachments.js render for an SPR row (EffectManager.js spamSprite
// hands frame, delayFrame as delay, stopAtEnd and direction):
//  - action: "frame". spamSprite also passes direction: !!effect.direction,
//    but EntityAttachments.js add() then sets attachment.direction =
//    attachment.hasOwnProperty('frame') ? false : true, and spamSprite always
//    sets the frame property, so direction never turns on there; kept the
//    same here (rows 584 and 645 play action "frame", 0).
//  - one frame every delayFrame ms, else the action's own delay;
//  - stopAtEnd: once through, stay on the last frame instead of ending.
struct SpritePlay {
    std::size_t action = 0;
    double frame_ms = 0;
    bool stop_at_end = false;
};
[[nodiscard]] SpritePlay sprite_play(const ro::EffectRow& row, double action_delay_ms);

} // namespace effect_fields
