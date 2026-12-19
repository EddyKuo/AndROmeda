#pragma once

#include <array>
#include <optional>

#include "render/math.hpp"

// Where an emotion bubble (data/sprite/이팩트/emotion.spr/.act) hangs over a
// unit. GL-free so ro_client/tests/emotion_anchor_test.cpp can check it.
namespace client::emotion_anchor {

// roBrowserLegacy src/Renderer/Entity/EntityAttachments.js renderAttachment:
// an attachment added with head: true (Entity.js onEntityEmotion and
// onEntityQuestNotifyEffect) is drawn at position (0, -100), in the same
// sprite pixels as the body's layers (SpriteRenderer.js: offset / 175 * 5,
// a pixel being 1/35 cell), measured from the feet, not from the top of the
// body sprite. The ACT then adds its own small layer offsets (emotion.act
// action 0 frame 0: (-9, -10)), so the bubble's middle sits about 100 px
// over the feet whatever the body's height.
// rustnarok-client src/head_marks.rs ANCHOR = 20 world units straight up
// from the feet (MIT): with its 35 px a cell (world.rs SPRITE_SCALE, CELL 5)
// that is 140 px of world height, which the camera pitch (main.rs
// PITCH_RESET 50, the table's pitch_in 40 degrees) foreshortens to about
// 140 * cos 50..40 = 90..107 px up the screen (推論: our projection
// arithmetic, not stated there). Both put it about 100 px over the feet.
inline constexpr float lift_px = 100;

// Screen point `lift` world units straight up the screen from `feet`
// (world coordinates), as render_labels() lifts the name anchor: the lift
// goes in eye space along camera up, so it shrinks and grows with the zoom
// like the sprites. Pass lift_px * sprite_scale (world/world.hpp, 1/35 cell
// a sprite pixel). y grows downward; nullopt behind the camera.
inline std::optional<std::array<float, 2>> screen_over_feet(const Mat4& view, const Mat4& projection, Vec3 feet,
                                                            float lift, int width, int height) {
    auto eye = transform(view, {feet[0], feet[1], feet[2], 1});
    eye[1] += lift;
    const auto clip = transform(projection, eye);
    if (clip[3] <= 0) return std::nullopt;
    return std::array<float, 2>{(clip[0] / clip[3] + 1) * 0.5f * float(width),
                                (1 - clip[1] / clip[3]) * 0.5f * float(height)};
}

// The bubble's lowest point under its anchor: emotion.act moves the layer
// up 10 px (action 0 frame 0: (-9, -10)) and the bubble picture is about
// 32 px tall, so its bottom edge is about 6 px under the anchor; 2 px more
// leave a gap (推論: measured on the twRO emotion.spr frames, not a source
// number).
inline constexpr float below_anchor = 8;

// This client draws names and HP bars over the head, where the original
// draws them under the feet; an anchor whose bubble would cover them goes
// up until the bubble's bottom clears `labels_top` (screen y, grows
// downward). Anchors already higher stay.
inline float above_labels(float anchor_y, float labels_top) {
    return anchor_y + below_anchor > labels_top ? labels_top - below_anchor : anchor_y;
}

} // namespace client::emotion_anchor
