// clientfix A: skill_reach.hpp, the walk into range before a skill
// (roBrowserLegacy Skill.js onUseSkillToPos, rathena unit.cpp unit_skilluse_pos2).
#include "skills/skill_reach.hpp"

#include <cstdio>
#include <cstdlib>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}
std::vector<ro::GridPoint> line(std::uint32_t x0, std::uint32_t x1, std::uint32_t y) {
    std::vector<ro::GridPoint> path;
    for (auto x = x0; x <= x1; ++x) path.push_back({x, y});
    return path;
}
} // namespace

int main() {
    using skill_reach::distance;
    using skill_reach::in_range;
    using skill_reach::walk_goal;

    // rathena distance(): max(|dx|, |dy|), used to order cells.
    check(distance({10, 10}, {13, 11}) == 3, "chebyshev distance");
    check(distance({13, 11}, {10, 10}) == 3, "distance is symmetric");

    // rathena distance_client (path.cpp:510-521): int(sqrt(dx^2 + dy^2) - 0.1).
    using skill_reach::distance_client;
    check(distance_client({10, 10}, {10, 10}) == 0, "same cell is 0");
    check(distance_client({10, 10}, {11, 10}) == 0, "straight neighbour is 0 (0.9)");
    check(distance_client({10, 10}, {11, 11}) == 1, "diagonal neighbour is 1 (1.31)");
    check(distance_client({10, 10}, {12, 10}) == 1, "two cells straight is 1 (1.9)");
    check(distance_client({10, 10}, {13, 13}) == 4, "three cells diagonal is 4 (4.14)");
    check(distance_client({13, 13}, {10, 10}) == 4, "distance_client is symmetric");
    check(distance_client({10, 10}, {13, 11}) == 3, "(3, 1) is 3 (3.06)");

    // check_distance_client: a player's skill range (battle_check_range).
    check(in_range({10, 10}, {11, 11}, 1), "diagonal neighbour is range 1");
    check(in_range({10, 10}, {12, 10}, 1), "two cells straight is range 1");
    check(!in_range({10, 10}, {12, 11}, 1), "(2, 1) is out of range 1 (2.13)");
    check(in_range({10, 10}, {11, 10}, 0), "range 0: straight neighbour");
    check(!in_range({10, 10}, {11, 11}, 0), "range 0: not the diagonal neighbour");
    check(in_range({10, 10}, {11, 10}, -1), "negative range counts as 0");
    check(!in_range({10, 10}, {13, 13}, 3), "Chebyshev 3 diagonal is out of range 3");
    check(in_range({10, 10}, {14, 10}, 3), "four cells straight is range 3 (3.9)");

    // A trap (range 1) three cells east: walk one cell (two straight is range 1).
    {
        const auto goal = walk_goal(line(10, 13, 10), {13, 10}, 1);
        check(goal && *goal == ro::GridPoint{11, 10}, "range 1 trap three cells away: one step");
    }
    // Already in range: no walk (two cells straight is range 1).
    check(!walk_goal(line(10, 12, 10), {12, 10}, 1), "in range: no walk");
    // Range 9 (SA_VOLCANO class) 15 cells away: stop at the first cell 10 away (9.9).
    {
        const auto goal = walk_goal(line(0, 15, 0), {15, 0}, 9);
        check(goal && *goal == ro::GridPoint{5, 0}, "range 9: first cell within range");
    }
    // Range 0 (WM_LULLABY_DEEPSLEEP, LG_PIETY) on a monster reached diagonally:
    // the diagonal neighbour is not in range, so the walk goes onto its cell.
    {
        const std::vector<ro::GridPoint> path{{10, 10}, {11, 11}, {12, 12}, {13, 13}};
        const auto goal = walk_goal(path, {13, 13}, 0);
        check(goal && *goal == ro::GridPoint{13, 13}, "range 0 diagonal: walk onto the target's cell");
    }
    // Range 0 reached on a straight line: stop on the neighbour.
    {
        const auto goal = walk_goal(line(10, 13, 10), {13, 10}, 0);
        check(goal && *goal == ro::GridPoint{12, 10}, "range 0 straight: the neighbour");
    }
    // Further than 30 steps: the 30th cell, the rest after the next walk.
    {
        const auto goal = walk_goal(line(0, 50, 3), {50, 3}, 1);
        check(goal && *goal == ro::GridPoint{30, 3}, "long walk cut at 30 cells");
    }
    // No path: nothing to walk to.
    check(!walk_goal({}, {5, 5}, 1), "empty path");
    check(!walk_goal({{1, 1}}, {5, 5}, 1), "path of one cell");

    // Cells around a blocked target, nearest to the hero first.
    {
        // Range 1: the 3x3 square plus two cells straight in each direction.
        const auto cells = skill_reach::cells_in_range({20, 20}, 1, {10, 20});
        check(cells.size() == 13, "3x3 and the four straight cells two away for range 1");
        check(distance(cells.front(), {10, 20}) == 8, "nearest to the hero first");
        check(distance(cells.back(), {10, 20}) == 12, "furthest last");
    }
    {
        const auto cells = skill_reach::cells_in_range({20, 20}, 0, {10, 20});
        check(cells.size() == 5, "range 0: the cell and its four straight neighbours");
    }
    {
        const auto cells = skill_reach::cells_in_range({0, 0}, 1, {5, 5});
        check(cells.size() == 6, "cells off the map edge are left out");
    }

    // An attack the server refused as too far: up to where the weapon reaches, not up to the monster.
    {
        using skill_reach::attack_goal;
        const auto open = [](ro::GridPoint) { return false; };
        check(attack_goal(line(0, 9, 5), {9, 5}, 5, open) == ro::GridPoint{4, 5}, "a bow of range 5 stops 5 cells away");
        check(attack_goal(line(0, 9, 5), {9, 5}, 1, open) == ro::GridPoint{8, 5}, "a melee weapon goes to the neighbour");
        std::vector<ro::GridPoint> slope;
        for (std::uint32_t i = 0; i <= 9; ++i) slope.push_back({i, i});
        check(attack_goal(slope, {9, 9}, 5, open) == ro::GridPoint{5, 5}, "a diagonal is longer than its cells");
        check(attack_goal(line(4, 9, 5), {9, 5}, 5, open) == ro::GridPoint{5, 5}, "refused from here: one step at least");
        const auto wall = [](ro::GridPoint cell) { return cell.x == 6; };
        check(attack_goal(line(0, 9, 5), {9, 5}, 5, wall) == ro::GridPoint{6, 5}, "not behind a wall");
        check(attack_goal(line(0, 50, 5), {50, 5}, 5, open) == ro::GridPoint{30, 5}, "a long way in parts");
        check(!attack_goal(line(8, 9, 5), {9, 5}, 1, open), "beside it already");
    }

    if (failures) return 1;
    std::puts("skill_reach_test: ok");
    return 0;
}
