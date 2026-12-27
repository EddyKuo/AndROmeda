// ui-finish (docs/9-archive/94-client-features/ui-finish.md §1): one z-order for every
// window group, so the window clicked last is drawn and hit-tested on top of
// all the others.
//
// roBrowserLegacy keeps one z-index per component: a mousedown on a window
// calls component.focus() (src/UI/GUI/MouseMode.js setupMouseMode), and
// GUIComponent.focus() (src/UI/GUIComponent.js) packs the other components'
// z-indexes and puts this one above them all; append() focuses too, so a
// window that opens comes up on top. The browser then hands clicks, wheel
// and drops to the top element under the mouse.
//
// Here the groups are ClientApp's own windows (window_layers.hpp, one key
// each), GameWindows' own panels ("game_windows") and each window module of
// GameWindows (its module name). Inside a group the group's own order still
// applies (GameWindows::order_, the modules' order_ / raise()).
//
// Drawing: the windows draw in their usual code order, but between
// LayerRecorder::begin() and flush() MapRenderer::draw_overlay hands the
// images here instead of drawing them; flush() draws them group by group in
// the stack's order. Images drawn under "#under" (cast bars, NPC
// illustration, cash shop buttons: under every window, like the
// needFocus = false components) come first, "#over" (tooltips, dragged
// icons) last.
#pragma once

#include "ro/sprite_raster.hpp"

#include <array>
#include <functional>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <string_view>
#include <vector>

namespace ui_stack {

inline constexpr std::string_view under = "#under", over = "#over";

class WindowStack {
public:
    // Bottom first.
    void reset(std::vector<std::string> order) { order_ = std::move(order), pinned_.clear(); }
    [[nodiscard]] const std::vector<std::string>& order() const { return order_; }
    [[nodiscard]] bool empty() const { return order_.empty(); }
    // Puts key on top (GUIComponent.focus). False for an unknown key or one
    // already on top.
    bool raise(std::string_view key);
    // key stays above every other window, whatever is raised (the amount
    // prompt: roBrowserLegacy InputBox.js is MouseMode.FREEZE, so nothing
    // comes in front of it). Lasts until the next reset().
    void keep_on_top(std::string_view key);
    // Position from the bottom, or -1.
    [[nodiscard]] int rank(std::string_view key) const;
    // The highest key for which contains() is true.
    [[nodiscard]] std::optional<std::string> top_at(const std::function<bool(std::string_view)>& contains) const;

private:
    std::vector<std::string> order_;
    std::string pinned_; // keep_on_top
};

class LayerRecorder {
public:
    struct Draw {
        std::string key;
        ro::RasterImage image;
        float x = 0, y = 0;
        bool clickable = false; // the mouse is over a button of it (game cursor CLICK)
        // A ui::Panel image: its buttons, x y w h action arg in screen
        // logical pixels (control state window_panels; tests only).
        std::vector<std::array<float, 6>> hots;
        bool panel = false;
    };
    // control state: each window's ui::Panel images drawn in the last flush,
    // with their outline and buttons.
    struct PanelShot {
        std::array<float, 4> frame{}; // x y w h
        std::vector<std::array<float, 6>> hots;
    };

    // Starts keeping the images; key "#under" until tag() says otherwise.
    void begin();
    // review full A8: forgets everything (a new ClientApp after "char
    // select": no images kept, no windows shown last frame).
    void reset();
    [[nodiscard]] bool recording() const { return on_; }
    // The following images belong to key; clickable: the mouse is over a
    // button of that window (windows that are not ui::Panel).
    void tag(std::string_view key, bool clickable = false);
    // From MapRenderer::draw_overlay: true when the image was kept (draw
    // nothing now). panel_clickable: the image's own buttons are under the
    // mouse (ui::Panel windows, asked while the panel is still the last one
    // drawn).
    bool capture(const ro::RasterImage& image, float x, float y, bool panel_clickable);
    // Raises the keys that draw now but did not last time (append -> focus),
    // in the order they first drew, then draws "#under", the stack bottom
    // first, keys missing from the stack right after it, and "#over".
    void flush(WindowStack& stack, const std::function<void(const Draw&)>& draw);
    // window-chrome (window_chrome.hpp): a window's outline, its largest
    // image (logical pixels, top-left).
    struct Frame {
        float x = 0, y = 0, w = 0, h = 0;
        [[nodiscard]] bool contains(float px, float py) const { return px >= x && py >= y && px < x + w && py < y + h; }
    };
    // Called with each window's frame before its images (and after with
    // after = true), in flush. Not for "#under" / "#over".
    std::function<void(const std::string& key, const Frame& frame, bool after)> around;
    // The frames of the windows drawn in the last flush.
    [[nodiscard]] const std::map<std::string, Frame>& frames() const { return frames_; }
    // The keys that drew in the last flush.
    [[nodiscard]] const std::set<std::string>& shown() const { return shown_; }
    [[nodiscard]] const std::map<std::string, std::vector<PanelShot>>& panels() const { return panels_; }

private:
    bool on_ = false;
    std::string current_{under};
    bool current_clickable_ = false;
    std::vector<Draw> draws_;
    // The images of the last frame, for their memory: asking Windows for
    // megabytes and giving them back in every frame cost more than copying.
    // What a frame does not use again is freed at its end.
    std::vector<ro::RasterImage> spare_;
    std::set<std::string> shown_;
    std::map<std::string, Frame> frames_;
    std::map<std::string, std::vector<PanelShot>> panels_;
};

// The one stack and recorder of the client (ClientApp and GameWindows).
WindowStack& stack();
LayerRecorder& recorder();
// GameWindows::draw: tags its panels and modules (nothing while not recording).
inline void tag(std::string_view key) {
    if (recorder().recording()) recorder().tag(key);
}

} // namespace ui_stack
