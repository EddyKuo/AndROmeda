// scrollbar-drag (ui/scroll_bar.hpp): thumb size and place, what a point is
// on, the first row for a drag and for a track press (one page,
// roBrowserLegacy src/UI/Scrollbar.js track mousedown).

#include "ui/scroll_bar.hpp"

#include <cstdio>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        ++failures;
        std::fprintf(stderr, "FAIL: %s\n", what);
    }
}

using ui::ScrollBar;
using Part = ScrollBar::Part;

} // namespace

int main() {
    // The bag: 6 rows of 34 px shown, track 204 px at y 50, 2 px line at x 286.
    auto bag = ScrollBar::make(286, 50, 2, 204, 18, 6, 0, 12);
    check(bag.active(), "18 rows in 6 scroll");
    check(bag.max_first() == 12, "last first row is total - shown");
    check(bag.thumb_h() == 68, "thumb is the shown share of the track (204 * 6 / 18)");
    check(bag.thumb_top() == 0, "first row 0: thumb at the top");
    check(bag.hit_w == ui::scroll_hit_width && bag.hit_x == 282, "10 px hit range centred on the 2 px line");
    bag.first = 12;
    check(bag.thumb_top() == 204 - 68, "last page: thumb at the bottom");
    bag.first = 6;
    check(bag.thumb_top() == 68, "half way: (204 - 68) * 6 / 12");

    // What a point is on.
    check(bag.part_at(287, 50 + 68 + 10) == Part::thumb, "on the thumb");
    check(bag.part_at(282, 60) == Part::above, "left edge of the hit range, above the thumb");
    check(bag.part_at(291, 60) == Part::above, "right edge of the hit range");
    check(bag.part_at(281, 60) == Part::none, "left of the hit range");
    check(bag.part_at(292, 60) == Part::none, "right of the hit range");
    check(bag.part_at(287, 50 + 68 + 68) == Part::below, "under the thumb");
    check(bag.part_at(287, 49) == Part::none && bag.part_at(287, 254) == Part::none, "above and below the track");

    // Drag: the thumb stays under the mouse at the grab offset.
    const int grab = 20, start = 50 + bag.thumb_top() + grab;
    check(bag.first_for_drag(start, grab) == 6, "not moved: same row");
    check(bag.first_for_drag(start - 1000, grab) == 0, "far above: first row");
    check(bag.first_for_drag(start + 1000, grab) == 12, "far below: last page");
    for (int first = 0; first <= bag.max_first(); ++first) {
        bag.first = first;
        const int y = 50 + bag.thumb_top() + 5;
        check(bag.first_for_drag(y, 5) == first, "every row maps back from its own thumb place");
    }
    bag.first = 0;
    const int moved = bag.first_for_drag(50 + 34 + grab, grab); // thumb top moved 34 px of 136
    check(moved == 3, "a quarter of the room is a quarter of the rows");
    bag.first = moved;
    check(bag.thumb_top() == 34, "and the thumb is drawn where the mouse left it");

    // Track press: one page that way, clamped (Scrollbar.js: scrollTop -/+ clientHeight).
    bag.first = 6;
    check(bag.first_for_page(Part::below) == 12, "page down");
    check(bag.first_for_page(Part::above) == 0, "page up");
    bag.first = 2;
    check(bag.first_for_page(Part::above) == 0, "page up stops at the top");
    bag.first = 10;
    check(bag.first_for_page(Part::below) == 12, "page down stops at the last page");
    check(bag.first_for_page(Part::thumb) == 10, "the thumb is no page");

    // Short lists and the minimum thumb.
    const auto one_page = ScrollBar::make(0, 0, 4, 252, 9, 9, 0, 16);
    check(!one_page.active() && one_page.part_at(1, 10) == Part::none, "one page: no bar, no hits");
    const auto empty = ScrollBar{};
    check(!empty.active() && empty.first_for_drag(100, 0) == 0, "an empty bar does nothing");
    const auto long_list = ScrollBar::make(288, 28, 4, 252, 400, 9, 0, 16);
    check(long_list.thumb_h() == 16, "400 skills: the thumb keeps its minimum");
    check(long_list.first_for_drag(28 + 236, 0) == 391, "bottom of the room is the last page");
    auto narrow = ScrollBar::make(288, 28, 4, 252, 40, 9, 0, 16);
    check(narrow.hit_x == 285 && narrow.hit_w == 10, "4 px bar: hit range 285..294");
    narrow.hit_x = 290, narrow.hit_w = 9; // the skill tree narrows it past the grid
    check(narrow.part_at(289, 30) == Part::none && narrow.part_at(290, 30) == Part::thumb, "a narrowed hit range");

    if (failures) return 1;
    std::puts("scroll_bar_test: all passed");
    return 0;
}
