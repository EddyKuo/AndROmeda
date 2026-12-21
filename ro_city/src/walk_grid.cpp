#include "ro_city/walk_grid.hpp"

#include <cmath>
#include <fstream>
#include <stdexcept>

namespace ro_city {

std::optional<float> WalkGrid::height_at(float east, float north) const {
    const auto* cell = at(int(std::floor(east)), int(std::floor(north)));
    if (!cell) return std::nullopt;
    const float u = east - std::floor(east), v = north - std::floor(north);
    const auto& h = cell->heights;
    const float value = std::lerp(std::lerp(h[0], h[1], u), std::lerp(h[2], h[3], u), v);
    return std::isfinite(value) ? std::optional(value) : std::nullopt;
}

WalkGrid load_walk_grid(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    std::uint32_t head[3]{};
    in.read(reinterpret_cast<char*>(head), sizeof head);
    if (!in || head[0] != 0x4B4C4157 || head[1] == 0 || head[2] == 0 || head[1] > 4096 || head[2] > 4096)
        throw std::runtime_error("Not a walk grid: " + path.string());
    WalkGrid grid{head[1], head[2], {}};
    grid.cells.resize(std::size_t(head[1]) * head[2]);
    static_assert(sizeof(WalkGrid::Cell) == 20);
    in.read(reinterpret_cast<char*>(grid.cells.data()), std::streamsize(grid.cells.size() * sizeof(WalkGrid::Cell)));
    if (!in) throw std::runtime_error("Walk grid is cut short: " + path.string());
    return grid;
}

} // namespace ro_city
