#pragma once

// The hero's status icons (skill-flow, docs/3-features/32-skills/321-skill-flow.md
// §1). roBrowserLegacy src/UI/Components/StatusIcons/:
//  - StatusIcons.css: the component at top 166px, right 20px; each icon a
//    32x32 canvas; the description at right 33px of the icon, on hover only.
//  - StatusIcons.js addElement: icon n at top (n % max) * 36 and right
//    (n / max) * 45, max = (Renderer.height - 166) / 36, in the order the
//    statuses came in (resetElementsPosition closes the gap when one ends).
//  - renderStatus: a pie over the icon, clockwise from 12 o'clock, white
//    (0.65) for the part of the time gone, orange in the last minute;
//    9999 ms means no end (update: "9999 means Infinity").
// All positions are logical pixels (the 1280x800 layout units of
// docs/9-archive/94-client-features/dpi-scale.md §1.2).

#include "ro/texture.hpp"

#include <algorithm>
#include <cstddef>
#include <limits>
#include <string>

namespace status_icons {

inline constexpr float top = 166, right = 20; // StatusIcons.css :host
inline constexpr unsigned icon_size = 32;      // .state canvas
inline constexpr float row_step = 36, column_step = 45;
inline constexpr float description_gap = 33; // .description right: 33px
// roBrowserLegacy's 166 px sits just under its minimap (MiniMapV2.css top
// 16px, a 128 px map and the info row: 推論 about 16 px, so it ends near
// 160). Our minimap is larger (minimap.hpp side 160, drawn at y 8 with an
// 18 px label), so the column starts the same 6 px under its bottom edge.
inline constexpr float below_minimap = 6;
[[nodiscard]] inline float column_top(bool minimap_shown, float minimap_bottom) {
    return minimap_shown ? std::max(top, minimap_bottom + below_minimap) : top;
}
inline constexpr double no_end = std::numeric_limits<double>::infinity();

struct Slot {
    float x = 0, y = 0; // top-left of the 32x32 icon
};
// Icon n of the list on a screen of screen_w x screen_h logical pixels,
// the column starting at top_y (StatusIcons.css top: 166px).
[[nodiscard]] Slot slot(std::size_t index, float screen_w, float screen_h, float top_y = top);

// StatusIcons.update: the end of a status sent with life ms at now (9999
// is no end).
[[nodiscard]] double end_of(double now_ms, double life_ms);

// renderStatus: the pie's colour and the part of the circle it covers.
struct Pie {
    ro::Rgba color{255, 255, 255, 166};
    double fraction = 0; // 0..1 of the full turn
};
[[nodiscard]] Pie pie(double start_ms, double end_ms, double now_ms);

// The 32x32 icon: picture at (0, 0) (pictures over 32 px scaled down and
// centred, addResizedStatusIcon), then the pie on top.
[[nodiscard]] ro::TextureImage compose(const ro::TextureImage& picture, const Pie& pie);

// renderStatus time text: "<m> <minute> <s> <second>", minutes left out
// when 0; empty when the status has no end or is over.
[[nodiscard]] std::string time_left(double end_ms, double now_ms, const std::string& minute,
                                    const std::string& second);

} // namespace status_icons
