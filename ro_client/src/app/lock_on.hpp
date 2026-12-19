// ui-finish (docs/9-archive/94-client-features/ui-finish.md §3): the lock-on arrow over
// the unit the hero is attacking.
//
// roBrowserLegacy src/Controls/EntityControl.js onFocus (lines 286-293) adds
// an attachment to the focused unit:
//   { uid: 'lockon', spr/act: 'data/sprite/cursors.spr/.act',
//     frame: Cursor.ACTION.LOCK (3), repeat: true, depth: 10.0 }
// and onFocusEnd removes it (also Entity.js clean() when the unit goes).
// Renderer/Entity/EntityAttachments.js renderAttachment draws it: action
// `frame` (no direction), frame floor((tick - startTick) / delay) % count with
// delay = attachment.delay || action.delay || 100, every layer of the frame
// at the unit's feet (position 0, 0; head false) through renderLayer, pulled
// in front of the units (depth 10, zIndex 500).
//
// The focused unit (EntityManager.setFocusEntity) is the one clicked to
// attack; with Preferences.Controls noctrl (default true,
// src/Preferences/Controls.js) a monster stays focused after the button is
// released (MapControl.js onMouseUp), until another unit or the ground is
// clicked or the unit goes. That is Online::target() here.
#pragma once

#include "ro/sprite.hpp"
#include "ro/sprite_raster.hpp"

#include <cstddef>
#include <cstdint>
#include <vector>

namespace ro {
class Vfs;
}

class LockOnArrow {
public:
    // EntityAttachments.js renderAttachment, repeat: the frame for a time
    // since the arrow appeared.
    [[nodiscard]] static std::size_t frame_at(double elapsed_ms, double delay_ms, std::size_t frames);
    // Rasterizes cursors.act action 3 (every layer of each frame, origin at
    // the feet) and its delay; false when the files are missing or bad.
    bool build(const ro::Sprite& sprite, const ro::Animation& animation);
    // build() from data/sprite/cursors.spr / .act, once.
    void load(const ro::Vfs& files);

    // The arrow for the current target (0: none) at now_ms; the animation
    // restarts when the target changes (attachments.add sets startTick).
    [[nodiscard]] const ro::RasterImage* image(std::uint32_t target, double now_ms);
    [[nodiscard]] std::size_t frames() const { return frames_.size(); }
    [[nodiscard]] double delay_ms() const { return delay_ms_; }

private:
    bool tried_ = false;
    std::vector<ro::RasterImage> frames_;
    double delay_ms_ = 100;
    std::uint32_t target_ = 0;
    double start_ms_ = 0;
};
