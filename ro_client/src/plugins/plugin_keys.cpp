#include "plugins/plugin_keys.hpp"

namespace client::plugins {

bool handle_key(game_api::PluginHost* host, const KeyBindings& bindings, SDL_Keycode key, SDL_Keymod mod, bool typing, bool by_hand) {
    if (!host) return false;
    const KeyCombo pressed{key, (mod & SDL_KMOD_ALT) != 0, (mod & SDL_KMOD_CTRL) != 0, (mod & SDL_KMOD_SHIFT) != 0};
    if (const auto stop = bindings.current(emergency_key); stop && stop->key && *stop == pressed) {
        host->emergency_stop();
        return true;
    }
    if (typing || bindings.match(pressed)) return false;
    // Enter, Escape, arrows and letters have fixed uses that are not in the shortcut list.
    const bool function_key = (key >= SDLK_F1 && key <= SDLK_F12) || (key >= SDLK_F13 && key <= SDLK_F24);
    if (!pressed.alt && !pressed.ctrl && !function_key) return false;
    return host->key_pressed(pressed.text(), by_hand);
}

} // namespace client::plugins
