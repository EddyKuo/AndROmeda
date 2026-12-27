#pragma once

#include "render/text.hpp"
#include "ui/ui.hpp"
#include "windows/item_tooltip.hpp"

#include "ro/texture.hpp"

#include <array>
#include <optional>
#include <utility>
#include <string>
#include <vector>

// A window drawn with ui.hpp that also remembers where its buttons are, so a
// click can be mapped back to what was drawn there. The look follows the
// other windows of this client (ui.hpp); it is this project's own design.
namespace ui {

inline constexpr ro::Rgba button_off{56, 62, 80, 255}, row_on{70, 86, 120, 255}, field_bg{18, 20, 28, 255},
    warn{255, 120, 120, 255}, good{140, 220, 140, 255};

// A clickable area in window coordinates.
struct Hot {
    Rect rect;
    int action = 0;
    int arg = 0;
};

class Panel;
// cursor: the panel whose image() was handed out last, so the game cursor can
// tell its buttons from the rest of the window while it is drawn
// (game_cursor_ui.cpp).
inline const Panel* last_image_panel = nullptr;
inline const ro::RasterImage* last_image = nullptr;

class Panel {
public:
    Placement place;
    // dpi-scale: 0 while the image is stale (ui::stale; the interface scale
    // changed), so the owners' "already drawn" checks draw it again.
    [[nodiscard]] int width() const { return stale(image_.image) ? 0 : int(image_.image.width); }
    [[nodiscard]] int height() const { return stale(image_.image) ? 0 : int(image_.image.height); }
    [[nodiscard]] bool contains(float mx, float my) const {
        return place.visible && mx >= place.x && my >= place.y && mx < place.x + float(width()) &&
               my < place.y + float(height());
    }
    // The button under a screen point, if any.
    [[nodiscard]] std::optional<Hot> hot_at(float mx, float my) const;
    // Screen centre of the first button with this action (and arg), for tests.
    [[nodiscard]] std::optional<std::array<float, 2>> centre_of(int action, int arg = -1) const;
    [[nodiscard]] const ro::RasterImage& image() const {
        last_image_panel = this; // cursor: game_cursor_ui.cpp
        last_image = &image_;
        return image_;
    }
    ro::TextureImage& canvas() { return image_.image; }

    // Starts a new image: window frame, title, close box (action close).
    ro::TextureImage& begin(const TextRenderer& text, int w, int h, const std::string& title, const std::string& hint);
    // A button with a centred label; disabled buttons are drawn dim and not clickable.
    void button(const TextRenderer& text, int x, int y, int w, int h, const std::string& label, int action,
                int arg = 0, bool enabled = true, bool on = false);
    // A clickable area without drawing anything.
    void area(int x, int y, int w, int h, int action, int arg = 0) { hots_.push_back({{x, y, w, h}, action, arg}); }
    // The item drawn there: its hover box and, on a right click, its
    // information (client_items.cpp). Where two overlap the later one wins.
    void item(int x, int y, int w, int h, const item_tooltip::Source& source) {
        if (source.item_id) items_.add(x, y, w, h, source);
    }
    // The item under a screen point.
    [[nodiscard]] std::optional<item_tooltip::Source> item_at(float mx, float my) const {
        return contains(mx, my) ? items_.at(mx - place.x, my - place.y) : std::nullopt;
    }
    // A one-line input box; focused draws a caret.
    void field(const TextRenderer& text, int x, int y, int w, const std::string& value, bool focused, int action,
               int arg = 0);
    // Left-aligned text with its top at y (13 px font unless size given).
    void label(const TextRenderer& text, int x, int y, const std::string& value, ro::Rgba color = dim,
               float size = 13);
    void label_right(const TextRenderer& text, int x, int y, const std::string& value, ro::Rgba color = dim,
                     float size = 13);
    // Splits value into lines no wider than w (by rendering prefixes).
    [[nodiscard]] static std::vector<std::string> wrap(const TextRenderer& text, const std::string& value, int w,
                                                       float size = 13);

    static constexpr int close = -1;
    // The clickable areas of the last image (rect relative to its top-left);
    // for the control socket's state (client_control.cpp window_panels).
    [[nodiscard]] const std::vector<Hot>& hots() const { return hots_; }

private:
    ro::RasterImage image_;
    std::vector<Hot> hots_;
    item_tooltip::Spots items_;
};

} // namespace ui
