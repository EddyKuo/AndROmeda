#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <string>

// Homunculus information (Alt+R), after roBrowserLegacy
// src/UI/Components/HomunInformations and Engine/MapEngine/Homun.js: name
// (changeable once), level, HP / SP / EXP bars, hunger, intimacy in words,
// battle stats and skill points; feed (msg 601) and delete (msg 356) ask
// first and send CZ_COMMAND_MER 1 / 2. The look is this project's own.
class HomunWindow {
public:
    enum Action { feed = 1, remove, rename_field, rename_ok, confirm_yes, confirm_no, skills }; // skills: GameWindows
    ui::Panel panel;
    HomunWindow() { panel.place = {false, 340, 300}; }

    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void submit(const WindowContext& ctx);
    void stop_typing();

private:
    std::string name_;
    bool typing_ = false;
    int confirm_ = 0;
    unsigned drawn_ = ~0u, state_ = 0;
};

// Mercenary information (Ctrl+R), after roBrowserLegacy
// src/UI/Components/MercenaryInformations and Engine/MapEngine/Mercenary.js:
// name, level, HP / SP, stats, faith, summons, kills and the contract's end;
// delete (msg 356) sends CZ_MER_COMMAND 2.
class MercWindow {
public:
    enum Action { remove = 1, confirm_yes, confirm_no, skills }; // skills: GameWindows
    ui::Panel panel;
    MercWindow() { panel.place = {false, 620, 300}; }

    void refresh(const WindowContext& ctx, std::uint32_t now_s);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);

private:
    bool confirm_ = false;
    unsigned drawn_ = ~0u, state_ = 0;
    std::uint32_t minute_ = 0;
};
