#include "app/plugin_session.hpp"

#include "app/client_options.hpp"
#include "plugins/make_plugin_host.hpp"

#include <filesystem>
#include <iostream>
#include <utility>

namespace client {

std::unique_ptr<PluginSession> PluginSession::make(const Options& options) {
    auto host = plugins::make_plugin_host(options);
    if (!host) return nullptr;
    auto* consent = plugins::login_consent(host.get());
    auto out = std::make_unique<PluginSession>(std::move(host), consent);
    if (!options.appearance.empty()) {
        const std::filesystem::path table(reinterpret_cast<const char8_t*>(options.appearance.c_str()));
        const auto rows = out->game_.reader().load_catalog(table.parent_path() / "agent_catalog.tsv");
        if (!rows) std::cerr << "plugins: no agent_catalog.tsv beside " << options.appearance << ", so they cannot look up any name\n";
        else if (options.trace) std::cerr << "agent_catalog.tsv: " << rows << " rows\n";
    }
    return out;
}

PluginSession::PluginSession(std::unique_ptr<game_api::PluginHost> host, plugins::Consent* consent)
    : host_(std::move(host)), consent_(consent) {
    look();
}

PluginSession::~PluginSession() {
    game_.leave();
    host_->shutdown();
}

void PluginSession::look() {
    active_ = controls_ = false;
    for (const auto& row : host_->plugins()) {
        active_ = active_ || (row.state != "Disabled" && row.state != "Stopped" && row.state != "Faulted" && row.state != "Invalid");
        controls_ = controls_ || row.controls;
    }
    active_ = active_ || game_.runner().leaving();
}

void PluginSession::read(const game_api::ReaderContext& context, double now_ms) {
    auto& reader = game_.reader();
    if (!active_ && watching_) reader.detach(); // before the context changes: it takes its tap out of Online
    watching_ = active_;
    reader.set_context(context); // also without a plugin: the host lists this client's character and map
    if (!active_) return;
    reader.set_expected_map_change(game_.runner().expects_map_change());
    reader.update(now_ms);
    game_.runner().tick();
}

void PluginSession::pump(double now_ms) {
    host_->pump(game_, now_ms);
    look();
}

void PluginSession::player_acted(game_api::Input what) {
    game_.runner().stop_automation(false);
    host_->player_acted(what);
    look();
}

void PluginSession::login_frame(const game_api::LoginView& view, game_api::LoginDriver& driver, double now_ms) {
    game_.login(driver);
    game_api::ReaderContext context;
    context.login = &view;
    read(context, now_ms);
    pump(now_ms);
}

} // namespace client
