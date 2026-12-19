#include "app/grid_selector.hpp"

#include "ro/texture.hpp"

#include <cmath>

namespace grid_selector {

ro::TextureImage tint(const ro::TextureImage& grid) {
    ro::TextureImage out = grid;
    for (auto& texel : out.pixels) {
        texel = {50, 240, 160, std::uint8_t(std::lround(texel[3] * 0.6))}; // GridSelector.js init
    }
    return out;
}

std::vector<std::array<float, 5>> quad(const ro::GatMap& map, ro::GridPoint cell, float cell_size) {
    const auto& h = map.tile(cell).heights; // file space, Y down: SW, SE, NW, NE
    const float lift = 0.1f * cell_size;    // GridSelector.vs: position.y -= 0.1 (cells)
    const float x0 = float(cell.x) * cell_size, x1 = x0 + cell_size;
    const float z0 = float(cell.y) * cell_size, z1 = z0 + cell_size;
    const std::array<float, 5> sw{x0, -h[0] + lift, z0, 0, 0}, se{x1, -h[1] + lift, z0, 1, 0},
        nw{x0, -h[2] + lift, z1, 0, 1}, ne{x1, -h[3] + lift, z1, 1, 1};
    // GridSelector.js draws a TRIANGLE_STRIP sw, se, nw, ne.
    return {sw, se, nw, se, ne, nw};
}

bool shown(const ro::GatMap& map, std::optional<ro::GridPoint> cell) {
    if (!cell || cell->x >= map.width() || cell->y >= map.height()) return false;
    const auto& tile = map.tile(*cell);
    for (float h : tile.heights) {
        if (!std::isfinite(h)) return false;
    }
    return tile.walkable();
}

} // namespace grid_selector
