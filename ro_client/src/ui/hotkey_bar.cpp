#include "ui/hotkey_bar.hpp"

#include "skills/cooldowns.hpp"

#include <algorithm>

using namespace ui;

namespace {
// Each row: the slots, then the key names under them. ShortCut.css rows are
// 34 px high; the side strip holds the extend button and the close box.
constexpr int cell = 34, switch_w = 26, top = 4, row_h = cell + 12;
constexpr int bar_w = switch_w + HotkeyBar::slots * cell + 2 * top;

} // namespace

void HotkeyBar::set_slots(const std::array<Slot, total>& shown) {
    bool same = image_.image.width != 0;
    for (int i = 0; i < total && same; ++i) {
        const auto& a = shown[std::size_t(i)];
        const auto& b = shown_[std::size_t(i)];
        same = a.icon == b.icon && a.corner == b.corner && a.empty == b.empty && a.key == b.key &&
               a.cooldown == b.cooldown && a.name == b.name;
    }
    if (same) return;
    shown_ = shown;
    dirty_ = true;
}

void HotkeyBar::set_size(int size) {
    size = std::clamp(size, 0, rows);
    if (size == size_) return;
    size_ = size;
    dirty_ = true;
}

void HotkeyBar::clamp_to(int w, int h) {
    x = std::clamp(x, 0.f, float(std::max(0, w - width())));
    y = std::clamp(y, 0.f, float(std::max(0, h - height())));
}

int HotkeyBar::width() const { return size_ ? bar_w : 0; }
int HotkeyBar::height() const { return size_ ? size_ * row_h + 2 * top : 0; }

bool HotkeyBar::contains(float mx, float my) const {
    return size_ && mx >= x && my >= y && mx < x + float(width()) && my < y + float(height());
}

std::optional<int> HotkeyBar::slot_at(float mx, float my) const {
    if (!contains(mx, my)) return std::nullopt;
    const int lx = int(mx - x) - top - switch_w, ly = int(my - y) - top;
    if (lx < 0 || ly < 0) return std::nullopt;
    const int slot = lx / cell, row = ly / row_h;
    if (slot >= slots || row >= size_) return std::nullopt;
    return row * slots + slot;
}

bool HotkeyBar::on_extend(float mx, float my) const {
    return contains(mx, my) && int(mx - x) < top + switch_w && int(my - y) >= top + 16;
}

bool HotkeyBar::on_close(float mx, float my) const {
    return contains(mx, my) && int(mx - x) < top + switch_w && int(my - y) < top + 16;
}

std::array<float, 2> HotkeyBar::slot_centre(int slot) const {
    const int row = slot / slots, col = slot % slots;
    return {x + float(top + switch_w + col * cell + cell / 2), y + float(top + row * row_h + cell / 2)};
}

std::string HotkeyBar::tooltip(int slot) const {
    if (empty_slot(slot)) return {};
    const auto& shown = shown_[std::size_t(slot)];
    // ShortCut.js updateAllTooltips: hotkey ? `[ ${hotkey} ] ${name}` : name.
    if (shown.name.empty()) return {};
    return shown.key.empty() ? shown.name : "[ " + shown.key + " ] " + shown.name;
}

const ro::RasterImage& HotkeyBar::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    image_ = {};
    if (!size_) return image_;
    auto& out = image_.image;
    const int w = width(), h = height();
    ui::canvas(out, w, h, panel); // dpi-scale
    frame(out, 0, 0, w, h, border);
    // Side strip: the close box on top, then the extend button showing how
    // many rows are open.
    fill(out, top, top, switch_w - 4, 14, ro::Rgba{110, 60, 60, 255});
    text_at(out, text.render("x", 11, white), top + (switch_w - 4) / 2, top + 12);
    fill(out, top, top + 16, switch_w - 4, h - 2 * top - 16, button);
    text_at(out, text.render(std::to_string(size_), 14, white), top + (switch_w - 4) / 2, top + 16 + 18);
    text_at(out, text.render("+", 12, white), top + (switch_w - 4) / 2, top + 16 + 34);
    for (int row = 0; row < size_; ++row) {
        const int ry = top + row * row_h;
        for (int i = 0; i < slots; ++i) {
            const int sx = top + switch_w + i * cell;
            const int index = row * slots + i;
            fill(out, sx + 1, ry, cell - 2, cell, slot_bg);
            frame(out, sx + 1, ry, cell - 2, cell, slot_edge);
            const auto& slot = shown_[std::size_t(index)];
            if (!slot.empty) {
                if (slot.icon) blit(out, *slot.icon, sx + (cell - 24) / 2, ry + (cell - 24) / 2);
                else fill(out, sx + 6, ry + 6, cell - 12, cell - 12, dim);
                // ShortCut.js setDelayOnIndex: the fan over the 24 px icon.
                if (slot.cooldown >= 0) {
                    cooldown_fan(out, sx + (cell - 24) / 2, ry + (cell - 24) / 2, 24, 24,
                                 float(slot.cooldown) / float(client::Cooldowns::steps));
                }
                if (!slot.corner.empty()) {
                    text_right(out, text.render(slot.corner, 11, white), sx + cell - 3, ry + cell - 2);
                }
            }
            text_at(out, text.render(slot.key, 10, dim), sx + cell / 2, ry + row_h - 2);
        }
    }
    return image_;
}
