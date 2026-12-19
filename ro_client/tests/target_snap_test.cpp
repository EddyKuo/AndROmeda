// target-snap (world/target_snap.hpp): which unit a click or a skill aim
// takes, the steady click box and the /snap, /itemsnap commands.
#include "world/target_snap.hpp"

#include <cstdio>
#include <string>
#include <vector>

namespace {
int failures = 0;
void check(bool ok, const char* what) {
    if (!ok) {
        std::fprintf(stderr, "FAIL: %s\n", what);
        ++failures;
    }
}

using namespace target_snap;

Box monster(std::uint32_t id, float l, float t, float r, float b, float depth = -10, int cx = 0, int cy = 0) {
    Box box{id, l, t, r, b, depth};
    box.cell_x = cx, box.cell_y = cy;
    return box;
}

std::uint32_t picked(const std::vector<Box>& boxes, float x, float y, const Options& o,
                     std::optional<Cell> cell = std::nullopt) {
    const auto c = choose(boxes, x, y, cell, o);
    return c ? boxes[c->index].id : 0;
}

} // namespace

int main() {
    const Options enemy{Aim::enemy, true, true};
    const Options support{Aim::support, true, true};
    const Options plain{Aim::none, true, true};

    // Under the mouse: the front-most box wins (larger depth), no magnet flag.
    {
        std::vector<Box> boxes{monster(1, 0, 0, 100, 100, -20), monster(2, 50, 50, 150, 150, -5)};
        check(picked(boxes, 75, 75, enemy) == 2, "overlap: the nearer unit");
        const auto c = choose(boxes, 75, 75, std::nullopt, enemy);
        check(c && !c->snapped, "under the mouse is not a snap");
        check(picked(boxes, 10, 10, enemy) == 1, "only one under the mouse");
    }
    // Magnet: beside a box, within 40 px; the nearest one.
    {
        std::vector<Box> boxes{monster(1, 100, 100, 130, 160), monster(2, 300, 100, 330, 160)};
        check(picked(boxes, 160, 130, enemy) == 1, "30 px right of the box: snapped");
        const auto c = choose(boxes, 160, 130, std::nullopt, enemy);
        check(c && c->snapped, "magnet choice is marked snapped");
        check(picked(boxes, 180, 130, enemy) == 0, "50 px away: nothing");
        check(picked(boxes, 260, 130, enemy) == 2, "nearer the second box");
        check(picked(boxes, 600, 600, enemy) == 0, "an empty spot far away: nothing");
        // The ground cell rule: the unit stands next to the cell under the mouse.
        boxes[0].cell_x = 50, boxes[0].cell_y = 60;
        check(picked(boxes, 180, 400, enemy, Cell{51, 61}) == 1, "unit one cell from the mouse cell");
        check(picked(boxes, 180, 400, enemy, Cell{52, 60}) == 0, "two cells away: nothing");
    }
    // /snap off: no magnet, but the unit under the mouse still counts.
    {
        std::vector<Box> boxes{monster(1, 100, 100, 130, 160)};
        const Options off{Aim::enemy, false, true};
        check(picked(boxes, 150, 130, off) == 0, "snap off: no magnet");
        check(picked(boxes, 120, 130, off) == 1, "snap off: direct hit still works");
        const Options plain_off{Aim::none, false, true};
        check(picked(boxes, 150, 130, plain_off) == 0, "snap off: plain click walks");
        check(picked(boxes, 150, 130, plain) == 1, "snap on: plain click near a monster attacks it");
    }
    // Items and NPCs: never while aiming; items snap on plain clicks with /itemsnap.
    {
        Box item = monster(7, 100, 100, 124, 124);
        item.item = true;
        Box npc = monster(8, 300, 100, 330, 160);
        npc.npc = true;
        std::vector<Box> boxes{item, npc};
        check(picked(boxes, 110, 110, enemy) == 0, "aiming: an item under the mouse is no target");
        check(picked(boxes, 140, 110, enemy) == 0, "aiming: no item by magnet");
        check(picked(boxes, 140, 110, plain) == 7, "itemsnap: a click beside the item picks it up");
        check(picked(boxes, 140, 110, Options{Aim::none, true, false}) == 0, "itemsnap off: no item magnet");
        check(picked(boxes, 310, 110, plain) == 8, "an NPC under the mouse talks");
        check(picked(boxes, 340, 110, plain) == 0, "no NPC by magnet");
    }
    // Players: enemy skills snap to them only when a plain click would attack
    // them (Shift / PvP), never to the hero; support skills snap to players only.
    {
        Box other = monster(3, 100, 100, 130, 160);
        other.player = true;
        Box hero = monster(4, 300, 100, 330, 160);
        hero.player = hero.self = true;
        Box mob = monster(5, 500, 100, 530, 160);
        std::vector<Box> boxes{other, hero, mob};
        check(picked(boxes, 150, 130, enemy) == 0, "enemy skill: no snap to a town player");
        check(picked(boxes, 120, 130, enemy) == 3, "enemy skill: a player under the mouse still counts");
        check(picked(boxes, 350, 130, enemy) == 0, "enemy skill: no snap to the hero");
        check(picked(boxes, 550, 130, enemy) == 5, "enemy skill: snap to the monster");
        check(picked(boxes, 150, 130, support) == 3, "support skill: snap to a player");
        check(picked(boxes, 350, 130, support) == 4, "support skill: snap to the hero");
        check(picked(boxes, 550, 130, support) == 0, "support skill: no snap to a monster");
        check(picked(boxes, 120, 130, plain) == 0, "plain click: a town player is not attacked");
        boxes[0].attackable = true;
        check(picked(boxes, 150, 130, enemy) == 3, "enemy skill: snap to an attackable (PvP) player");
        check(picked(boxes, 150, 130, plain) == 0, "plain click: no player magnet");
        check(picked(boxes, 120, 130, plain) == 3, "plain click: a PvP player under the mouse");
    }
    // Ties: the same distance goes to the nearer unit.
    {
        std::vector<Box> boxes{monster(1, 100, 100, 130, 160, -30), monster(2, 170, 100, 200, 160, -10)};
        check(picked(boxes, 150, 130, enemy) == 2, "equal distance: the nearer unit");
    }
    // distance, centre, widen.
    {
        const Box b = monster(1, 10, 10, 20, 20);
        check(distance(b, 15, 15) == 0, "inside: 0");
        check(distance(b, 23, 14) == 3, "right of the box");
        check(distance(b, 23, 24) == 5, "corner: 3-4-5");
        const auto c = centre(b);
        check(c[0] == 15 && c[1] == 15, "centre");
        const Box w = widen(b);
        check(w.left == 3 && w.right == 27 && w.top == 3 && w.bottom == 27, "a small box grows to 24 px");
        const Box big = widen(monster(1, 0, 0, 100, 50));
        check(big.left == 0 && big.right == 100 && big.top == 0 && big.bottom == 50, "a large box is kept");
    }
    // IdleFrames: the box stays on the standing frame while the unit walks,
    // and is made again when its look or facing changes.
    {
        IdleFrames frames;
        int made = 0;
        const Frame stand{20, 80, 40, 90};
        const auto make = [&] {
            ++made;
            return stand;
        };
        int look = 0;
        check(frames.get(9, &look, 2, make) == stand, "first: the standing frame");
        for (int i = 0; i < 10; ++i) frames.get(9, &look, 2, [&] { return Frame{1, 1, 1, 1}; }); // walking frames
        check(frames.get(9, &look, 2, make) == stand && made == 1, "kept while walking");
        frames.get(9, &look, 3, make);
        check(made == 2, "a new facing draws it again");
        int other_look = 0;
        frames.get(9, &other_look, 3, make);
        check(made == 3, "a new look draws it again");
        frames.sweep();
        check(frames.size() == 1, "seen this frame: kept");
        frames.sweep();
        check(frames.size() == 0, "not seen: dropped");
    }
    // /snap, /itemsnap: msgstringtable 271/272 and 276/277 from the value before the toggle.
    {
        bool snap = true, item = true;
        std::vector<std::string> messages(300);
        messages[271] = "snap on";
        messages[272] = "snap off";
        messages[276] = "item on";
        messages[277] = "item off";
        auto r = command("/snap", snap, item, &messages);
        check(r && *r == "snap off" && !snap && item, "/snap turns it off");
        r = command("/snap", snap, item, &messages);
        check(r && *r == "snap on" && snap, "/snap turns it on");
        r = command("/itemsnap", snap, item, &messages);
        check(r && *r == "item off" && !item && snap, "/itemsnap turns it off");
        r = command("/itemsnap", snap, item, nullptr);
        check(r && *r == "/itemsnap:撿拾道具時自動鎖定游標功能開啟" && item, "no table: the twRO text");
        check(!command("/snapx", snap, item, &messages) && !command("/fog", snap, item, &messages), "other lines");
    }
    if (failures) return 1;
    std::printf("target_snap_test: all passed\n");
    return 0;
}
