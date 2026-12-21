#pragma once

#include <array>
#include <cstdint>
#include <filesystem>
#include <optional>
#include <vector>

namespace ro_city {

// The map's walk cells as ro_city_export writes them (<map>.walk, little
// endian): "WALK", width, height, then for each cell from the south-west,
// row by row, the corner heights SW, SE, NW, NE (in cells, up) and 1 when
// units can walk there.
struct WalkGrid {
    struct Cell {
        std::array<float, 4> heights;
        std::uint32_t walkable;
    };
    std::uint32_t width = 0, height = 0;
    std::vector<Cell> cells;

    [[nodiscard]] const Cell* at(int x, int y) const {
        if (x < 0 || y < 0 || x >= int(width) || y >= int(height)) return nullptr;
        return &cells[std::size_t(y) * width + std::size_t(x)];
    }
    [[nodiscard]] bool walkable(int x, int y) const {
        const auto* cell = at(x, y);
        return cell && cell->walkable;
    }
    // Height in cells at a point given in cells; nothing outside the map.
    [[nodiscard]] std::optional<float> height_at(float east, float north) const;
};

[[nodiscard]] WalkGrid load_walk_grid(const std::filesystem::path& path);

} // namespace ro_city
