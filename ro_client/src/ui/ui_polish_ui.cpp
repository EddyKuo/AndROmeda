// ui-polish pieces that draw (BasicInfoMenu) or touch ui.hpp; the rest of
// ui_polish.hpp is in ui_polish.cpp (also linked by ro_ui_polish_test).
#include "ui/ui_polish.hpp"

#include <array>
#include <utility>

namespace ui_polish {

void install_hint_filter(const KeyBindings* bindings) {
    if (!bindings) {
        ui::set_hint_filter({});
        return;
    }
    ui::set_hint_filter([bindings](const std::string& hint) { return translate_hint(hint, *bindings); });
}

} // namespace ui_polish

namespace {
struct MenuButton {
    const char* label;
    const char* control;
};
// BasicInfoV5.html .buttons in order (ids info .. repute), the names this
// client uses for the windows, and the ShortCutControls.js entry of the
// windows main.cpp toggles by key.
constexpr std::array<MenuButton, BasicInfoMenu::count> menu_buttons{{
    {"能力", "WinStats"},
    {"裝備", "Equipment"},
    {"背包", "Inventory"},
    {"技能", "SkillList"},
    {"隊伍", "Party"},
    {"公會", "Guild"},
    {"任務", ""},
    {"地圖", ""},
    {"導航", ""},
    {"選單", ""},
    {"銀行", ""},
    {"郵件", ""},
    {"成就", ""},
    {"簽到", ""},
    {"聲望", ""},
}};
constexpr int per_row = 8, bw = 29, bh = 20, gap = 1;
} // namespace

const char* BasicInfoMenu::label(int button) { return menu_buttons[std::size_t(button)].label; }
const char* BasicInfoMenu::control(int button) { return menu_buttons[std::size_t(button)].control; }

void BasicInfoMenu::refresh(const TextRenderer& text, float x, float y, int w, int h) {
    panel.place.visible = true;
    panel.place.x = x;
    panel.place.y = y + float(h) + 2;
    if (drawn_open_ == open && drawn_w_ == w && panel.width()) return;
    drawn_open_ = open;
    drawn_w_ = w;
    using namespace ui;
    // No title bar: begin() draws one, so draw on a blank canvas instead.
    const int rows = open ? (count + 1 + per_row - 1) / per_row : 1;
    const int ph = rows * (bh + gap) + 3;
    auto& out = panel.begin(text, w, ph, "", "");
    ui::canvas(out, w, ph, ui::panel); // dpi-scale
    frame(out, 0, 0, w, ph, border);
    // begin() also registered its close box (action Panel::close); the
    // buttons come later, so hot_at finds them first, and GameWindows ignores
    // the close action here.
    const auto at = [&](int i) { return std::pair{2 + (i % per_row) * (bw + gap), 2 + (i / per_row) * (bh + gap)}; };
    if (open) {
        for (int i = 0; i < count; ++i) {
            const auto [bx, by] = at(i);
            panel.button(text, bx, by, bw, bh, label(i), press, i);
        }
    }
    const auto [fx, fy] = at(open ? count : 0);
    panel.button(text, fx, fy, open ? bw : w - 4, bh, open ? "收合" : "選單 ▼", fold);
}
