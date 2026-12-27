#include "game_api/grid_query.hpp"

#include <algorithm>
#include <cstdlib>
#include <queue>
#include <unordered_map>

namespace client::game_api {

namespace {

bool inside(const ro::GatMap& map, std::int64_t x, std::int64_t y) {
    return x >= 0 && y >= 0 && x < std::int64_t(map.width()) && y < std::int64_t(map.height());
}

std::uint64_t distance(ro::GridPoint a, ro::GridPoint b) {
    const std::uint64_t dx = std::max(a.x, b.x) - std::min(a.x, b.x), dy = std::max(a.y, b.y) - std::min(a.y, b.y);
    return 10 * std::max(dx, dy) + 4 * std::min(dx, dy);
}

bool holds(const GridBlock& block, ro::GridPoint cell) {
    return std::abs(int(cell.x) - int(block.at.x)) <= block.radius && std::abs(int(cell.y) - int(block.at.y)) <= block.radius;
}

} // namespace

GridPath find_path(const ro::GatMap& map, ro::GridPoint from, ro::GridPoint to, std::size_t max_nodes,
                   const std::vector<GridBlock>& avoid) {
    GridPath out;
    if (!inside(map, from.x, from.y) || !inside(map, to.x, to.y)) return out;
    std::vector<GridBlock> blocks;
    for (const auto& block : avoid) {
        if (!holds(block, from) && !holds(block, to)) blocks.push_back(block);
    }
    const auto open_cell = [&](std::int64_t x, std::int64_t y) {
        if (!inside(map, x, y)) return false;
        const ro::GridPoint cell{std::uint32_t(x), std::uint32_t(y)};
        return map.tile(cell).walkable() &&
               std::none_of(blocks.begin(), blocks.end(), [&](const GridBlock& block) { return holds(block, cell); });
    };
    if (!map.tile(from).walkable() || !open_cell(to.x, to.y)) return out;

    // Kept by cell, not by map: a query opens thousands of cells, a map has a hundred thousand or more.
    struct Node {
        std::uint64_t cost = 0;
        std::uint32_t parent = 0;
        bool closed = false;
    };
    struct Candidate {
        std::uint64_t score;
        std::uint32_t cell;
        bool operator<(const Candidate& other) const { return score > other.score; }
    };
    const auto index = [&](ro::GridPoint cell) { return cell.y * map.width() + cell.x; };
    std::unordered_map<std::uint32_t, Node> nodes;
    std::priority_queue<Candidate> open;
    nodes[index(from)] = {0, index(from), false};
    open.push({distance(from, to), index(from)});
    std::size_t opened = 0;
    while (!open.empty()) {
        const auto cell = open.top().cell;
        open.pop();
        auto& node = nodes[cell];
        if (node.closed) continue;
        node.closed = true;
        const auto cost = node.cost;
        const ro::GridPoint at{cell % map.width(), cell / map.width()};
        if (at == to) {
            out.reachable = true;
            out.cost = cost;
            for (auto i = cell;; i = nodes[i].parent) {
                out.cells.push_back({i % map.width(), i / map.width()});
                if (i == nodes[i].parent) break;
            }
            std::ranges::reverse(out.cells);
            return out;
        }
        if (++opened >= max_nodes) {
            out.budget_exceeded = true;
            return out;
        }
        for (int dy = -1; dy <= 1; ++dy) {
            for (int dx = -1; dx <= 1; ++dx) {
                if (!dx && !dy) continue;
                const auto x = std::int64_t(at.x) + dx, y = std::int64_t(at.y) + dy;
                if (!open_cell(x, y)) continue;
                if (dx && dy && (!open_cell(at.x, y) || !open_cell(x, at.y))) continue;
                const ro::GridPoint next{std::uint32_t(x), std::uint32_t(y)};
                const auto next_cost = cost + (dx && dy ? 14 : 10);
                const auto [it, fresh] = nodes.try_emplace(index(next));
                if (!fresh && it->second.cost <= next_cost) continue;
                it->second = {next_cost, cell, false};
                open.push({next_cost + distance(next, to), index(next)});
            }
        }
    }
    return out;
}

bool line_clear(const ro::GatMap& map, ro::GridPoint from, ro::GridPoint to) {
    if (!inside(map, from.x, from.y) || !inside(map, to.x, to.y)) return false;
    // Always from the western end, whoever shoots, and rounding down: a line and its reverse cross the same cells.
    const auto west = to.x < from.x ? to : from, east = to.x < from.x ? from : to;
    const int dx = int(east.x) - int(west.x), dy = int(east.y) - int(west.y), steps = std::max(dx, std::abs(dy));
    for (int i = 1; i < steps; ++i) {
        const int down = i * dy;
        const ro::GridPoint cell{west.x + std::uint32_t(i * dx / steps),
                                 std::uint32_t(int(west.y) + (down >= 0 ? down / steps : -((-down + steps - 1) / steps)))};
        const auto& tile = map.tile(cell);
        // Type 5 can be shot over but not walked on (rathena map_gat2cell).
        if (!tile.walkable() && (tile.terrain & 0x7fffffffU) != 5) return false;
    }
    return true;
}

} // namespace client::game_api
