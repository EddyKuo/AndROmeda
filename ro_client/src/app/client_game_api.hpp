// app: ClientApp's side of the plugin host (261 §2): what the plugins see each frame, and which of the
// player's own acts end their automation. ClientApp has none without a host, and everything stays as it is.
#pragma once

#include "app/client_hands.hpp"
#include "app/player_input.hpp"
#include "app/plugin_session.hpp"

#include <cstdint>
#include <vector>

namespace client {

class ClientApp;

class GameApi {
public:
    GameApi(ClientApp& app, PluginSession& session);
    ~GameApi() { leave(); }
    GameApi(const GameApi&) = delete;
    GameApi& operator=(const GameApi&) = delete;

    // Before ClientApp's Online is replaced or destroyed.
    void leave();
    // Each frame after the packets and the windows took them, before any input: settles what was sent, then
    // lets the host answer and act.
    void pump();
    // Around run_control() and handle_events(): --control input counts as the player.
    void before_input();
    void after_input();
    // Each NPC dialog packet, after the dialog window took it.
    void note_dialog(const ro::protocol::NpcDialog& packet) {
        if (session_.active()) hands_.note_dialog(packet);
    }
    // The client's own companion AI and GPS keep still.
    [[nodiscard]] bool plugin_controls() const { return session_.controls(); }
    [[nodiscard]] game_api::PluginHost& host() { return session_.host(); }

private:
    [[nodiscard]] player_input::Hands look() const;
    void flush();

    ClientApp& app_;
    PluginSession& session_;
    ClientHands hands_;
    bool in_game_ = false, watching_input_ = false;
    player_input::Hands before_;
    std::vector<std::uint16_t> sent_;
};

} // namespace client
