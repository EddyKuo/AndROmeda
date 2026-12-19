#include "ui/notice_window.hpp"

#include <algorithm>

using namespace ui;

namespace {
constexpr int window_w = 280, line_h = 20, button_w = 120, button_h = 26;
} // namespace

void NoticeWindow::show(std::string title, std::vector<std::string> lines, std::string button, std::string second) {
    visible = true;
    title_ = std::move(title);
    lines_ = std::move(lines);
    button_ = std::move(button);
    second_ = std::move(second);
    dirty_ = true;
}

int NoticeWindow::height() const { return title_h + 10 + int(lines_.size()) * line_h + 10 + button_h + pad; }

void NoticeWindow::centre(int screen_w, int screen_h) {
    x = float(std::max(0, (screen_w - window_w) / 2));
    y = float(std::max(0, (screen_h - height()) / 2 - 60));
}

bool NoticeWindow::contains(float mx, float my) const {
    return visible && mx >= x && my >= y && mx < x + window_w && my < y + float(height());
}

bool NoticeWindow::on_button(float mx, float my) const {
    const auto c = button_centre();
    return visible && std::abs(mx - c[0]) <= button_w / 2.f && std::abs(my - c[1]) <= button_h / 2.f;
}

std::array<float, 2> NoticeWindow::button_centre() const {
    const float cx = second_.empty() ? window_w / 2.f : window_w / 4.f + 4;
    return {x + cx, y + float(height() - pad - button_h / 2)};
}

bool NoticeWindow::on_second(float mx, float my) const {
    if (second_.empty()) return false;
    const auto c = second_centre();
    return visible && std::abs(mx - c[0]) <= button_w / 2.f && std::abs(my - c[1]) <= button_h / 2.f;
}

std::array<float, 2> NoticeWindow::second_centre() const {
    return {x + window_w * 3 / 4.f - 4, y + float(height() - pad - button_h / 2)};
}

const ro::RasterImage& NoticeWindow::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    const int h = height();
    image_ = window(text, window_w, h, title_, "");
    auto& out = image_.image;
    int y = title_h + 10;
    for (const auto& line : lines_) {
        text_at(out, text.render(line, 14, white), window_w / 2, y + line_h - 4);
        y += line_h;
    }
    const int by = h - pad - button_h;
    const auto draw_button = [&](const std::string& label, int cx) {
        const int bx = cx - button_w / 2;
        fill(out, bx, by, button_w, button_h, ui::button);
        frame(out, bx, by, button_w, button_h, slot_edge);
        text_at(out, text.render(label, 13, white), cx, by + button_h - 7);
    };
    if (second_.empty()) {
        draw_button(button_, window_w / 2);
    } else {
        draw_button(button_, window_w / 4 + 4);
        draw_button(second_, window_w * 3 / 4 - 4);
    }
    return image_;
}
