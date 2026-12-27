// plugins: reads and checks plugins/<id>/plugin.json (docs/2-dev/26-agent/262-client-plugin-platform.md §2).
// A bad file is reported with its reason and never keeps another plugin from loading.
#pragma once

#include "plugins/plugin_types.hpp"

#include <filesystem>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

namespace client::plugins {

// The client API this host speaks (266 §1 clientApi). A manifest asks for major and at least min_minor.
inline constexpr int client_api_major = 1, client_api_minor = 0;

inline constexpr std::size_t max_manifest_bytes = 64 * 1024, max_plugins = 32, max_args = 32, max_arg_bytes = 1024;

// Every permission a manifest may name (262 §3). Anything else makes the manifest invalid.
[[nodiscard]] const std::vector<std::string>& known_permissions();
[[nodiscard]] bool is_known_permission(std::string_view name);

// "ro-agent": 1..32 of a-z 0-9 and inner '-', and no Windows device name (it names folders and files).
[[nodiscard]] bool valid_plugin_id(std::string_view id);

// The text of a plugin.json whose folder is `folder`. The entry point must be an existing .exe inside
// the folder once links are followed. Nothing with the reason in *error (shown to the player) on failure.
[[nodiscard]] std::optional<Manifest> parse_manifest(std::string_view text, const std::filesystem::path& folder,
                                                     std::string* error);
// Reads folder/plugin.json. The folder's name must be the plugin's id.
[[nodiscard]] std::optional<Manifest> load_manifest(const std::filesystem::path& folder, std::string* error);

struct BadPlugin {
    std::string folder; // its name, UTF-8
    std::string reason;
};
struct ManifestScan {
    std::vector<Manifest> manifests; // by id
    std::vector<BadPlugin> bad;
};
// Every sub-folder of root that holds a plugin.json; a missing root is an empty scan.
[[nodiscard]] ManifestScan scan_plugins(const std::filesystem::path& root);

} // namespace client::plugins
