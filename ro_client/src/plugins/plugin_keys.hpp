// plugins: key presses for the plugin host. client_events.cpp calls handle_key() first for every
// SDL_EVENT_KEY_DOWN, before KeyBindings::translate(), which drops combinations no shortcut has.
#pragma once

#include "app/key_bindings.hpp"
#include "game_api/host_api.hpp"

namespace client::plugins {

// The shortcut's name in the shortcut window: 緊急停止, Ctrl+Shift+F12 unless the player moved it.
inline constexpr const char* emergency_key = "PluginEmergencyStop";

// True when the press was for the host and the client must not use it: the emergency stop, always; a key a
// plugin registered, when nothing is being typed and the client has no use for it. Null host: false.
// by_hand: not a key sent through --control (PluginHost::key_pressed).
bool handle_key(game_api::PluginHost* host, const KeyBindings& bindings, SDL_Keycode key, SDL_Keymod mod, bool typing, bool by_hand);

} // namespace client::plugins
