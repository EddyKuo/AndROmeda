#pragma once

// sit-turn: turning the hero towards a clicked cell without walking, as the
// original client does while sitting or with Shift held
// (roBrowserLegacy src/Engine/MapEngine.js onRequestWalk; behaviour only,
// written here from its description, GPL code not copied).

#include <cstdint>

namespace look_to {

// Sprite directions: 0 south, 1 south-west ... clockwise (the client's
// Character::direction, ro::protocol::sprite_direction). Head directions as
// rathena keeps them (map_session_data::head_dir): 0 straight, 1 and 2 the
// head turned one step to either side of the body.
struct Facing {
    unsigned direction = 0;
    unsigned head = 0;
    bool operator==(const Facing&) const = default;
};

// The direction from one cell to another (roBrowserLegacy Entity.js lookTo,
// the same table as world.cpp direction_of). The same cell gives 0 (south),
// as lookTo's x == 0, y == 0 case does.
[[nodiscard]] constexpr unsigned direction_to(int dx, int dy) {
    if (dx >= 1) return dy >= 1 ? 5 : dy == 0 ? 6 : 7;
    if (dx == 0) return dy >= 1 ? 4 : 0;
    return dy >= 1 ? 3 : dy == 0 ? 2 : 1;
}

// roBrowserLegacy Entity.js lookTo: a target one to three steps away turns
// the head first (head 2 with the body one step past the target, head 1 one
// step short of it); a second turn to the same side while the head is
// already turned that way turns the body and straightens the head. Facing
// the way the body already faces straightens the head. Turning right round
// (four steps) keeps a turned head turned.
[[nodiscard]] constexpr Facing turn(Facing now, unsigned target) {
    target %= 8;
    if (now.direction % 8 == target) return {target, 0};
    const int step = int((now.direction + 8 - target) % 8) - 4; // -3 .. 3
    switch (step) {
    case -3:
        if (now.head == 2) return {target, 0};
        [[fallthrough]];
    case -2:
    case -1:
        return {(target + 9) % 8, 2};
    case 3:
        if (now.head == 1) return {target, 0};
        [[fallthrough]];
    case 2:
    case 1:
        return {(target + 7) % 8, 1};
    default: // 0: right round
        if (now.head == 2) return {(target + 9) % 8, 2};
        if (now.head == 1) return {(target + 7) % 8, 1};
        return {target, 0};
    }
}

// The facing after a click on cell (to_x, to_y) from (from_x, from_y).
[[nodiscard]] constexpr Facing toward(Facing now, int from_x, int from_y, int to_x, int to_y) {
    return turn(now, direction_to(to_x - from_x, to_y - from_y));
}

// The ground click while sitting or with Shift held turns instead of walking
// (MapEngine.js onRequestWalk: Session.Entity.action === SIT || KEYS.SHIFT),
// and starts no 500 ms walk repeat.
[[nodiscard]] constexpr bool click_turns(bool sitting, bool shift) { return sitting || shift; }

} // namespace look_to
