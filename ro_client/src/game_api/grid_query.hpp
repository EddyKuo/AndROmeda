// game_api: query.path and query.los over a map's cells (266 §16). Pure logic.
#pragma once

#include "ro/gat.hpp"

#include <cstdint>
#include <optional>
#include <vector>

namespace client::game_api {

struct GridBlock { // a square of cells a path must not enter
    ro::GridPoint at{};
    int radius = 0;
};

struct GridPath {
    bool reachable = false;
    bool budget_exceeded = false; // max_nodes cells were opened without an answer
    std::vector<ro::GridPoint> cells; // both ends included
    std::uint64_t cost = 0;           // 10 a straight step, 14 a diagonal one
};

// The steps of GatMap::find_path (PathRules::octile: no cut corners), with a limit on the cells opened and
// with places to stay out of. A block that holds the start or the goal does not count: one has to be able to
// leave it, and a goal inside it was asked for.
[[nodiscard]] GridPath find_path(const ro::GatMap& map, ro::GridPoint from, ro::GridPoint to, std::size_t max_nodes,
                                 const std::vector<GridBlock>& avoid = {});

// Whether nothing stops a shot from one cell to the other, by the cells the server looks at (rathena
// src/map/path.cpp path_search_long; written anew here). Walls stop it, water and gaps do not. The two ends
// are not looked at. False when a cell is outside the map.
[[nodiscard]] bool line_clear(const ro::GatMap& map, ro::GridPoint from, ro::GridPoint to);

} // namespace client::game_api
