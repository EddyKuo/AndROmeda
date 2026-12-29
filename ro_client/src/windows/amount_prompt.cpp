#include "windows/amount_prompt.hpp"

#include "ui/ui.hpp"

#include <algorithm>
#include <cctype>

using namespace ui;

namespace {
constexpr int prompt_w = 240, prompt_h = title_h + 74;
constexpr int button_w = 80, button_h = 22;
} // namespace

void AmountPrompt::open(std::uint16_t index, int max, std::string title, float at_x, float at_y, int purpose,
                        int start) {
    visible = true;
    ++serial_;
    purpose_ = purpose;
    index_ = index;
    max_ = std::max(1, max);
    title_ = std::move(title);
    input_ = std::to_string(start > 0 ? std::min(start, max_) : max_);
    selected_ = true;
    x = at_x;
    y = at_y;
    dirty_ = true;
}

void AmountPrompt::keep_inside(int screen_w, int screen_h) {
    x = std::clamp(x, 0.f, float(std::max(0, screen_w - prompt_w)));
    y = std::clamp(y, 0.f, float(std::max(0, screen_h - prompt_h)));
}

int AmountPrompt::value() const {
    // Up to the most it says: Zeny and prices go far beyond a stack of items.
    std::int64_t v = 0;
    for (const char c : input_) v = std::min<std::int64_t>(v * 10 + (c - '0'), max_);
    return int(std::max<std::int64_t>(v, 1));
}

void AmountPrompt::type(std::string_view utf8) {
    for (const char c : utf8) {
        if (!std::isdigit(static_cast<unsigned char>(c))) return;
        if (selected_) input_.clear(), selected_ = false;
        if (input_.size() >= std::to_string(max_).size()) return;
        input_ += c;
    }
    dirty_ = true;
}

void AmountPrompt::backspace() {
    if (selected_) input_.clear(), selected_ = false;
    if (!input_.empty()) input_.pop_back();
    dirty_ = true;
}

AmountPrompt::Part AmountPrompt::pick(float mx, float my) const {
    if (!visible || mx < x || my < y || mx >= x + prompt_w || my >= y + prompt_h) return Part::none;
    const int lx = int(mx - x), ly = int(my - y);
    const int by = prompt_h - pad - button_h;
    if (ly >= by && ly < by + button_h) {
        if (lx >= prompt_w - pad - 2 * button_w - 6 && lx < prompt_w - pad - button_w - 6) return Part::ok;
        if (lx >= prompt_w - pad - button_w) return Part::cancel;
    }
    return Part::frame;
}

std::array<float, 2> AmountPrompt::ok_centre() const {
    return {x + float(prompt_w - pad - button_w - 6 - button_w / 2), y + float(prompt_h - pad - button_h / 2)};
}

const ro::RasterImage& AmountPrompt::image(const TextRenderer& text) {
    if (!dirty_ && image_.image.width && !ui::stale(image_.image)) return image_;
    dirty_ = false;
    image_ = window(text, prompt_w, prompt_h, fitted(text, title_, 14, prompt_w - 2 * pad - 20), "");
    auto& out = image_.image;
    const int iy = title_h + 8;
    fill(out, pad, iy, prompt_w - 2 * pad, 22, slot_bg);
    frame(out, pad, iy, prompt_w - 2 * pad, 22, slot_edge);
    const auto typed = text.render(selected_ ? input_ : input_ + "|", 14, white);
    if (selected_) fill(out, 2 * pad - 2, iy + 3, int(typed.image.width) + 4, 16, button);
    text_left(out, typed, 2 * pad, iy + 17);
    text_right(out, text.render("最多 " + std::to_string(max_), 12, dim), prompt_w - 2 * pad, iy + 16);
    const int by = prompt_h - pad - button_h;
    const auto button_at = [&](int bx, const char* label) {
        fill(out, bx, by, button_w, button_h, button);
        frame(out, bx, by, button_w, button_h, slot_edge);
        text_at(out, text.render(label, 13, white), bx + button_w / 2, by + button_h - 5);
    };
    button_at(prompt_w - pad - 2 * button_w - 6, "確定");
    button_at(prompt_w - pad - button_w, "取消");
    return image_;
}
