#pragma once

#include "render/text.hpp"

#include "ro/texture.hpp"

#include <functional>
#include <string>
#include <utility>
#include <vector>

// Drawing helpers for this client's windows. Every window is composed into
// one RGBA image on the CPU and drawn with MapRenderer::draw_overlay. The
// look (colours, layout) is this project's own.
namespace ui {

inline constexpr ro::Rgba panel{34, 38, 50, 235}, border{120, 132, 156, 255}, title_bar{52, 60, 82, 255},
    slot_bg{52, 57, 72, 255}, slot_edge{78, 86, 106, 255}, tab_on{80, 96, 132, 255}, tab_off{44, 50, 66, 255},
    white{255, 255, 255, 255}, dim{180, 186, 200, 255}, gold{255, 214, 90, 255}, button{70, 110, 160, 255},
    hp_fill{60, 200, 60, 255}, sp_fill{70, 120, 230, 255}, exp_fill{220, 170, 60, 255}, bar_bg{24, 26, 34, 255};

inline constexpr int title_h = 24, pad = 8;

// dpi-scale (ui_scale.hpp): the helpers below also draw into the image's
// sharper copy (ro::TextureDetail) when it has one, at the same place times
// its scale; blit uses the source's own sharper copy (text) or enlarges it.
// canvas() starts an image (size, colour) with a sharper copy whenever the
// interface scale is not 100%; add_detail() makes one from what the image
// already shows (for pictures written pixel by pixel).
[[nodiscard]] float detail_scale(); // ui_scale::current(), or 0 at 100%

// window-alpha: how opaque window backgrounds are, in percent (the settings
// window cycles opacity_choices). canvas() records it in the image; fill()
// on such an image scales its colour's alpha by it. Text, icons and sprites
// (blit), frame() and the filled part of bar() stay opaque, so only the
// backgrounds, slots, buttons and empty bars let the map show through.
inline constexpr int opacity_choices[]{100, 90, 80, 70, 60, 50};
inline constexpr int default_opacity = 70;
void set_window_opacity(int percent); // kept to 10..100
[[nodiscard]] int window_opacity();
// Window images begun while it lives are solid, whatever the opacity, and do not go stale when that changes: for what
// the player agrees to, which must be readable over anything.
struct Opaque {
    Opaque();
    ~Opaque();
    Opaque(const Opaque&) = delete;
    Opaque& operator=(const Opaque&) = delete;
};
// The next of opacity_choices after percent (the first after the last).
[[nodiscard]] int next_opacity(int percent);
void canvas(ro::TextureImage& image, int width, int height, ro::Rgba color);
void add_detail(ro::TextureImage& image);
// True when a drawn image's sharper copy is not at the current scale (the
// scale changed since), or a window image's opacity is not the current one:
// cached windows draw themselves again then.
[[nodiscard]] bool stale(const ro::TextureImage& image);
// A logical span [start, start + length) in the sharper copy's pixels.
[[nodiscard]] std::pair<int, int> detail_span(int start, int length, float scale);

void fill(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color);
// round-corners (docs/3-features/33-ui/333-round-corners.md): a
// frame round the whole image also cuts the image's corners like twRO's
// window pieces: corner_cut transparent pixels on the outer row, one fewer
// on each next row, and the outline drawn along the cut.
inline constexpr int corner_cut = 2;
void frame(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color);
// Source-over blend of src with its top-left corner at (x, y).
void blit(ro::TextureImage& image, const ro::TextureImage& src, int x, int y);
// The part (sx, sy, sw, sh) of src blended at (x, y) (with the sharper copy).
void blit_part(ro::TextureImage& image, const ro::TextureImage& src, int x, int y, int sx, int sy, int sw, int sh);
// Colour channels in the rectangle times numerator / denominator (darkening).
void shade(ro::TextureImage& image, int x, int y, int w, int h, int numerator, int denominator);
// The cooldown fan over an icon (cooldowns.hpp): dark where the time is
// still left, `passed` (0..1) of it cleared clockwise from 12 o'clock.
void cooldown_fan(ro::TextureImage& image, int x, int y, int w, int h, float passed);
// Alpha of every pixel times numerator / denominator.
void fade(ro::TextureImage& image, int numerator, int denominator);
// Text placed by its baseline-ish bottom edge: centred on cx, left at x, or right at x.
void text_at(ro::TextureImage& image, const ro::RasterImage& text, int cx, int bottom);
void text_left(ro::TextureImage& image, const ro::RasterImage& text, int x, int bottom);
void text_right(ro::TextureImage& image, const ro::RasterImage& text, int x, int bottom);
// A filled progress bar with a 1-pixel frame; ratio is clamped to 0..1.
void bar(ro::TextureImage& image, int x, int y, int w, int h, double ratio, ro::Rgba color);

// A new window image: panel colour, frame, title bar with title and a hint
// (such as the shortcut) on the right.
ro::RasterImage window(const TextRenderer& text, int width, int height, const std::string& title,
                       const std::string& hint);

// ui-polish: a filter applied to every window title hint (window() and
// Panel::begin), so shortcut hints follow custom key bindings
// (ui_polish::install_hint_filter). Empty: hints as written.
void set_hint_filter(std::function<std::string(const std::string&)> filter);
[[nodiscard]] std::string filter_hint(const std::string& hint);

// A dark box with one line of text per entry (the first brighter), origin at its top-left.
ro::RasterImage tooltip(const TextRenderer& text, const std::vector<std::string>& lines);

// Screen-space rectangle test helper.
struct Rect {
    int x = 0, y = 0, w = 0, h = 0;
    [[nodiscard]] bool contains(int px, int py) const { return px >= x && py >= y && px < x + w && py < y + h; }
};

// A movable window on screen: position, visibility, dragging by the title bar.
struct Placement {
    bool visible = false;
    float x = 0, y = 0;
    bool dragging = false;
    float drag_dx = 0, drag_dy = 0;
    // Starts a drag when (mx, my) is on the title bar; returns whether it did.
    bool start_drag(float mx, float my, int width);
    void drag_to(float mx, float my, int width, int height, int screen_w, int screen_h);
    // A window that grows with its list, or opens beside something, is moved back onto the screen.
    void keep_inside(int width, int height, int screen_w, int screen_h);
};

// `label` as far as it has room in `room` pixels at this size; "…" stands for the end that has none.
[[nodiscard]] std::string fitted(const TextRenderer& text, const std::string& label, int size, int room);

} // namespace ui
