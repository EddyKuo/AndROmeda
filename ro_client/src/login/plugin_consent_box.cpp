#include "login/plugin_consent_box.hpp"

#include "plugins/plugin_permissions.hpp"

#include <algorithm>

namespace client::plugins {

namespace {
constexpr int box_w = 600, column_w = (box_w - 32) / 2, row_h = 22;

std::string label_of(const std::string& name) {
    return permission_label(name) + (high_risk(name) ? "（高風險）" : "");
}

// The end of a long path says more than its start.
std::string fit_end(const TextRenderer& text, std::string line, float size, int width) {
    bool cut = false;
    while (!line.empty() && int(text.render((cut ? "…" : "") + line, size, ui::white).image.width) > width) {
        std::size_t n = 1;
        while (n < line.size() && (static_cast<unsigned char>(line[n]) & 0xc0) == 0x80) ++n;
        line.erase(0, n), cut = true;
    }
    return (cut ? "…" : "") + line;
}
} // namespace

const std::string& ConsentBox::focused(const Consent& consent) {
    if (shown_id_ != consent.ask().id) shown_id_ = consent.ask().id, focus_ = "refuse", panel_ = {};
    return focus_;
}

const login_ui::Panel& ConsentBox::panel(const TextRenderer& text, const Consent& consent, int width, int height,
                                         std::optional<ui::Rect> mouse) {
    const ui::Opaque opaque;
    const auto& ask = consent.ask();
    const auto focus = focused(consent);
    const auto rows = [](std::size_t n) { return int(n + 1) / 2 * row_h; };
    const int optional_h = ask.optional.empty() ? 0 : 28 + rows(ask.optional.size());
    const int h = ui::title_h + 102 + rows(ask.required.size()) + optional_h + 74;
    login_ui::Panel p(text, (width - box_w) / 2, std::max(0, (height - h) / 2), box_w, h, "外掛要求權限", "");
    auto& out = p.image.image;
    int y = ui::title_h + 26;
    ui::text_left(out, text.render(ask.name + "　" + ask.version, 16, ui::gold), 16, y);
    y += 20;
    ui::text_left(out, text.render(fit_end(text, ask.folder, 12, box_w - 32), 12, ui::dim), 16, y);
    y += 24;
    ui::text_left(out, text.render("這個外掛不屬於本程式。允許後，它就能做下列的事。", 13, ui::white), 16, y);
    y += 28;
    ui::text_left(out, text.render("必要權限", 13, ui::gold), 16, y);
    y += 4;
    const auto cell = [&](std::size_t i) {
        return ui::Rect{16 + int(i % 2) * column_w, y + int(i / 2) * row_h, column_w - 8, row_h - 2};
    };
    const auto draw_label = [&](const std::string& name, int x, const ui::Rect& r) {
        ui::text_left(out, text.render(label_of(name), 13, high_risk(name) ? login_ui::warn_text : ui::white), x, r.y + 16);
    };
    for (std::size_t i = 0; i < ask.required.size(); ++i) {
        const auto r = cell(i);
        ui::fill(out, r.x + 6, r.y + 9, 4, 4, ui::dim);
        draw_label(ask.required[i], r.x + 22, r);
    }
    y += rows(ask.required.size());
    if (!ask.optional.empty()) {
        y += 24;
        ui::text_left(out, text.render("可選權限（沒勾的功能不能用，高風險的要自己勾）", 13, ui::gold), 16, y);
        y += 4;
        for (std::size_t i = 0; i < ask.optional.size(); ++i) {
            const auto id = "optional" + std::to_string(i);
            const auto r = p.control(id, cell(i));
            if (p.hovered(id, mouse)) ui::fill(out, r.x, r.y, r.w, r.h, ui::tab_off);
            const ui::Rect tick{r.x + 2, r.y + 4, 13, 13};
            ui::fill(out, tick.x, tick.y, tick.w, tick.h, login_ui::field_bg);
            ui::frame(out, tick.x, tick.y, tick.w, tick.h, focus == id ? login_ui::focus_edge : login_ui::field_edge);
            if (ask.optional[i].on) ui::fill(out, tick.x + 3, tick.y + 3, 7, 7, ui::gold);
            draw_label(ask.optional[i].name, r.x + 22, r);
        }
    }
    ui::text_left(out, text.render("花費上限是 0，要到遊戲裡的外掛視窗才能調整。", 12, ui::dim), 16, h - 52);
    const auto button = [&](const std::string& id, int x, const std::string& label, ro::Rgba face) {
        const auto r = p.control(id, {x, h - 42, 130, 32});
        login_ui::button(out, text, r, label, p.hovered(id, mouse), true, face);
        if (focus == id) ui::frame(out, r.x, r.y, r.w, r.h, login_ui::focus_edge);
    };
    button("allow", box_w / 2 - 136, "允許", login_ui::ok_face);
    button("refuse", box_w / 2 + 6, "拒絕", ui::button);
    panel_ = std::move(p);
    return panel_;
}

void ConsentBox::press(Consent& consent, const std::string& id) {
    if (id == "allow") consent.allow();
    else if (id == "refuse") consent.refuse();
    else if (id.starts_with("optional")) consent.toggle(std::stoul(id.substr(8)));
}

void ConsentBox::mouse_down(Consent& consent, int x, int y) {
    if (!consent.visible()) return;
    focused(consent); // forgets the buttons of a plugin already answered: this one was not on screen yet
    if (const auto* control = panel_.at(x, y)) {
        focus_ = control->id;
        press(consent, std::string(focus_));
    }
}

void ConsentBox::key(Consent& consent, SDL_Keycode key, bool repeat) {
    if (!consent.visible()) return;
    focused(consent);
    const auto& controls = panel_.controls;
    if (controls.empty()) return; // not on screen yet: the player cannot have meant it
    const auto at = std::ranges::find(controls, focus_, &login_ui::Panel::Control::id);
    const int count = int(controls.size()), now = at == controls.end() ? 0 : int(at - controls.begin());
    const auto move = [&](int step) { focus_ = controls[std::size_t((now + step + count) % count)].id; };
    if (key == SDLK_TAB || key == SDLK_RIGHT || key == SDLK_DOWN) move(1);
    else if (key == SDLK_LEFT || key == SDLK_UP) move(-1);
    else if (repeat) return; // a key held down since before the box
    else if (key == SDLK_SPACE || key == SDLK_RETURN || key == SDLK_KP_ENTER) press(consent, std::string(focus_));
    else if (key == SDLK_ESCAPE) consent.refuse();
}

} // namespace client::plugins
