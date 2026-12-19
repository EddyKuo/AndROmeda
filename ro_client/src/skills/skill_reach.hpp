#pragma once

// clientfix A: where to walk before a skill out of range.
//
// rathena drops a skill request whose target is out of range when the
// character stands still (unit_skilluse_pos2, unit_skilluse_id2 in
// rathena/src/map/unit.cpp: battle_check_range -> return 0, no answer).
// roBrowserLegacy src/Engine/MapEngine/Skill.js onUseSkillToPos (and
// onUseSkill) searches a path that stops once the target is in range
// (PathFinding.search with the skill's range), sends CZ_REQUEST_MOVE to the
// path's last cell, keeps the skill packet in Session.moveAction and sends it
// when the walk ends (src/Engine/MapEngine.js onWalkEnd, 50 ms later).
//
// Range is counted as rathena counts it for a player: battle_check_range
// (rathena/src/map/battle.cpp, CIRCULAR_AREA off in src/config/core.hpp)
// checks a BL_PC with check_distance_client, i.e. distance_client
// (rathena/src/map/path.cpp:485-521): the straight-line distance minus 0.1,
// cut to an integer, against the range with negatives counted as 0. A straight
// line is one cell longer than the square distance; a diagonal is shorter.

#include "ro/gat.hpp"

#include <algorithm>
#include <cmath>
#include <cstdlib>
#include <optional>
#include <vector>

namespace skill_reach {

// Cells walked per request at most: rathena MAX_WALKPATH is 32 (path.hpp);
// the client's other walks cut at 30 too (Online::pick_up, the chase).
inline constexpr std::size_t max_steps = 30;

// The square distance, max(|dx|, |dy|) (rathena path.cpp distance()); used
// to order cells by how far the hero walks.
[[nodiscard]] inline int distance(ro::GridPoint a, ro::GridPoint b) {
    return std::max(std::abs(int(a.x) - int(b.x)), std::abs(int(a.y) - int(b.y)));
}

// rathena path.cpp distance_client (510-521): sqrt(dx*dx + dy*dy) - 0.1,
// not below 0, cut to an integer.
[[nodiscard]] inline int distance_client(ro::GridPoint a, ro::GridPoint b) {
    const double dx = double(a.x) - double(b.x), dy = double(a.y) - double(b.y);
    const double d = std::sqrt(dx * dx + dy * dy) - 0.1;
    return d < 0 ? 0 : int(d);
}

// rathena check_distance_client (path.cpp:485-490), as battle_check_range
// uses it for a player's skill: a negative range counts as 0. ZC_SKILLINFO_LIST
// sends skill_get_range2 (weapon range for melee skills); a range of 0
// (WM_LULLABY_DEEPSLEEP, LG_PIETY) reaches only the four cells next to the
// target, not the diagonal ones.
[[nodiscard]] inline bool in_range(ro::GridPoint from, ro::GridPoint target, int range) {
    return distance_client(from, target) <= std::max(0, range);
}

// The cell to walk to on path (from the hero, both ends included): the first
// one within range of target, or the last one max_steps away when the
// target is further. nullopt when the path is empty or the hero is already
// in range (path[0]).
[[nodiscard]] inline std::optional<ro::GridPoint> walk_goal(const std::vector<ro::GridPoint>& path,
                                                            ro::GridPoint target, int range) {
    if (path.size() < 2 || in_range(path.front(), target, range)) return std::nullopt;
    const auto last = std::min(path.size() - 1, max_steps);
    for (std::size_t i = 1; i <= last; ++i) {
        if (in_range(path[i], target, range)) return path[i];
    }
    return path[last];
}

// Cells around target within range, nearest to from first: where to look
// for a path when the target cell itself cannot be walked to (a wall, a
// cliff edge). Inference: roBrowserLegacy's PathFinding.search with a range
// ends next to such a cell the same way.
[[nodiscard]] inline std::vector<ro::GridPoint> cells_in_range(ro::GridPoint target, int range, ro::GridPoint from) {
    std::vector<ro::GridPoint> cells;
    // distance_client reaches one cell further on a straight line.
    const int r = std::max(0, range) + 1;
    for (int dy = -r; dy <= r; ++dy) {
        for (int dx = -r; dx <= r; ++dx) {
            const int x = int(target.x) + dx, y = int(target.y) + dy;
            if (x < 0 || y < 0) continue;
            const ro::GridPoint cell{std::uint32_t(x), std::uint32_t(y)};
            if (in_range(cell, target, range)) cells.push_back(cell);
        }
    }
    std::ranges::stable_sort(cells, [&](ro::GridPoint a, ro::GridPoint b) { return distance(a, from) < distance(b, from); });
    return cells;
}

} // namespace skill_reach
