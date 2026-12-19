#pragma once

#include <optional>
#include <string>
#include <string_view>

union SDL_Event;
struct SDL_Window;

// Interface scale for high-DPI screens (docs/9-archive/94-client-features/dpi-scale.md).
//
// SDL 3 on Windows makes the process per-monitor DPI aware (v2) and gives
// window sizes and mouse positions in physical pixels; the display's content
// scale (150% in Windows display settings -> 1.5) says how much larger the
// content should be drawn (SDL docs/README-highdpi.md). This client keeps
// its whole interface layout in "logical" pixels (the 1280 x 800 design
// size) and draws it at `current()` times that size:
//   - the 3D scene renders at the window's real pixel size;
//   - interface images carry a sharper copy (ro::TextureDetail) whose text is
//     rasterized at the scaled font size (text.cpp, ui.cpp), drawn 1:1 on
//     screen pixels (MapRenderer::draw_overlay);
//   - mouse events are turned into logical pixels as they are polled.
namespace ui_scale {

// The setting: 0 = automatic (the window's display scale), or a fixed
// percentage (100, 125, 150, 175, 200).
inline constexpr int automatic = 0;
inline constexpr int choices[]{automatic, 100, 125, 150, 175, 200};

// "--ui-scale" value: "auto", a factor ("1.5") or a percentage ("150").
// Accepts 50%..400%; nothing for anything else.
[[nodiscard]] std::optional<int> parse(std::string_view text);
// The next setting in `choices` (the settings window button cycles them).
[[nodiscard]] int next(int percent);
// "自動（150%）" / "125%" for the settings window.
[[nodiscard]] std::string label(int percent, float effective);

// The factor for a setting on a display with this scale (SDL_GetWindowDisplayScale);
// automatic snaps to 0.05 steps and stays within 1..4 (a scale below 1 would
// shrink the interface).
[[nodiscard]] float effective(int percent, float display_scale);

// The window's starting size: the logical size times the scale, kept inside
// the usable area of the display (less a margin for the title bar).
struct Size {
    int w = 0, h = 0;
};
[[nodiscard]] Size window_size(Size logical, float scale, Size usable);
// review full A7: a display's usable area (SDL_GetDisplayUsableBounds, window
// coordinates) in real pixels: times the window's pixel density (1 on
// Windows, so unchanged there).
[[nodiscard]] Size usable_in_pixels(Size usable, float pixel_density);
// Real pixels -> logical pixels (at least 1).
[[nodiscard]] int logical(int pixels, float scale);

// The factor in use (1 until set). One window, one value: the client draws
// one window at a time.
[[nodiscard]] float current();
void set_current(float scale);
[[nodiscard]] int setting();
void set_setting(int percent);

// Re-reads the window's display scale and applies the setting; returns true
// when current() changed. Call once a frame and on
// SDL_EVENT_WINDOW_DISPLAY_SCALE_CHANGED.
bool update(SDL_Window* window);

// SDL_CreateWindow with SDL_WINDOW_HIGH_PIXEL_DENSITY, sized logical_w x
// logical_h times the scale for the primary display's content scale
// (SDL_GetDisplayContentScale) and kept inside its usable area; resized once
// created when the window's own display scale differs. Sets current().
[[nodiscard]] SDL_Window* create_window(const char* title, int logical_w, int logical_h, unsigned long long flags);
// A new setting (the settings window): when it changes current(), the window
// is resized so the interface keeps its logical size (within the display),
// unless it is maximized or full screen.
void apply_setting(SDL_Window* window, int percent);

// Mouse positions (motion, buttons, wheel) of a real event from window
// coordinates to logical pixels: times the window's pixel density
// (SDL_GetWindowPixelDensity; 1 on Windows), divided by current(). Events
// this client pushes itself (--ui-test clicks, windowID 0) are already
// logical and stay as they are.
void to_logical(SDL_Event& event, float pixel_density);
void to_logical(SDL_Event& event, SDL_Window* window);

} // namespace ui_scale
