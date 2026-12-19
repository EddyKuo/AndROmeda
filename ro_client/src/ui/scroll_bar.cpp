#include "ui/scroll_bar.hpp"

#include <algorithm>
#include <cmath>

namespace ui {

ScrollBar ScrollBar::make(int x, int y, int w, int h, int total, int shown, int first, int min_thumb) {
    ScrollBar bar;
    bar.x = x, bar.y = y, bar.w = w, bar.h = h;
    bar.total = total, bar.shown = shown, bar.first = first, bar.min_thumb = min_thumb;
    bar.hit_w = std::max(w, scroll_hit_width);
    bar.hit_x = x + w / 2 - bar.hit_w / 2;
    return bar;
}

int ScrollBar::max_first() const { return std::max(0, total - shown); }

int ScrollBar::thumb_h() const {
    if (!active()) return h;
    // Thumb height is the shown share of the track (Scrollbar.js updateThumb:
    // trackHeight * clientHeight / scrollHeight, at least min-height).
    return std::clamp(h * shown / total, std::min(min_thumb, h), h);
}

int ScrollBar::thumb_top() const {
    if (!active()) return 0;
    const int room = h - thumb_h();
    const int at = std::clamp(first, 0, max_first());
    // Rounded both ways (here and in first_for_drag) so a held thumb that has
    // not moved maps back to the same row.
    return int(std::lround(double(room) * at / max_first()));
}

ScrollBar::Part ScrollBar::part_at(int px, int py) const {
    if (!active() || px < hit_x || px >= hit_x + hit_w || py < y || py >= y + h) return Part::none;
    const int top = y + thumb_top();
    if (py < top) return Part::above;
    if (py >= top + thumb_h()) return Part::below;
    return Part::thumb;
}

int ScrollBar::first_for_drag(int py, int grab) const {
    if (!active()) return first;
    const int room = h - thumb_h();
    if (room <= 0) return first;
    const int top = std::clamp(py - y - grab, 0, room);
    return std::clamp(int(std::lround(double(top) * max_first() / room)), 0, max_first());
}

int ScrollBar::first_for_page(Part part) const {
    if (!active()) return first;
    if (part == Part::above) return std::clamp(first - shown, 0, max_first());
    if (part == Part::below) return std::clamp(first + shown, 0, max_first());
    return first;
}

} // namespace ui
