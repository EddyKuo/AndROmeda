// plugins: puts the plugin platform together for the client (262 §2): the manifests beside the program,
// the Windows launcher, the files outside programs read, the player's saved permissions and limits, and
// the host core (plugin_host.hpp).
#pragma once

#include "game_api/host_api.hpp"
#include "plugins/plugin_consent.hpp"
#include "plugins/plugin_host.hpp"

#include <filesystem>
#include <functional>
#include <memory>

namespace client {
struct Options; // app/client_options.hpp
}

namespace client::plugins {

// Null when this run has no plugins: nothing installed and no plugin flag, --no-plugins, a test mode or
// offline (plugins_off, client_options.hpp). The client then behaves exactly as without the platform.
// Call it once, in main(), after the assets were discovered; it lives as long as the program.
[[nodiscard]] std::unique_ptr<game_api::PluginHost> make_plugin_host(const Options& options);

// The question for the login screen (login/plugin_consent_box.hpp), or null without a host.
[[nodiscard]] Consent* login_consent(game_api::PluginHost* host);

// For the tests: where things are, and the core.
struct HostPlaces {
    std::filesystem::path plugins;  // <id>/plugin.json
    std::filesystem::path root;     // logs, runtime/instances, the plugins' own folders; empty: no files
    std::filesystem::path settings; // empty: permissions and limits last for this run
};
[[nodiscard]] HostPlaces host_places(const Options& options);
using CoreFactory = std::function<std::unique_ptr<Host>(HostSetup)>;
[[nodiscard]] std::unique_ptr<game_api::PluginHost> make_plugin_host(const Options& options, const HostPlaces& places,
                                                                     const CoreFactory& core);

} // namespace client::plugins
