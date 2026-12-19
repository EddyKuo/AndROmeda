#pragma once

#include <SDL3/SDL_keycode.h>

#include <optional>
#include <string>
#include <string_view>
#include <vector>

class Preferences;

// Customisable keyboard shortcuts, after roBrowserLegacy
// src/Preferences/ShortCutControls.js (each entry has `init` {key, alt, ctrl,
// shift} and `cust`, the user's binding or false) and
// src/Controls/BattleMode.js getKeyTable (the custom binding replaces the
// initial one). The game's key handlers (main.cpp, game_windows.cpp) test the
// initial combinations, so translate() turns a pressed custom combination into
// the initial one of its shortcut, and drops an initial combination whose
// shortcut was moved elsewhere.
struct KeyCombo {
    SDL_Keycode key = 0; // 0: not bound (ShortCutOption.js: Escape clears a binding, shown "N/A")
    bool alt = false, ctrl = false, shift = false;
    bool operator==(const KeyCombo&) const = default;
    // "Alt + E", "Ctrl + Tab", "F1", "N/A".
    [[nodiscard]] std::string label() const;
    // The preferences form: "Alt+E", "" for not bound; parse() reads it back.
    [[nodiscard]] std::string text() const;
    [[nodiscard]] static std::optional<KeyCombo> parse(const std::string& text);
};

struct ShortcutDef {
    const char* name;  // ShortCutControls.js key (this client's own ones are marked in key_bindings.cpp)
    const char* label; // shown in the shortcut window
    KeyCombo init;
};

class KeyBindings {
public:
    [[nodiscard]] static const std::vector<ShortcutDef>& defs();

    KeyBindings();
    // cust, or init when there is none.
    [[nodiscard]] KeyCombo current(std::size_t i) const;
    // ui-polish: by ShortCutControls.js name ("Inventory", "F2_1", ...).
    [[nodiscard]] static std::optional<std::size_t> find(std::string_view name);
    [[nodiscard]] std::optional<KeyCombo> current(std::string_view name) const;
    [[nodiscard]] const std::optional<KeyCombo>& custom(std::size_t i) const { return custom_[i]; }
    // nullopt: back to init (ShortCutOption.js reset: cust = false).
    void set_custom(std::size_t i, std::optional<KeyCombo> combo);

    // The shortcut now on a combination (BattleMode.js: the last entry of
    // defs() wins when two share one).
    [[nodiscard]] std::optional<std::size_t> match(const KeyCombo& pressed) const;
    // A key press outside text input. Returns false when the key should be
    // ignored (an Alt / Ctrl combination no shortcut has, or the initial
    // combination of a shortcut that was moved); otherwise key / mod may have
    // been replaced by the initial combination of the shortcut bound to them,
    // whose index goes to *matched (hotkeys: shortcuts handled by name, e.g.
    // WorldMap and Macro10 that share Alt+0).
    bool translate(SDL_Keycode& key, SDL_Keymod& mod, std::optional<std::size_t>* matched = nullptr) const;

    // ShortCutControls.<name>=<combo> for each custom binding.
    void load(const Preferences& prefs);
    void store(Preferences& prefs) const;

private:
    std::vector<std::optional<KeyCombo>> custom_;
};
