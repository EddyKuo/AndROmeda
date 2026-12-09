#include "ui/shortcut_window.hpp"

#include <iostream>

using namespace ui;

namespace {
// hotkeys: every ShortCutControls.js entry (84 rows) in four columns.
constexpr int rows_per_column = 22, row_h = 24, label_w = 112, cell_w = 108, column_gap = 12;
}

KeyCombo ShortcutWindow::effective(std::size_t i, const KeyBindings& bindings) const {
    if (pending_[i]) return *pending_[i] ? **pending_[i] : KeyBindings::defs()[i].init;
    return bindings.current(i);
}

void ShortcutWindow::refresh(const TextRenderer& text, const KeyBindings& bindings) {
    if (!dirty_ && panel.width()) return;
    dirty_ = false;
    const auto& defs = KeyBindings::defs();
    const int columns = int((defs.size() + rows_per_column - 1) / rows_per_column);
    const int w = 2 * pad + columns * (label_w + cell_w) + (columns - 1) * column_gap;
    const int h = title_h + 8 + rows_per_column * row_h + 30 + 36;
    panel.begin(text, w, h, "快捷鍵設定", "ShortCutOption");
    for (std::size_t i = 0; i < defs.size(); ++i) {
        const int col = int(i) / rows_per_column, row = int(i) % rows_per_column;
        const int x = pad + col * (label_w + cell_w + column_gap), y = title_h + 8 + row * row_h;
        const bool changed = pending_[i].has_value();
        panel.label(text, x, y + 3, defs[i].label, changed ? gold : white);
        const auto label = int(i) == capturing_ ? std::string("請按下按鍵…") : effective(i, bindings).label();
        panel.button(text, x + label_w, y, cell_w, row_h - 4, label, pick, int(i), true, int(i) == capturing_);
    }
    const int note_y = title_h + 8 + rows_per_column * row_h + 4;
    panel.label(text, pad, note_y, "點選右欄後按下新的組合鍵；Esc 清除（N/A）。黃字是尚未套用的變更。", dim, 12);
    const int by = h - 32, bw = 90;
    panel.button(text, w - pad - 3 * bw - 16, by, bw, 24, "套用", apply);
    panel.button(text, w - pad - 2 * bw - 8, by, bw, 24, "重設", reset);
    panel.button(text, w - pad - bw, by, bw, 24, "取消", cancel);
}

bool ShortcutWindow::on_hot(const Hot& hot, KeyBindings& bindings) {
    dirty_ = true;
    switch (hot.action) {
    case pick:
        // ShortCutOption.js: the clicked cell becomes "selected" and the next
        // key press is captured.
        capturing_ = capturing_ == hot.arg ? -1 : hot.arg;
        return false;
    case apply: {
        capturing_ = -1;
        bool changed = false;
        for (std::size_t i = 0; i < pending_.size(); ++i) {
            if (!pending_[i]) continue;
            bindings.set_custom(i, *pending_[i]);
            pending_[i].reset();
            changed = true;
        }
        if (changed) std::cerr << "shortcuts: applied\n";
        return changed;
    }
    case reset:
        capturing_ = -1;
        for (auto& p : pending_) p = std::optional<KeyCombo>{};
        return false;
    case cancel: discard(); return false;
    default: return false;
    }
}

void ShortcutWindow::capture(SDL_Keycode key, SDL_Keymod mod, const KeyBindings& bindings) {
    if (capturing_ < 0) return;
    switch (key) {
    case SDLK_LALT:
    case SDLK_RALT:
    case SDLK_LCTRL:
    case SDLK_RCTRL:
    case SDLK_LSHIFT:
    case SDLK_RSHIFT: return; // ShortCutOption.js ignores 16 / 17 / 18 alone
    // review client#37: the Windows / Command key alone is not taken either
    // (this client's own; ShortCutOption.js would take 91 / 92). Windows
    // opens the Start menu on it and the window loses the focus, so the
    // shortcut could not be used (推論).
    case SDLK_LGUI:
    case SDLK_RGUI: return;
    default: break;
    }
    const auto i = std::size_t(capturing_);
    capturing_ = -1;
    dirty_ = true;
    if (key == SDLK_ESCAPE) {
        pending_[i] = std::optional<KeyCombo>{KeyCombo{}};
        std::cerr << "shortcuts: " << KeyBindings::defs()[i].name << " cleared\n";
        return;
    }
    const KeyCombo combo{key, (mod & SDL_KMOD_ALT) != 0, (mod & SDL_KMOD_CTRL) != 0, (mod & SDL_KMOD_SHIFT) != 0};
    const auto old = effective(i, bindings);
    for (std::size_t j = 0; j < pending_.size(); ++j) {
        if (j != i && effective(j, bindings) == combo) {
            // tempMatch: the other shortcut takes this one's old combination.
            pending_[j] = std::optional<KeyCombo>{old};
            std::cerr << "shortcuts: " << KeyBindings::defs()[j].name << " -> " << old.label() << '\n';
        }
    }
    pending_[i] = std::optional<KeyCombo>{combo};
    std::cerr << "shortcuts: " << KeyBindings::defs()[i].name << " -> " << combo.label() << '\n';
}

void ShortcutWindow::discard() {
    capturing_ = -1;
    for (auto& p : pending_) p.reset();
    dirty_ = true;
}
