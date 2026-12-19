#include "login/pincode_pad.hpp"

#include "ro/pincode.hpp"

namespace {

// Layout (this project's own sizes): keys 64x44 with 8-pixel gaps.
constexpr int key_w = 64, key_h = 44, gap = 8;
constexpr int grid_x = (PincodePad::width - (3 * key_w + 2 * gap)) / 2, grid_y = 124;
constexpr int field_x = 112, field_w = 120, field_h = 26, field_y0 = 54, field_y1 = 86;
constexpr int button_w = 96, button_h = 30, button_y = grid_y + 4 * (key_h + gap) + 4;

constexpr ro::Rgba key_face{58, 66, 88, 255}, key_hover{84, 104, 144, 255}, field_on{255, 214, 90, 255},
    warn{255, 150, 120, 255}, ok_face{56, 120, 96, 255}, cancel_face{110, 60, 66, 255};

void centred(ro::TextureImage& out, const TextRenderer& text, const std::string& s, float size, ro::Rgba color,
             const ui::Rect& r) {
    const auto img = text.render(s, size, color);
    ui::blit(out, img.image, r.x + (r.w - int(img.image.width)) / 2, r.y + (r.h - int(img.image.height)) / 2);
}

} // namespace

void PincodePad::open(Mode mode, std::uint32_t seed, std::string prompt) {
    visible_ = true;
    mode_ = mode;
    seed_ = seed;
    // setUserSeed + shuffleUsingKeypad: slot n shows keypad[n].
    layout_ = ro::protocol::pincode_keypad(seed);
    fields_ = {};
    active_ = 0;
    prompt_ = std::move(prompt);
    message_.clear();
}

void PincodePad::reshuffle() {
    seed_ = 0x881234u + seed_ * 0x3498u;
    layout_ = ro::protocol::pincode_keypad(seed_);
}

ui::Rect PincodePad::slot_rect(int slot) {
    // PincodeWindow.css: num1..num9 in rows of three from the top, num0 under num1.
    const int row = slot == 0 ? 3 : (slot - 1) / 3, col = slot == 0 ? 0 : (slot - 1) % 3;
    return {grid_x + col * (key_w + gap), grid_y + row * (key_h + gap), key_w, key_h};
}
ui::Rect PincodePad::reset_rect() {
    const auto zero = slot_rect(0);
    return {zero.x + key_w + gap, zero.y, 2 * key_w + gap, key_h};
}
ui::Rect PincodePad::ok_rect() { return {width / 2 - button_w - 6, button_y, button_w, button_h}; }
ui::Rect PincodePad::cancel_rect() { return {width / 2 + 6, button_y, button_w, button_h}; }

ui::Rect PincodePad::digit_rect(int digit) const {
    for (int slot = 0; slot < 10; ++slot) {
        if (layout_[std::size_t(slot)] == digit) return slot_rect(slot);
    }
    return {};
}

PincodePad::Result PincodePad::confirm() {
    auto& field = fields_[std::size_t(active_)];
    if (int(field.size()) != pin_length) {
        message_ = "請輸入 4 位數字";
        return Result::none;
    }
    if (mode_ == Mode::enter) return Result::ok;
    if (active_ == 0) {
        // PincodeWindow.js userChangePin: on to the confirmation field, keys reshuffled.
        active_ = 1;
        message_.clear();
        reshuffle();
        return Result::none;
    }
    if (fields_[1] != fields_[0]) {
        message_ = "兩次輸入的 PIN 不同，請重新確認";
        fields_[1].clear();
        reshuffle();
        return Result::none;
    }
    return Result::ok;
}

bool PincodePad::on_button(int px, int py) const {
    if (!visible_) return false;
    for (int slot = 0; slot < 10; ++slot) {
        if (slot_rect(slot).contains(px, py)) return true;
    }
    return reset_rect().contains(px, py) || ok_rect().contains(px, py) || cancel_rect().contains(px, py);
}

