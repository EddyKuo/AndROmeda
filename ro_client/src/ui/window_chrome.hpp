#pragma once

// window-chrome (docs/3-features/33-ui/331-window-chrome.md): what every window
// gets on top of its own drawing.
//  - A close box (X) at the top-right corner of ClientApp's own windows
//    (ui::Panel windows of GameWindows draw their own close box). A click on
//    it closes the window the way Esc or its own cancel button does, so a
//    window the server waits on still sends its answer.
//  - A neon outline: a band of colour round the window whose hues turn
//    round it over time, a bright core and a soft glow outside it, drawn
//    with added light. This client's own look (no reference client has it).
//
// No GL here: the geometry is tested in ro_client/tests/window_chrome_test.cpp.

#include <array>
#include <vector>

namespace window_chrome {

// The close box: 16 x 16 logical pixels, 4 from the top and right edges
// (inside the 24-pixel title bar, ui::title_h).
inline constexpr float close_size = 16, close_margin = 4;
[[nodiscard]] std::array<float, 4> close_box(float x, float y, float w); // x, y, w, h
[[nodiscard]] bool on_close_box(float x, float y, float w, float px, float py);

struct Vertex {
    float x = 0, y = 0;
    std::array<float, 4> rgba{};
};

// Seconds for the colours to go once round the window.
inline constexpr double turn_seconds = 4;
// Core band: from 1 px inside the window's edge to 3 px outside; glow: 10 px
// further out.
inline constexpr float core_in = 1, core_out = 3, glow = 10;
// round-corners: how far the window's corners are cut (ui::corner_cut, kept
// here too so this file needs no ui headers).
inline constexpr float corner_cut = 2;

// Hue 0..1 to RGB (full saturation and value).
[[nodiscard]] std::array<float, 3> hue_rgb(float hue);
// Where a point on the outline is, 0..1 clockwise from the top-left corner.
[[nodiscard]] float perimeter_share(float x, float y, float w, float h, float px, float py);
// Triangles (three vertices each) for the outline of the window (x, y, w, h)
// at `seconds`. Two parts: the line itself (opaque, drawn blended normally
// so it shows on a bright background too) and the glow round it (alpha
// falling to 0 at its outer edge, drawn with added light).
enum class Part { line, glow };
[[nodiscard]] std::vector<Vertex> neon_outline(float x, float y, float w, float h, double seconds, Part part);

} // namespace window_chrome
