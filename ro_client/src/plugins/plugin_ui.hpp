// plugins: what a plugin may put on the screen, checked and cleaned before the window code sees it
// (266 §11, §16; 262 §2.1). Pure logic.
#pragma once

#include "game_api/host_api.hpp"

#include <string>
#include <vector>

namespace client::plugins {

using control::Json;

// One line for the screen: control characters and line breaks become spaces, invisible direction marks
// go, and what is over max_bytes is cut at a character. UTF-8 in and out.
std::string clean_text(const std::string& text, std::size_t max_bytes);
bool plain_id(const std::string& id, std::size_t max_bytes = 64); // letters, digits, _ - . :

// Each returns what is wrong, or an empty string and the cleaned copy.
std::string check_panel(const Json& params, game_api::Panel& out);              // ui.register_panel
std::string check_rows(const Json& rows, const Json& controls, Json& out);      // ui.update_panel
// ui.update_panel: what the selects and toggles stand at now, {controlId: value}. Sets it in `controls`, or changes nothing.
std::string check_values(const Json& values, Json& controls);
std::string check_marks(const Json& marks, Json& out);                          // ui.publish_overlay
std::string check_control_value(const Json& controls, const std::string& control_id, const std::string& value);

// "/Agent" -> "agent"; empty when it cannot be a command name.
std::string command_name(const std::string& text);
struct CommandLine {
    std::string name;
    std::vector<std::string> args; // split at spaces, "double quotes" keep them
};
CommandLine split_command(const std::string& line); // name empty: not a slash command
// "ctrl + Shift+f9" -> "Ctrl+Shift+F9" in one fixed order; empty when it is not a key.
std::string key_text(const std::string& text);

} // namespace client::plugins