PincodePad::Result PincodePad::click(int px, int py) {
    if (!visible_) return Result::none;
    for (int slot = 0; slot < 10; ++slot) {
        if (!slot_rect(slot).contains(px, py)) continue;
        auto& field = fields_[std::size_t(active_)];
        if (int(field.size()) < pin_length) field.push_back(char('0' + layout_[std::size_t(slot)]));
        message_.clear();
        return Result::none;
    }
    if (reset_rect().contains(px, py)) {
        // numReset: clearPin + advanceVisualSeed.
        fields_[std::size_t(active_)].clear();
        message_.clear();
        reshuffle();
        return Result::none;
    }
    if (ok_rect().contains(px, py)) return confirm();
    if (cancel_rect().contains(px, py)) return Result::cancel;
    return Result::none;
}

ro::RasterImage PincodePad::image(const TextRenderer& text, std::optional<ui::Rect> hover) const {
    auto result = ui::window(text, width, height, "PIN 碼", "Esc 取消");
    auto& out = result.image;
    const auto lit = [&](const ui::Rect& r) {
        return hover && r.contains(hover->x, hover->y);
    };
    ui::text_left(out, text.render(prompt_, 13, ui::dim), ui::pad + 4, 46);

    const auto field = [&](int index, int y, const std::string& label) {
        ui::text_right(out, text.render(label, 13, active_ == index ? ui::white : ui::dim), field_x - 8, y + 19);
        ui::fill(out, field_x, y, field_w, field_h, ui::bar_bg);
        ui::frame(out, field_x, y, field_w, field_h, active_ == index ? field_on : ui::slot_edge);
        // One dot per digit typed, four places.
        for (int i = 0; i < pin_length; ++i) {
            const int cx = field_x + 18 + i * 28, cy = y + field_h / 2;
            if (i < int(fields_[std::size_t(index)].size())) ui::fill(out, cx - 4, cy - 4, 9, 9, ui::white);
            else ui::fill(out, cx - 4, cy + 4, 9, 1, ui::slot_edge);
        }
    };
    if (mode_ == Mode::enter) {
        field(0, field_y0, "PIN");
    } else {
        field(0, field_y0, "新 PIN");
        field(1, field_y1, "再輸入一次");
    }
    if (!message_.empty()) ui::text_at(out, text.render(message_, 12, warn), width / 2, grid_y - 6);

    for (int slot = 0; slot < 10; ++slot) {
        const auto r = slot_rect(slot);
        ui::fill(out, r.x, r.y, r.w, r.h, lit(r) ? key_hover : key_face);
        ui::frame(out, r.x, r.y, r.w, r.h, ui::border);
        centred(out, text, std::string(1, char('0' + layout_[std::size_t(slot)])), 22, ui::white, r);
    }
    const auto reset = reset_rect();
    ui::fill(out, reset.x, reset.y, reset.w, reset.h, lit(reset) ? key_hover : ui::slot_bg);
    ui::frame(out, reset.x, reset.y, reset.w, reset.h, ui::border);
    centred(out, text, "清除並重排", 14, ui::dim, reset);

    const bool ready = int(fields_[std::size_t(active_)].size()) == pin_length;
    const auto ok = ok_rect(), no = cancel_rect();
    ui::fill(out, ok.x, ok.y, ok.w, ok.h, lit(ok) && ready ? key_hover : ok_face);
    ui::frame(out, ok.x, ok.y, ok.w, ok.h, ui::border);
    centred(out, text, mode_ == Mode::create && active_ == 0 ? "下一步" : "確定", 14, ready ? ui::white : ui::dim, ok);
    ui::fill(out, no.x, no.y, no.w, no.h, lit(no) ? key_hover : cancel_face);
    ui::frame(out, no.x, no.y, no.w, no.h, ui::border);
    centred(out, text, "取消", 14, ui::white, no);
    return result;
}
