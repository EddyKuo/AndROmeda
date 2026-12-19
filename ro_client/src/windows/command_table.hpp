#pragma once

#include <string>
#include <vector>

// The "/" commands this client handles, grouped for the command menu (the
// 指令 button left of the minimap, command_menu.hpp). The list follows the
// handlers (ClientApp::send_typed, game_windows.cpp, social_windows.cpp,
// world_info_windows.cpp, equip_misc_windows.cpp, weather_command.cpp) and
// the help text of CommandHelp (settings_window.cpp). The grouping and the
// labels are this project's own.
namespace command_table {

struct Entry {
    std::string command; // without the slash: "navi"
    std::string label;   // what it does, shown on the button
    bool needs_arg = false; // takes a name / text: put in the chat box instead of sent
    std::string hint;    // the argument, shown on the button ("名字")
};

struct Category {
    std::string name;
    std::vector<Entry> entries;
};

const std::vector<Category>& categories();

// What a click does: send the line as typed, or put it in the chat box
// (ending with a space) for the player to finish.
struct Pick {
    std::string text;
    bool send = false;
};
Pick pick(const Entry& entry);

} // namespace command_table
