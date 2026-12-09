#include "ro/gat.hpp"

#include <algorithm>
#include <bit>
#include <cmath>
#include <limits>
#include <queue>
#include <stdexcept>
#include <string_view>

namespace ro {
namespace {

std::uint32_t read_u32(std::span<const std::byte>& bytes) {
    if (bytes.size() < 4) throw std::runtime_error("Truncated GAT data");
    std::uint32_t value = 0;
    for (unsigned i = 0; i < 4; ++i) {
        value |= std::to_integer<std::uint32_t>(bytes[i]) << (i * 8);
    }
    bytes = bytes.subspan(4);
    return value;
}

struct Candidate {
    std::size_t cell;
    std::uint64_t cost;
    std::uint64_t estimate;

    bool operator<(const Candidate& other) const noexcept {
        return estimate > other.estimate;
    }
};

std::uint64_t distance(GridPoint a, GridPoint b) {
    const std::uint64_t dx = std::max(a.x, b.x) - std::min(a.x, b.x);
    const std::uint64_t dy = std::max(a.y, b.y) - std::min(a.y, b.y);
    return 10 * std::max(dx, dy) + 4 * std::min(dx, dy);
}

} // namespace

bool GatTile::walkable() const noexcept {
    const auto type = terrain & 0x7fffffffU;
    return type == 0 || type == 2 || type == 3 || type == 4 || type == 6;
}

GatMap::GatMap(std::span<const std::byte> bytes) {
    if (!bytes.empty() && bytes.front() == std::byte{0}) bytes = bytes.subspan(1);
    if (bytes.size() < 14 ||
        std::string_view(reinterpret_cast<const char*>(bytes.data()), 4) != "GRAT") {
        throw std::runtime_error("Invalid GAT header");
    }
    if (bytes[4] != std::byte{1} || (bytes[5] != std::byte{2} && bytes[5] != std::byte{3})) {
        throw std::runtime_error("Unsupported GAT version");
    }
    bytes = bytes.subspan(6);
    width_ = read_u32(bytes);
    height_ = read_u32(bytes);
    const auto count = std::uint64_t(width_) * height_;
    if (!width_ || !height_ || count > bytes.size() / 20 || count * 20 != bytes.size()) {
        throw std::runtime_error("Invalid GAT dimensions or tile data length");
    }
    tiles_.reserve(static_cast<std::size_t>(count));
    for (std::uint64_t i = 0; i < count; ++i) {
        GatTile tile{};
        for (auto& height : tile.heights) {
            height = std::bit_cast<float>(read_u32(bytes));
            // Kept as is: rAthena mapcache only compares the SW height with the
            // water level (NaN compares false), so such maps load on the server.
            if (!std::isfinite(height)) ++non_finite_heights_;
        }
        tile.terrain = read_u32(bytes);
        tiles_.push_back(tile);
    }
}

bool GatMap::inside(GridPoint point) const noexcept {
    return point.x < width_ && point.y < height_;
}

std::size_t GatMap::index(GridPoint point) const noexcept {
    return std::size_t(point.y) * width_ + point.x;
}

void GatMap::set_terrain(GridPoint point, std::uint32_t terrain) noexcept {
    if (inside(point)) tiles_[index(point)].terrain = terrain;
}

const GatTile& GatMap::tile(GridPoint point) const {
    if (!inside(point)) throw std::out_of_range("GAT coordinate outside map");
    return tiles_[index(point)];
}

std::optional<float> GatMap::height_at(double east, double north, double tile_size) const {
    if (!std::isfinite(tile_size) || tile_size <= 0 || !std::isfinite(east) ||
        !std::isfinite(north) || east < 0 || north < 0) return std::nullopt;
    const auto x = east / tile_size, y = north / tile_size;
    if (x >= width_ || y >= height_) return std::nullopt;
    const GridPoint cell{static_cast<std::uint32_t>(x), static_cast<std::uint32_t>(y)};
    const auto& corners = tile(cell).heights;
    if (!std::ranges::all_of(corners, [](float h) { return std::isfinite(h); })) return std::nullopt;
    const auto u = x - cell.x, v = y - cell.y;
    return -static_cast<float>(std::lerp(std::lerp(double(corners[0]), double(corners[1]), u),
                                        std::lerp(double(corners[2]), double(corners[3]), u), v));
}

std::vector<GridPoint> GatMap::find_path(GridPoint start, GridPoint goal, PathRules rules) const {
    if (rules == PathRules::rathena) return find_path_rathena(start, goal);
    if (!inside(start) || !inside(goal) || !tile(start).walkable() || !tile(goal).walkable()) {
        return {};
    }

    const auto to_point = [this](std::size_t cell) -> GridPoint {
        return {static_cast<std::uint32_t>(cell % width_), static_cast<std::uint32_t>(cell / width_)};
    };
    constexpr auto unvisited = std::numeric_limits<std::uint64_t>::max();
    const auto initial = index(start);
    const auto target = index(goal);
    std::vector<std::uint64_t> costs(tiles_.size(), unvisited);
    std::vector<std::size_t> parents(tiles_.size(), tiles_.size());
    std::priority_queue<Candidate> open;
    costs[initial] = 0;
    open.push({initial, 0, distance(start, goal)});

    while (!open.empty()) {
        const auto current = open.top();
        open.pop();
        if (current.cost != costs[current.cell]) continue;
        if (current.cell == target) {
            std::vector<GridPoint> path;
            for (auto cell = target; cell != initial; cell = parents[cell]) {
                path.push_back(to_point(cell));
            }
            path.push_back(start);
            std::ranges::reverse(path);
            return path;
        }

        const auto point = to_point(current.cell);
        for (int dy = -1; dy <= 1; ++dy) {
            for (int dx = -1; dx <= 1; ++dx) {
                if (!dx && !dy) continue;
                const auto x = std::int64_t(point.x) + dx;
                const auto y = std::int64_t(point.y) + dy;
                if (x < 0 || y < 0 || x >= width_ || y >= height_) continue;
                const GridPoint next{static_cast<std::uint32_t>(x), static_cast<std::uint32_t>(y)};
                if (!tile(next).walkable()) continue;
                if (dx && dy &&
                    (!tile({point.x, next.y}).walkable() || !tile({next.x, point.y}).walkable())) continue;

                const auto neighbor = index(next);
                const auto cost = current.cost + distance(point, next);
                if (cost >= costs[neighbor]) continue;
                costs[neighbor] = cost;
                parents[neighbor] = current.cell;
                open.push({neighbor, cost, cost + distance(next, goal)});
            }
        }
    }
    return {};
}

// Mirrors rAthena path_search (src/map/path.cpp, A* branch): straight steps cost
// MOVE_COST 10, diagonals MOVE_DIAGONAL_COST 14, the heuristic is the
// inadmissible Manhattan distance x10 that rAthena attributes to the game client,
// neighbors are expanded in rAthena's order, the start cell is not checked, and
// paths longer than MAX_WALKPATH (32) steps are rejected. Ties in rAthena's binary
// heap may still order equal-cost nodes differently.
std::vector<GridPoint> GatMap::find_path_rathena(GridPoint start, GridPoint goal) const {
    constexpr std::size_t max_walkpath = 32;
    if (!inside(start) || !inside(goal) || !tile(goal).walkable()) return {};
    const auto manhattan = [&](std::int64_t x, std::int64_t y) {
        return std::uint64_t(10 * (std::abs(std::int64_t(goal.x) - x) + std::abs(std::int64_t(goal.y) - y)));
    };
    struct Open {
        std::uint64_t f;
        std::uint64_t order;
        std::size_t cell;
        bool operator<(const Open& other) const noexcept {
            return f != other.f ? f > other.f : order > other.order;
        }
    };
    constexpr auto unvisited = std::numeric_limits<std::uint64_t>::max();
    std::vector<std::uint64_t> costs(tiles_.size(), unvisited);
    std::vector<std::size_t> parents(tiles_.size(), tiles_.size());
    std::vector<bool> closed(tiles_.size(), false);
    std::priority_queue<Open> open;
    std::uint64_t order = 0;
    const auto initial = index(start);
    costs[initial] = 0;
    open.push({manhattan(start.x, start.y), order++, initial});
    const auto blocked = [&](std::int64_t x, std::int64_t y) {
        return x < 0 || y < 0 || x >= width_ || y >= height_ ||
               !tiles_[std::size_t(y) * width_ + std::size_t(x)].walkable();
    };
    while (!open.empty()) {
        const auto current = open.top();
        open.pop();
        if (closed[current.cell]) continue;
        closed[current.cell] = true;
        const std::int64_t x = current.cell % width_, y = current.cell / width_;
        if (current.cell == index(goal)) {
            std::vector<GridPoint> path;
            for (auto cell = current.cell; cell != initial; cell = parents[cell]) {
                path.push_back({static_cast<std::uint32_t>(cell % width_), static_cast<std::uint32_t>(cell / width_)});
            }
            if (path.size() > max_walkpath) return {};
            path.push_back(start);
            std::ranges::reverse(path);
            return path;
        }
        const bool north = !blocked(x, y + 1), south = !blocked(x, y - 1);
        const bool east = !blocked(x + 1, y), west = !blocked(x - 1, y);
        const struct { int dx, dy; bool allowed; unsigned cost; } steps[] = {
            {1, -1, south && east && !blocked(x + 1, y - 1), 14}, {1, 0, east, 10},
            {1, 1, north && east && !blocked(x + 1, y + 1), 14}, {0, 1, north, 10},
            {-1, 1, north && west && !blocked(x - 1, y + 1), 14}, {-1, 0, west, 10},
            {-1, -1, south && west && !blocked(x - 1, y - 1), 14}, {0, -1, south, 10},
        };
        for (const auto& step : steps) {
            if (!step.allowed) continue;
            const auto nx = x + step.dx, ny = y + step.dy;
            const auto neighbor = std::size_t(ny) * width_ + std::size_t(nx);
            const auto cost = costs[current.cell] + step.cost;
            if (cost >= costs[neighbor]) continue;
            costs[neighbor] = cost;
            parents[neighbor] = current.cell;
            closed[neighbor] = false;
            open.push({cost + manhattan(nx, ny), order++, neighbor});
        }
    }
    return {};
}

} // namespace ro
