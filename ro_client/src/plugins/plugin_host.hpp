// plugins: the host core (262, 266). It owns the plugin connections, the epochs, the control lease, the
// tickets and the player's limits, and sees the world only through GamePort, Launcher and the interfaces
// below. The wrapper that knows files and windows (make_plugin_host.cpp) fills HostSetup.
//
// Calls: everything on the main thread. pump() once a frame before handle_events(). The GamePort given to
// pump() is kept until the next pump() because player_acted(), emergency_stop(), pause(), stop() and
// set_permission() must stop the game's automation in the same frame; call forget_game() before
// destroying it earlier than that.
//
// No socket is opened before the first plugin is started or offered for attaching.
#pragma once

#include "game_api/host_api.hpp"
#include "plugins/plugin_types.hpp"

#include <cstdint>
#include <filesystem>
#include <functional>
#include <map>
#include <memory>
#include <set>
#include <string>
#include <vector>

namespace client::plugins {

struct HostSettings {
    // Plugin id to what the player allows. A plugin whose required permissions are not all here does not
    // start; an optional one missing here only turns that feature off.
    std::map<std::string, std::set<std::string>> granted;
    game_api::Limits limits;
    // Zeny already counted against limits.max_total, by an opaque key (plugin and character, hashed).
    // Must be kept with limits: a restart must not refill the budget. Only set_limits() starts it again.
    std::map<std::string, std::int64_t> spent;
};

class SettingsStore {
public:
    virtual ~SettingsStore() = default;
    virtual HostSettings load() = 0;                     // once, in the host's constructor
    virtual void save(const HostSettings& settings) = 0; // after set_permission, set_limits, and whenever a payment is sent or settled
};

// Where a program that is not started by the client finds its connection (266 §1).
class HostFiles {
public:
    virtual ~HostFiles() = default;
    // The attach slot is free: info carries a new single-use token. Called again after each connection ends.
    virtual bool offer(const ConnectInfo& info, std::string& error) = 0;
    virtual void withdraw() = 0; // the token was used, or the host is closing
};

class Transport; // plugin_ipc_server.hpp

struct HostSetup {
    std::vector<Manifest> manifests; // already checked, unique ids
    // These three outlive the host. files and store may be null (no attaching, nothing kept).
    Launcher* launcher = nullptr;
    HostFiles* files = nullptr;
    SettingsStore* store = nullptr;

    std::vector<std::string> start_ids; // started at the first pump
    std::string attach_id;              // waits for an outside program instead of being launched
    std::string attach_token;           // for the first offer; empty: the host makes one, as it does for every later one
    std::set<std::string> allow_active; // --plugin-allow-active: observe -> active without the in-game question, until an emergency stop

    std::string instance_id, client_version, asset_version; // asset_version is also the catalogVersion
    std::string settings_source; // where the player writes permissions and limits, for last_error; empty: the plugin window
    bool read_only_storage = false;
    std::filesystem::path storage_root; // <root>/<id>/config and /state are named in the handshake (store.own)
    // Command names and keys the client keeps for itself, besides plugin, gps, navi, sky, weather, Ctrl+Shift+F12 and set_stop_key().
    std::vector<std::string> reserved_commands, reserved_keys;
    std::function<void(const std::string&)> log; // no token, password, PIN or chat ever goes here
    std::function<std::string(const std::string&)> permission_label; // for last_error; empty: the raw name

    struct Tuning { // 266 and 262 values; tests make them small
        std::size_t request_bytes = 65536, response_bytes = 1048576;
        int max_pending = 16, max_batch = 128;
        double max_wait_ms = 100, lease_ms = 3000, dedup_ms = 600000;
        double handshake_ms = 15000; // a packed Python program needs several seconds for its first start
        double page_ms = 5000, grace_ms = 1500, confirm_ms = 120000;
        int actions_per_frame = 1; // 261 §2
    } tuning;
    std::shared_ptr<Transport> transport; // tests only; null: the loopback socket server
};

class Host : public game_api::PluginHost {
public:
    virtual void forget_game() = 0;                       // the GamePort of the last pump is going away
    // The player asked to wait for an outside program for this plugin, as HostSetup::attach_id does from the
    // start. The row says Waiting until it connects; stop(id) ends it. Refused with last_error.
    // Other limits for the budget that is running (--plugin-policy): what was spent stays counted, unlike with
    // set_limits(), which is the player's own click on a new budget.
    virtual void replace_limits(const game_api::Limits& limits) = 0;
    virtual void offer_attach(const std::string& id) = 0;
    virtual void start_own(const std::string& id) = 0; // start(), no longer waiting for an outside program
    [[nodiscard]] virtual std::uint16_t port() const = 0; // 0: not listening
    [[nodiscard]] virtual bool connected(const std::string& id) const = 0;
};

// What the calls of game_api::PluginHost return and accept here:
// - PluginRow.state: Disabled, Spawning, Handshaking, Waiting (for an outside program), Active, Paused, Quiescing, Stopped, Faulted.
//   last_error is Traditional Chinese for the plugin window.
// - start(): also ends a pause (the plugin is told: Resumed) and clears the crash count. pause(): takes the lease and refuses a new one
//   until start(). set_limits() and replace_limits() end a pause that was made for the limits once there is room again. stop(): plugin.shutdown, then the job object after 1500 ms.
// - confirm_active(accept) also releases the locks of trades whose result could not be found out; the
//   awaiting text says how many there are.
// - Panel.controls: [{id,type,label,options?}], rows as in 266 §16. panel_control value: "true"/"false" for a
//   toggle, the option text for a select, "" for a button.
// - overlay(): an array of the marks of 266 §16 for the current map, or null.
// - key_pressed(): "Ctrl+Alt+Shift+Key" text, compared without case. The action id "toggle" is a plugin's start and
//   pause key: pressed by the player's own hand while the host has the plugin paused, it is a start() and is not
//   told as HotkeyTriggered.
// - player_acted(): every plugin is told ManualTakeover {what, held}. held true: a lease was taken away. held false:
//   nobody had one; at most once a second, and nothing else changes.
// - local_command(): once a name was registered it stays a plugin command for the whole run, also while the
//   plugin is gone, so it never leaks into chat.
std::unique_ptr<Host> make_host(HostSetup setup);

} // namespace client::plugins
