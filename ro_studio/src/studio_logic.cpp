#include "studio_logic.hpp"

#include <algorithm>
#include <cmath>

namespace studio {

int frame_interval_ms(float interval) {
    // ro_core/src/paperdoll.cpp duration: interval * 24 ms, else 150 ms.
    if (!std::isfinite(interval) || interval <= 0) return 150;
    // Upper bound so the int conversion is defined (inference: no official
    // action waits a minute per frame).
    const double ms = std::min(double(interval) * 24.0, 60000.0);
    return std::max(1, int(std::lround(ms)));
}

std::size_t sprite_image_count(const ro::Sprite& sprite) {
    return sprite.indexed.size() + sprite.true_color.size();
}

std::optional<SpriteImageRef> sprite_image_at(const ro::Sprite& sprite, std::size_t index) {
    if (index < sprite.indexed.size()) return SpriteImageRef{false, index};
    index -= sprite.indexed.size();
    if (index < sprite.true_color.size()) return SpriteImageRef{true, index};
    return std::nullopt;
}

std::vector<std::size_t> take_off(WornItems& worn, std::uint32_t item_id) {
    std::vector<std::size_t> freed;
    for (std::size_t i = 0; i < worn.size(); ++i) {
        if (worn[i] != item_id) continue;
        worn[i].reset();
        freed.push_back(i);
    }
    return freed;
}

std::optional<std::size_t> checked_row(int row, std::size_t rows) {
    if (row < 0 || std::size_t(row) >= rows) return std::nullopt;
    return std::size_t(row);
}

} // namespace studio
