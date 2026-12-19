// The command menu's table (command_table.hpp): every command is unique,
// starts lower-case, and a click sends commands without arguments and only
// fills in the chat box for those with one.
#include "windows/command_table.hpp"

#include <cstdlib>
#include <iostream>
#include <set>

int main() {
    int failures = 0;
    const auto require = [&](bool ok, const std::string& what) {
        if (!ok) std::cerr << "FAIL: " << what << '\n', ++failures;
    };
    std::set<std::string> seen;
    std::size_t total = 0;
    for (const auto& c : command_table::categories()) {
        require(!c.entries.empty(), "category " + c.name + " has commands");
        for (const auto& e : c.entries) {
            ++total;
            require(seen.insert(e.command).second, "unique: /" + e.command);
            require(!e.command.empty() && e.command[0] != '/', "no slash in the table: " + e.command);
            require(!e.label.empty(), "label for /" + e.command);
            require(e.needs_arg == !e.hint.empty(), "hint only for commands with an argument: /" + e.command);
            const auto p = command_table::pick(e);
            if (e.needs_arg) require(!p.send && p.text == "/" + e.command + " ", "filled in: /" + e.command);
            else require(p.send && p.text == "/" + e.command, "sent: /" + e.command);
        }
    }
    require(seen.contains("gps") && seen.contains("navi") && seen.contains("w"), "the main commands are listed");
    require(seen.contains("snap") && seen.contains("itemsnap"), "target-snap: /snap and /itemsnap are listed");
    require(total >= 40, "about every handled command is listed");
    if (failures) return EXIT_FAILURE;
    std::cout << "command_table_test: " << total << " commands, all passed\n";
    return EXIT_SUCCESS;
}
