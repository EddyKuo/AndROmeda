#include "ui/ui_panel.hpp"

#include <algorithm>

namespace ui {

std::optional<Hot> Panel::hot_at(float mx, float my) const {
    if (!contains(mx, my)) return std::nullopt;
    const int px = int(mx - place.x), py = int(my - place.y);
    // Later buttons are drawn on top of earlier areas.
    for (auto it = hots_.rbegin(); it != hots_.rend(); ++it) {
        if (it->rect.contains(px, py)) return *it;
    }
    return std::nullopt;
}

std::optional<std::array<float, 2>> Panel::centre_of(int action, int arg) const {
    for (const auto& hot : hots_) {
        if (hot.action == action && (arg < 0 || hot.arg == arg)) {
            return std::array<float, 2>{place.x + float(hot.rect.x + hot.rect.w / 2),
                                        place.y + float(hot.rect.y + hot.rect.h / 2)};
        }
    }
    return std::nullopt;
}

ro::TextureImage& Panel::begin(const TextRenderer& text, int w, int h, const std::string& title,
                               const std::string& hint) {
    image_ = window(text, w, h, title, {});
    hots_.clear();
    items_.clear();
    auto& out = image_.image;
    // Close box at the right end of the title bar; the hint sits left of it.
    const int box = title_h - 8;
    // window-chrome: the same red box as ClientApp's windows (client_chrome.cpp).
    fill(out, w - box - 5, 4, box, box, ro::Rgba{150, 50, 60, 255});
    frame(out, w - box - 5, 4, box, box, ro::Rgba{230, 170, 180, 255});
    for (int i = 4; i < box - 4; ++i) {
        fill(out, w - box - 5 + i, 4 + i, 2, 1, white);
        fill(out, w - 5 - 2 - i, 4 + i, 2, 1, white);
    }
    hots_.push_back({{w - box - 7, 2, box + 4, box + 4}, close, 0});
    if (const auto shown = filter_hint(hint); !shown.empty()) { // ui-polish: custom shortcuts
        text_right(out, text.render(shown, 12, dim), w - box - 12, title_h - 6);
    }
    return out;
}

void Panel::button(const TextRenderer& text, int x, int y, int w, int h, const std::string& label, int action,
                   int arg, bool enabled, bool on) {
    auto& out = image_.image;
    fill(out, x, y, w, h, on ? tab_on : enabled ? ui::button : button_off);
    frame(out, x, y, w, h, slot_edge);
    const auto rendered = text.render(label, 12, enabled ? white : dim);
    text_at(out, rendered, x + w / 2, y + (h + int(rendered.image.height)) / 2 - 1);
    if (enabled) hots_.push_back({{x, y, w, h}, action, arg});
}

void Panel::field(const TextRenderer& text, int x, int y, int w, const std::string& value, bool focused, int action,
                  int arg) {
    auto& out = image_.image;
    constexpr int h = 20;
    fill(out, x, y, w, h, field_bg);
    frame(out, x, y, w, h, focused ? gold : slot_edge);
    const auto rendered = text.render(value + (focused ? "_" : ""), 12, white);
    text_left(out, rendered, x + 4, y + h - 4);
    hots_.push_back({{x, y, w, h}, action, arg});
}

void Panel::label(const TextRenderer& text, int x, int y, const std::string& value, ro::Rgba color, float size) {
    if (value.empty()) return;
    const auto rendered = text.render(value, size, color);
    text_left(image_.image, rendered, x, y + int(rendered.image.height));
}

void Panel::label_right(const TextRenderer& text, int x, int y, const std::string& value, ro::Rgba color,
                        float size) {
    if (value.empty()) return;
    const auto rendered = text.render(value, size, color);
    text_right(image_.image, rendered, x, y + int(rendered.image.height));
}

std::vector<std::string> Panel::wrap(const TextRenderer& text, const std::string& value, int w, float size) {
    std::vector<std::string> lines;
    std::string line;
    int width = 0;
    std::size_t i = 0;
    while (i < value.size()) {
        const unsigned char c = static_cast<unsigned char>(value[i]);
        if (c == '\n') {
            lines.push_back(std::exchange(line, {}));
            width = 0;
            ++i;
            continue;
        }
        const std::size_t n = c < 0x80 ? 1 : c < 0xe0 ? 2 : c < 0xf0 ? 3 : 4;
        const std::string glyph = value.substr(i, n);
        i += n;
        // One glyph rendered alone, less its two outline pixels.
        const int gw = std::max(1, int(text.render(glyph == " " ? "i" : glyph, size, white).image.width) - 2);
        if (width + gw > w && !line.empty()) {
            lines.push_back(std::exchange(line, {}));
            width = 0;
            if (glyph == " ") continue;
        }
        line += glyph;
        width += gw;
    }
    if (!line.empty()) lines.push_back(line);
    return lines;
}

} // namespace ui
