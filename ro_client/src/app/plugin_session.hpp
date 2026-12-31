// app: the plugin host and the game it sees, kept for the whole run of the program (261 §2): main() makes
// one, the login screens and ClientApp take turns with it. Null in a run without plugins, and then nothing
// here is called. Main thread only.
#pragma once

#include "game_api/client_game_port.hpp"
#include "game_api/host_api.hpp"

#include <memory>

namespace client {

struct Options;
namespace plugins {
class Consent;
}

class PluginSession {
public:
    // Once, after discover(); null: this run has no plugins (plugins/make_plugin_host.hpp).
    [[nodiscard]] static std::unique_ptr<PluginSession> make(const Options& options);
    explicit PluginSession(std::unique_ptr<game_api::PluginHost> host, plugins::Consent* consent = nullptr);
    ~PluginSession(); // says goodbye to the plugins
    PluginSession(const PluginSession&) = delete;
    PluginSession& operator=(const PluginSession&) = delete;

    [[nodiscard]] game_api::PluginHost& host() { return *host_; }
    [[nodiscard]] game_api::ClientGamePort& game() { return game_; }
    [[nodiscard]] plugins::Consent* consent() { return consent_; } // the login screen's question

    // A plugin runs or is starting, or a window that one left open is still to be closed: only then is the game watched
    // and the player's input looked at.
    [[nodiscard]] bool active() const { return active_; }
    // One of them holds the control lease.
    [[nodiscard]] bool controls() const { return controls_; }

    // Once a frame. context: of the scene game() was told about just before. pump() also settles what is
    // open; read() first when the caller has something to do between the two.
    void read(const game_api::ReaderContext& context, double now_ms);
    void pump(double now_ms);
    // The player did something by hand: the plugin's automation ends in this frame.
    void player_acted(game_api::Input what);

    // One frame of the login screens.
    void login_frame(const game_api::LoginView& view, game_api::LoginDriver& driver, double now_ms);

    // The account the login screens used last came from a plugin: it is not remembered as the player's.
    bool plugin_account = false;

private:
    void look();

    game_api::ClientGamePort game_; // the host uses it until it is gone
    std::unique_ptr<game_api::PluginHost> host_;
    plugins::Consent* consent_ = nullptr;
    bool active_ = false, controls_ = false, watching_ = false;
};

} // namespace client
