#include "windows/trade_window.hpp"

#include <algorithm>
#include <cmath>

using namespace ui;

namespace {
constexpr int side_w = 200, rows = 8, row_h = 28, button_w = 92, button_h = 24;
constexpr int window_w = pad * 3 + side_w * 2;
constexpr int list_top = title_h + 26, list_h = rows * row_h;
constexpr int zeny_top = list_top + list_h + 6;
constexpr int buttons_top = zeny_top + 30;
constexpr int window_h = buttons_top + button_h + pad;
constexpr std::array parts{TradeWindow::Part::zeny, TradeWindow::Part::lock, TradeWindow::Part::commit,
                           TradeWindow::Part::cancel};

std::string with_commas(std::uint32_t value) {
    auto digits = std::to_string(value);
    for (int at = int(digits.size()) - 3; at > 0; at -= 3) digits.insert(std::size_t(at), ",");
    return digits;
}
} // namespace

void TradeWindow::open(std::string partner_name) {
    partner = std::move(partner_name);
    theirs = {};
    mine = {};
    committed = false;
    place.visible = true;
    dirty_ = true;
}

int TradeWindow::width() const { return window_w; }
int TradeWindow::height() const { return window_h; }

bool TradeWindow::contains(float mx, float my) const {
    return place.visible && mx >= place.x && my >= place.y && mx < place.x + window_w && my < place.y + window_h;
}

std::array<float, 2> TradeWindow::button_centre(Part part) const {
    const auto slot = std::ranges::find(parts, part) - parts.begin();
    const float gap = (window_w - 2.f * pad - 4.f * button_w) / 3.f;
    return {place.x + pad + float(slot) * (button_w + gap) + button_w / 2.f, place.y + buttons_top + button_h / 2.f};
}

bool TradeWindow::enabled(Part part) const {
    switch (part) {
    case Part::zeny: return !mine.locked;
    case Part::lock: return !mine.locked;
    case Part::commit: return mine.locked && theirs.locked && !committed;
    case Part::cancel: return true;
    default: return false;
    }
}

TradeWindow::Part TradeWindow::pick(float mx, float my) const {
    if (!contains(mx, my)) return Part::none;
    for (const auto part : parts) {
        const auto c = button_centre(part);
        if (std::abs(mx - c[0]) <= button_w / 2.f && std::abs(my - c[1]) <= button_h / 2.f) {
            return enabled(part) ? part : Part::none;
        }
    }
    if (my < place.y + title_h) return Part::title;
    return Part::none;
}

const TradeWindow::Entry* TradeWindow::item_at(float mx, float my) const {
    if (!contains(mx, my)) return nullptr;
    const int px = int(mx - place.x), py = int(my - place.y);
    if (py < list_top || py >= list_top + list_h) return nullptr;
    const auto row = std::size_t((py - list_top) / row_h);
    // The columns as image() draws them: theirs left, mine right.
    const auto in = [&](int x) { return px >= x && px < x + side_w; };
    const Side* side = in(pad) ? &theirs : in(pad * 2 + side_w) ? &mine : nullptr;
    return side && row < side->items.size() ? &side->items[row] : nullptr;
}

const ro::RasterImage& TradeWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width) return image_;
    dirty_ = false;
    image_ = window(text, window_w, window_h, "交易", "Esc 取消");
    auto& out = image_.image;
    const auto draw_side = [&](const Side& side, int x, const std::string& heading) {
        text_left(out, text.render(heading, 13, white), x, title_h + 19);
        if (side.locked) text_right(out, text.render("已確定", 12, gold), x + side_w, title_h + 19);
        fill(out, x, list_top, side_w, list_h, slot_bg);
        frame(out, x, list_top, side_w, list_h, side.locked ? gold : slot_edge);
        int y = list_top;
        for (const auto& entry : side.items) {
            if (y + row_h > list_top + list_h) break;
            if (entry.icon) blit(out, *entry.icon, x + 3, y + 2);
            text_left(out, text.render(entry.name, 12, white), x + 32, y + row_h - 9);
            text_right(out, text.render("×" + std::to_string(entry.amount), 12, dim), x + side_w - 5, y + row_h - 9);
            y += row_h;
        }
        text_left(out, text.render("Zeny", 12, dim), x, zeny_top + 17);
        text_right(out, text.render(with_commas(side.zeny), 13, gold), x + side_w, zeny_top + 17);
    };
    draw_side(theirs, pad, partner);
    draw_side(mine, pad * 2 + side_w, "自己");
    static constexpr const char* labels[]{"Zeny", "確定", "交易", "取消"};
    for (std::size_t i = 0; i < parts.size(); ++i) {
        const auto c = button_centre(parts[i]);
        const int bx = int(c[0] - place.x) - button_w / 2, by = buttons_top;
        const bool on = enabled(parts[i]);
        fill(out, bx, by, button_w, button_h, on ? ui::button : slot_bg);
        frame(out, bx, by, button_w, button_h, slot_edge);
        text_at(out, text.render(labels[i], 13, on ? white : dim), bx + button_w / 2, by + button_h - 6);
    }
    return image_;
}
