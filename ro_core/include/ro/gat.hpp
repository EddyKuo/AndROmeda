#pragma once

#include <array>
#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <vector>

namespace ro {

struct GridPoint {
    std::uint32_t x, y;
    bool operator==(const GridPoint&) const = default;
};

struct GatTile {
    // File-space heights, ordered SW, SE, NW, NE.
    std::array<float, 4> heights;
    std::uint32_t terrain;

    [[nodiscard]] bool walkable() const noexcept;
};

enum class PathRules {
    // Shortest path with an admissible octile heuristic and no length limit.
    octile,
    // rAthena path_search: 10/14 costs, Manhattan heuristic, 32-step limit.
    // Use this to predict the cells the server will walk.
    rathena,
};

class GatMap {
public:
    explicit GatMap(std::span<const std::byte> bytes);

    [[nodiscard]] std::uint32_t width() const noexcept { return width_; }
    [[nodiscard]] std::uint32_t height() const noexcept { return height_; }
    [[nodiscard]] const GatTile& tile(GridPoint point) const;
    // Changes a cell's type (ZC_UPDATE_MAPINFO: an ice wall makes it 5, a
    // wall, and restores the old type when it melts). Ignores cells outside.
    void set_terrain(GridPoint point, std::uint32_t terrain) noexcept;
    // Corner heights that are NaN or infinite in the file (seen in shipped
    // maps) are kept; this counts them.
    [[nodiscard]] std::size_t non_finite_heights() const noexcept { return non_finite_heights_; }
    // World units measured from the southwest corner. Normalized height is
    // Y-up. Returns no sample outside the map, for non-finite coordinates, or
    // when a corner of the cell is non-finite.
    [[nodiscard]] std::optional<float> height_at(double east, double north,
                                                 double tile_size = 5) const;
    // Includes both endpoints. Returns an empty path when either endpoint is
    // blocked or unreachable. Diagonal steps cannot cut blocked corners.
    [[nodiscard]] std::vector<GridPoint> find_path(GridPoint start, GridPoint goal,
                                                   PathRules rules = PathRules::octile) const;

private:
    [[nodiscard]] std::vector<GridPoint> find_path_rathena(GridPoint start, GridPoint goal) const;
    [[nodiscard]] bool inside(GridPoint point) const noexcept;
    [[nodiscard]] std::size_t index(GridPoint point) const noexcept;

    std::uint32_t width_, height_;
    std::vector<GatTile> tiles_;
    std::size_t non_finite_heights_ = 0;
};

} // namespace ro
