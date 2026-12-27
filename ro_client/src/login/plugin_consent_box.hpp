// plugins: draws plugins::Consent over the login screens and takes the player's clicks and keys on it.
//
// For login_screen.cpp, while consent.visible():
//   - each frame, after the other panels: draw panel(...).image at (x, y). Do not add the panel to the
//     screen's own list, or --login-script and --control could click its buttons.
//   - give every SDL mouse press and key press to mouse_down() / key() and to nothing else.
//   - hold --user/--password and the automatic character choice back until it is answered.
#pragma once

#include "login/login_ui.hpp"
#include "plugins/plugin_consent.hpp"

#include <SDL3/SDL_keycode.h>

#include <optional>

namespace client::plugins {

class ConsentBox {
public:
    // Lays the box out for a width x height window (logical pixels) and remembers where its buttons are.
    [[nodiscard]] const login_ui::Panel& panel(const TextRenderer& text, const Consent& consent, int width, int height,
                                               std::optional<ui::Rect> mouse);
    // A left press at (x, y), from an SDL event only.
    void mouse_down(Consent& consent, int x, int y);
    // A key press, from an SDL event only. Tab and the arrows move, Space and Enter press, Escape refuses.
    // The focus starts on refuse, so that an Enter meant for the login form cannot allow anything.
    void key(Consent& consent, SDL_Keycode key, bool repeat);

private:
    void press(Consent& consent, const std::string& id);
    const std::string& focused(const Consent& consent);

    login_ui::Panel panel_;
    std::string focus_, shown_id_; // which plugin the focus and panel_ belong to
};

} // namespace client::plugins
