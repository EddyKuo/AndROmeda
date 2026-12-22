#pragma once

// window-chrome (docs/3-features/33-ui/331-window-chrome.md): what every window
// gets on top of its own drawing.
//  - A close box (X) at the top-right corner of ClientApp's own windows
//    (ui::Panel windows of GameWindows draw their own close box). A click on
//    it closes the window the way Esc or its own cancel button does, so a
//    window the server waits on still sends its answer.
//  - A neon outline: a band of colour round the window, a bright core and
//    a soft glow outside it, drawn with added light. Several styles (Style)
//    and an on/off switch in the settings window. This client's own look
//    (no reference client has it).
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

// glow-styles (docs/3-features/33-ui/331-window-chrome.md §glow styles): how
// the outline is coloured. rainbow is the original look (hues turning round
// the window); cycle shows each of the others in turn, cycle_seconds each,
// crossfading for cycle_fade_seconds.
enum class Style { rainbow, breathe, comet, dual, flicker, aurora, fire, cycle };
inline constexpr int style_count = 8;
inline constexpr double cycle_seconds = 12, cycle_fade_seconds = 1.5;
// The settings window's name for a style (UTF-8); an out-of-range value is rainbow.
[[nodiscard]] const char* style_name(int style);
[[nodiscard]] Style style_from(int style);
// The colour (0..1 each) of the outline at `share` (perimeter_share) at `seconds`.
[[nodiscard]] std::array<float, 3> style_rgb(Style style, float share, double seconds);

[[nodiscard]] std::vector<Vertex> neon_outline(float x, float y, float w, float h, double seconds, Part part,
                                               Style style = Style::rainbow);

// The settings window switch (Client.windowGlow / Client.windowGlowStyle):
// whether the outline is drawn and in which style. Read by every place that
// draws it (client_chrome.cpp, the login screen).
void set_glow(bool on, int style);
[[nodiscard]] bool glow_on();
[[nodiscard]] Style glow_style();

} // namespace window_chrome
