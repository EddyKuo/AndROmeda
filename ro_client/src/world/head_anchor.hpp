#pragma once

#include <cstdint>
#include <iterator>
#include <unordered_map>

// float57: the height over the feet that a unit's name, HP bar, damage
// numbers and emotion bubble hang from (render_world.cpp render_units ->
// heights -> render_overlays.cpp render_labels heads / emotion_spots).
// GL-free so ro_client/tests/head_anchor_test.cpp can check it.
//
// That height is the top of the frame being drawn (ro::rasterize
// origin_y). While a unit dies, the top of its DIE action can climb far up
// the screen: poring.act action 4 (die) frames go from 29 to 180 px over
// the feet as the drop flies off (twRO data.grf, the top of each frame's
// layers, direction 0), lunatic.act from 18 to 44 px, fabre.act from 18
// to 103 px. Every label anchored there then moved up with it (user report 2026-12-19: 「怪死亡後, 受到的傷害數字和表情會往上移動」).
//
// roBrowserLegacy anchors none of these to the sprite's frame:
// src/Renderer/Effects/Damage.js render (lines 581-649) places a number at
// damage.entity.position (the feet) plus a fixed height, and
// src/Renderer/Entity/EntityAttachments.js renderAttachment draws an
// emotion (head: true) at a fixed (0, -100) px over the feet
// (emotion_anchor.hpp). So a dying unit keeps the height it had while
// alive: the last frame top drawn before the death action started.
namespace client::head_anchor {

class Held {
public:
    // The height to anchor labels at for `unit` this frame. `drawn` is the
    // top of the frame drawn now; `dead` is Character::dead() (the held
    // DIE action, Character::die). Unit 0 (nothing to remember) and a unit
    // first seen already dead (a player entering lying down) use `drawn`.
    int height(std::uint32_t unit, int drawn, bool dead) {
        if (!unit) return drawn;
        auto& slot = slots_[unit];
        slot.seen = true;
        if (!dead) {
            slot.height = drawn;
            slot.known = true;
            return drawn;
        }
        return slot.known ? slot.height : drawn;
    }
    // Forget units not drawn since the last sweep (removed or out of sight).
    void sweep() {
        for (auto it = slots_.begin(); it != slots_.end();) {
            if (!it->second.seen) {
                it = slots_.erase(it);
            } else {
                it->second.seen = false;
                ++it;
            }
        }
    }
    [[nodiscard]] std::size_t size() const { return slots_.size(); }

private:
    struct Slot {
        int height = 0;
        bool known = false;
        bool seen = false;
    };
    std::unordered_map<std::uint32_t, Slot> slots_;
};

} // namespace client::head_anchor
