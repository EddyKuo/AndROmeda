// game_api: what the client's main loop and windows need from the plugin host (262 §3, §4, §6).
// plugins/plugin_host implements it; the main loop and the plugin window only use this file.
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <memory>
#include <string>
#include <vector>

namespace client::game_api {

enum class Input { move, attack, skill, item, dialog, other }; // 266 §14 ManualTakeover.what

struct PluginRow { // one line of the plugin window
    std::string id, name, version, state, mode, last_error;
    std::vector<std::string> permissions;         // granted
    std::vector<std::string> wanted_permissions;  // asked for in the manifest
    bool controls = false;                        // holds the control lease
    int pending = 0;
    std::int64_t spent = 0;                       // zeny of this character counted against Limits::max_total, with what is on its way
    std::string awaiting;                         // summary of a profile waiting for the player, or empty
    std::string asked_id;                         // which question awaiting is: asked again, it has another one
};

// A cap of this much is none. Written and read back exactly (control_json.cpp prints whole numbers below 9e15).
inline constexpr std::int64_t unlimited_zeny = 1'000'000'000'000'000;

struct Limits { // the player's own caps, kept by the host (266 §7); 0 in max_*: nothing may be spent
    std::int64_t max_per_purchase = 0, max_total = 0, min_zeny_left = 0;
    bool operator==(const Limits&) const = default;
};

struct Panel { // ui.register_panel + ui.update_panel, already checked and size-limited
    std::string plugin_id, panel_id, title;
    std::uint64_t revision = 0;
    Json controls, rows;
};

struct SnapshotCost { // of every api.snapshot, api.poll_tick and api.page answered so far
    std::uint64_t replies = 0, whole = 0, bytes = 0; // whole: answers to api.snapshot
    double ms = 0;                                   // on the main thread: reading the game, comparing, writing
};

class PluginHost {
public:
    virtual ~PluginHost() = default;

    // Once a frame, before handle_events(): reads the game, answers requests, sends at most a few actions.
    virtual void pump(GamePort& game, double now_ms) = 0;
    // The player did something by hand this frame. Pauses every active plugin (263 §3).
    // Also without a lease: the plugins are told (held: false), so that a waiting one sees the player is still busy.
    virtual void player_acted(Input what) = 0;
    virtual void emergency_stop() = 0;
    virtual void shutdown() = 0; // leaving the program: plugin.shutdown, 1500 ms, then the job object

    [[nodiscard]] virtual std::vector<PluginRow> plugins() const = 0;
    virtual void start(const std::string& id) = 0;
    virtual void stop(const std::string& id) = 0;
    virtual void pause(const std::string& id) = 0;
    virtual void confirm_active(const std::string& id, bool accept) = 0; // the player's answer to awaiting
    virtual void set_permission(const std::string& id, const std::string& permission, bool on) = 0;
    [[nodiscard]] virtual Limits limits() const = 0;
    virtual void set_limits(const Limits& limits) = 0;
    // The settings file in which the player wrote permissions and limits (--plugin-policy): nothing in the
    // game shows or changes them. Empty: they are set in the plugin window.
    [[nodiscard]] virtual std::string settings_source() const { return {}; }

    [[nodiscard]] virtual std::vector<Panel> panels() const = 0;
    virtual void panel_control(const std::string& plugin_id, const std::string& panel_id, const std::string& control_id,
                               std::uint64_t revision, const std::string& value) = 0;
    [[nodiscard]] virtual Json overlay() const = 0; // marks for the current map, or null
    virtual bool local_command(const std::string& line) = 0; // true: a plugin command, not to be sent as chat
    // input.register_action default keys. by_hand: not a key sent through --control, which may not end a pause.
    virtual bool key_pressed(const std::string& key, bool by_hand) = 0;
    // The key the player has given the emergency stop: no plugin may have it, nor keep it. Every frame is fine.
    virtual void set_stop_key(const std::string&) {}
    [[nodiscard]] virtual SnapshotCost snapshot_cost() const { return {}; } // for --frame-log
};

} // namespace client::game_api
