#include "plugins/plugin_consent.hpp"

#include "plugins/plugin_permissions.hpp"
#include "plugins/private_file.hpp"

#include <algorithm>

namespace client::plugins {

std::vector<ConsentAsk> consent_asks(const std::vector<Manifest>& manifests, const std::vector<game_api::PluginRow>& rows,
                                     const std::vector<std::string>& requested) {
    std::vector<ConsentAsk> out;
    for (const auto& id : requested) {
        const auto manifest = std::ranges::find(manifests, id, &Manifest::id);
        if (manifest == manifests.end() || std::ranges::find(out, id, &ConsentAsk::id) != out.end()) continue;
        const auto row = std::ranges::find(rows, id, &game_api::PluginRow::id);
        const auto granted = [&](const std::string& name) {
            return row != rows.end() && std::ranges::find(row->permissions, name) != row->permissions.end();
        };
        if (std::ranges::all_of(manifest->permissions, granted)) continue;
        const bool first = row == rows.end() || row->permissions.empty();
        ConsentAsk ask{id, manifest->name, manifest->version, path_utf8(manifest->folder), manifest->permissions, {}};
        for (const auto& name : manifest->optional_permissions) ask.optional.push_back({name, first ? !high_risk(name) : granted(name)});
        out.push_back(std::move(ask));
    }
    return out;
}

void Consent::toggle(std::size_t optional_index) {
    if (!visible() || optional_index >= asks_.front().optional.size()) return;
    auto& on = asks_.front().optional[optional_index].on;
    on = !on;
}

void Consent::allow() {
    if (!visible()) return;
    const auto ask = std::move(asks_.front());
    asks_.erase(asks_.begin());
    // The optional ones first: once the last required one is there the plugin may start with all it was given.
    for (const auto& permission : ask.optional) host_->set_permission(ask.id, permission.name, permission.on);
    for (const auto& name : ask.required) host_->set_permission(ask.id, name, true);
    host_->start(ask.id);
}

void Consent::refuse() {
    if (!visible()) return;
    const auto id = asks_.front().id;
    asks_.erase(asks_.begin());
    if (refused_) refused_(id);
}

} // namespace client::plugins
