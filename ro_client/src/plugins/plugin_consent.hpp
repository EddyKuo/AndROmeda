// plugins: the player's consent to a plugin that was asked for on the command line but lacks permissions
// it requires. The plugin window exists only in the game, so the login screen shows this one
// (login/plugin_consent_box.hpp); without it a first `--plugin ID` run could not play from the login on.
//
// Only allow(), refuse() and toggle() change anything, and only the box calls them, for real mouse and
// keyboard events. Nothing here can be reached from the plugin protocol, --login-script or --control.
#pragma once

#include "game_api/host_api.hpp"
#include "plugins/plugin_types.hpp"

#include <functional>
#include <string>
#include <vector>

namespace client::plugins {

struct ConsentAsk {
    struct Permission {
        std::string name;
        bool on = false; // an optional one: its tick. Starts at what was saved; with nothing saved yet, on
                         // unless it is a high-risk one, which the player has to tick
    };
    std::string id, name, version, folder;
    std::vector<std::string> required;
    std::vector<Permission> optional;
};

// What to ask for: each requested plugin that is installed and lacks a required permission, once, in the
// order requested. `rows` are PluginHost::plugins() (granted permissions).
[[nodiscard]] std::vector<ConsentAsk> consent_asks(const std::vector<Manifest>& manifests,
                                                   const std::vector<game_api::PluginRow>& rows,
                                                   const std::vector<std::string>& requested);

class Consent {
public:
    // The host must outlive this. refused(id) tells an outside program that waits to be let in.
    Consent(std::vector<ConsentAsk> asks, game_api::PluginHost& host, std::function<void(const std::string&)> refused = {})
        : asks_(std::move(asks)), host_(&host), refused_(std::move(refused)) {}

    [[nodiscard]] bool visible() const { return !asks_.empty(); }
    [[nodiscard]] const ConsentAsk& ask() const { return asks_.front(); } // only while visible()

    void toggle(std::size_t optional_index);
    // Grants the required permissions and the ticked ones, takes back an unticked one that was saved, and
    // starts the plugin. The money limits are not touched: they stay 0 until the player sets them.
    void allow();
    // Grants nothing and is not asked again in this run; the plugin window can still do it later.
    void refuse();

private:
    std::vector<ConsentAsk> asks_;
    game_api::PluginHost* host_;
    std::function<void(const std::string&)> refused_;
};

} // namespace client::plugins
