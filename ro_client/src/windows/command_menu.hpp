#pragma once

#include "render/text.hpp"
#include "ui/ui_panel.hpp"
#include "windows/command_table.hpp"

#include <optional>

// The command menu: the 指令 button left of the minimap opens it (the user
// asked for the "/" commands on a button). Category tabs on top, one button
// per command; a command without arguments runs at once, one that needs a
// name or text goes into the chat box for the player to finish
// (command_table::pick). The look is this project's own.
class CommandMenu {
public:
    enum Action { tab = 1, entry };
    ui::Panel panel;
    CommandMenu() { panel.place = {false, 300, 120}; }
    void refresh(const TextRenderer& text);
    std::optional<command_table::Pick> on_hot(const ui::Hot& hot);

private:
    int tab_ = 0, drawn_ = -1;
};
