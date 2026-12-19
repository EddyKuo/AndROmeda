#pragma once

#include "ui/ui_panel.hpp"
#include "ui/window_context.hpp"

#include <string>

// Pet information (Alt+J), after roBrowserLegacy
// src/UI/Components/PetInformations and Engine/MapEngine/Pet.js: name (can be
// changed once), level, hunger and intimacy in words, accessory; feed (after
// a confirmation, msg 601), performance, back to the egg and unequip the
// accessory send CZ_COMMAND_PET 1..4. The look is this project's own.
class PetWindow {
public:
    enum Action { feed = 1, perform, to_egg, unequip, rename_field, rename_ok, confirm_yes, confirm_no,
                  autofeed, evolve }; // autofeed / evolve: companion_windows.hpp (GameWindows opens evolve)
    ui::Panel panel;
    PetWindow() { panel.place = {false, 60, 300}; }

    void refresh(const WindowContext& ctx);
    void on_hot(const ui::Hot& hot, const WindowContext& ctx);
    // The name box takes typed text while focused.
    [[nodiscard]] bool typing() const { return typing_; }
    void type(const std::string& utf8);
    void backspace();
    void submit(const WindowContext& ctx);
    void stop_typing();

private:
    std::string name_;
    bool typing_ = false;
    int confirm_ = 0; // an Action waiting for yes / no
    unsigned drawn_ = ~0u, state_ = 0;
};

// roBrowserLegacy PetInformations.js setHunger / setIntimacy: the words
// shown for a value (msgstringtable 667..671 and 672..675).
std::string pet_hunger_text(const WindowData* data, int value);
std::string intimacy_text(const WindowData* data, int value);
