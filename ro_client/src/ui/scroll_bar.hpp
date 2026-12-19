#pragma once

// A list's vertical scroll bar: where the thumb is, what part of the bar a
// point is on, and which first row a drag or a track click leads to. No GL,
// no SDL: the windows draw it and ClientApp (client_scrollbars.cpp) feeds it
// the mouse. Behaviour follows roBrowserLegacy src/UI/Scrollbar.js (GPL-3.0,
// read only, nothing copied):
// - the thumb follows the mouse at the offset where it was grabbed and the
//   list goes to the same share of its length (thumb pointermove: newThumbTop
//   / maxThumbTop * maxScrollTop);
// - a press on the track above or below the thumb moves one page, the shown
//   height, that way (track mousedown: scrollTop -= / += clientHeight), once
//   per press, no repeat while held;
// - the bar is 10 px wide (skin width 10, dialscr bitmaps) and the thumb at
//   least 10 px tall (.thumb min-height: 10px).
// Positions are in rows: `first` is the first shown row of `total`, `shown`
// fit in the view.
namespace ui {

// Hit width of a bar in window pixels: Scrollbar.js skin width 10 (the
// drawn bars here are 2-4 px, too thin to grab).
inline constexpr int scroll_hit_width = 10;

struct ScrollBar {
    int x = 0, y = 0, w = 0, h = 0; // the drawn track, window pixels
    int total = 0, shown = 0, first = 0;
    int min_thumb = 10; // Scrollbar.js .thumb min-height
    // Horizontal hit range [hit_x, hit_x + hit_w); set by make() centred on
    // the track, scroll_hit_width wide. A window may narrow it.
    int hit_x = 0, hit_w = 0;

    enum class Part { none, thumb, above, below };

    // A bar on the track (x, y, w, h) with the hit range centred on it.
    [[nodiscard]] static ScrollBar make(int x, int y, int w, int h, int total, int shown, int first, int min_thumb);

    // More rows than fit: the bar is drawn and takes the mouse.
    [[nodiscard]] bool active() const { return total > shown && shown > 0 && h > 0; }
    [[nodiscard]] int max_first() const;
    [[nodiscard]] int thumb_h() const;
    // Thumb top relative to the track top.
    [[nodiscard]] int thumb_top() const;
    // What a window pixel is on.
    [[nodiscard]] Part part_at(int px, int py) const;
    // The first row for the mouse at window y `py` while the thumb is held
    // `grab` pixels below its top.
    [[nodiscard]] int first_for_drag(int py, int grab) const;
    // The first row after a press on the track above or below the thumb.
    [[nodiscard]] int first_for_page(Part part) const;
};

} // namespace ui
