#pragma once

#include "app/key_bindings.hpp"
#include "ui/ui_panel.hpp"

#include <SDL3/SDL_keycode.h>

#include <optional>
#include <vector>

// Shortcut settings, after roBrowserLegacy src/UI/Components/ShortCutOption:
// click a shortcut's cell, press the new combination (Escape clears it,
// shown "N/A"); a combination already used elsewhere moves that shortcut to
// the old combination (tempMatch / onKeyDown); Apply stores the changes
// (applySettings -> ShortCutControls.save()), Reset puts every shortcut back
// to its initial key (resetKeysToDefault), Cancel drops the pending changes
// (cancelSettings). Opened from the settings window (Alt+O). The look is this
// project's own.
class ShortcutWindow {
public:
    enum Action { pick = 1, apply, reset, cancel };
    ui::Panel panel;
    ShortcutWindow() { panel.place = {false, 300, 100}; }

    void refresh(const TextRenderer& text, const KeyBindings& bindings);
    // Returns true when the bindings changed (Apply).
    bool on_hot(const ui::Hot& hot, KeyBindings& bindings);
    [[nodiscard]] bool capturing() const { return capturing_ >= 0; }
    // The key pressed while a cell waits for one (modifier keys alone wait on).
    void capture(SDL_Keycode key, SDL_Keymod mod, const KeyBindings& bindings);
    // Closing drops what was not applied.
    void discard();

private:
    // Pending state per shortcut: unset (no change), nullopt (back to the
    // initial key) or a custom combination.
    using Pending = std::optional<std::optional<KeyCombo>>;
    [[nodiscard]] KeyCombo effective(std::size_t i, const KeyBindings& bindings) const;
    std::vector<Pending> pending_ = std::vector<Pending>(KeyBindings::defs().size());
    int capturing_ = -1;
    bool dirty_ = true;
};
