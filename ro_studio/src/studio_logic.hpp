#pragma once

// ro_studio logic without Qt, so ro_studio/tests can check it.

#include "ro/sprite.hpp"

#include <array>
#include <cstdint>
#include <optional>
#include <vector>

namespace studio {

// Milliseconds between frames of an ACT action. interval is in 24 ms units
// (ro_core/src/paperdoll.cpp duration); NaN, infinite, zero or negative
// values fall back to 150 ms like the composer instead of a 1 ms busy timer.
[[nodiscard]] int frame_interval_ms(float interval);

// Whether a body action with this many frames needs the play timer: stand
// and sit count one frame (body_frame_count) and draw the same picture.
[[nodiscard]] constexpr bool animates(std::size_t body_frames) { return body_frames > 1; }

// A SPR without ACT is previewed image by image: indexed images first, then
// the true-colour ones.
[[nodiscard]] std::size_t sprite_image_count(const ro::Sprite& sprite);
struct SpriteImageRef {
    bool true_color = false;
    std::size_t index = 0;
    bool operator==(const SpriteImageRef&) const = default;
};
[[nodiscard]] std::optional<SpriteImageRef> sprite_image_at(const ro::Sprite& sprite, std::size_t index);

// The item filling each of the six equipment slots (hat_top, hat_middle,
// hat_bottom, weapon, shield, robe); a tall headgear fills several.
using WornItems = std::array<std::optional<std::uint32_t>, 6>;
// Clears every slot the item fills; returns their indexes.
std::vector<std::size_t> take_off(WornItems& worn, std::uint32_t item_id);

// A source-model row from a proxy index row (-1 for an invalid index), or
// nothing when it is out of range.
[[nodiscard]] std::optional<std::size_t> checked_row(int row, std::size_t rows);

} // namespace studio
