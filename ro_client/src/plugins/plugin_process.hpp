// plugins: starts a plugin's program and ends it again (262 §2, §4). No shell is involved: the checked
// entry point runs directly, gets its connection details as one line on stdin (closed right after), and
// lives in a job object, so it and everything it starts end with kill() or with this client.
#pragma once

#include "plugins/plugin_types.hpp"

#include <filesystem>
#include <memory>
#include <string>
#include <string_view>
#include <vector>

namespace client::plugins {

// One line of JSON with a line feed: port, token, instanceId, pluginId, clientVersion, assetVersion.
// The same text goes to a child's stdin and into an attach file.
[[nodiscard]] std::string connect_line(const ConnectInfo& info);

// The arguments as CommandLineToArgvW splits them again; program is argv[0].
[[nodiscard]] std::string command_line(const std::string& program, const std::vector<std::string>& args);

// What the plugin prints goes to <log_folder>/<id>.log; an empty folder drops it.
[[nodiscard]] std::unique_ptr<Launcher> make_launcher(std::filesystem::path log_folder);

} // namespace client::plugins
