#include "windows/command_menu.hpp"

#include "ui/ui.hpp"

#include <algorithm>

namespace {
constexpr int menu_w = 440, tab_w = 96, tab_h = 22, cell_w = 206, cell_h = 24, columns = 2;
} // namespace

void CommandMenu::refresh(const TextRenderer& text) {
    if (drawn_ == tab_ && panel.width()) return;
    drawn_ = tab_;
    const auto& cats = command_table::categories();
    std::size_t most = 0;
    for (const auto& c : cats) most = std::max(most, c.entries.size());
    const int rows = int((most + columns - 1) / columns);
    const int tabs_y = ui::title_h + 6, list_y = tabs_y + 2 * (tab_h + 4) + 4;
    const int h = list_y + rows * (cell_h + 4) + 8;
    panel.begin(text, menu_w, h, "指令", "/");
    const int per_row = (menu_w - 2 * ui::pad + 4) / (tab_w + 4);
    for (int i = 0; i < int(cats.size()); ++i) {
        const int x = ui::pad + (i % per_row) * (tab_w + 4), y = tabs_y + (i / per_row) * (tab_h + 4);
        panel.button(text, x, y, tab_w, tab_h, cats[std::size_t(i)].name, tab, i, true,
                     i == tab_);
    }
    const auto& list = cats[std::size_t(std::clamp(tab_, 0, int(cats.size()) - 1))].entries;
    for (int i = 0; i < int(list.size()); ++i) {
        const auto& e = list[std::size_t(i)];
        const int x = ui::pad + (i % columns) * (cell_w + 4), y = list_y + (i / columns) * (cell_h + 4);
        std::string label = "/" + e.command;
        if (!e.hint.empty()) label += " " + e.hint;
        label += "　" + e.label;
        panel.button(text, x, y, cell_w, cell_h, label, entry, i);
    }
}

std::optional<command_table::Pick> CommandMenu::on_hot(const ui::Hot& hot) {
    const auto& cats = command_table::categories();
    if (hot.action == tab) {
        tab_ = std::clamp(hot.arg, 0, int(cats.size()) - 1);
        return std::nullopt;
    }
    if (hot.action != entry) return std::nullopt;
    const auto& list = cats[std::size_t(tab_)].entries;
    if (hot.arg < 0 || hot.arg >= int(list.size())) return std::nullopt;
    return command_table::pick(list[std::size_t(hot.arg)]);
}
