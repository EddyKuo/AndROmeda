// game_api: the seam between the plugin host and the game (docs/2-dev/26-agent/261-client-game-api.md,
// field names and action kinds in 266 §13-§15). The host core (protocol, permissions, epochs, tickets,
// lease, limits) only sees GamePort; the client implements it over Online / World / Gps, tests with a
// fake. Everything here runs on the game's main thread. No SDL, GL or socket types.
#pragma once

#include "control/control_json.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <string>
#include <vector>

namespace client::game_api {

using control::Json;

// One section of 266 §13. Keyed sections fill records, the others value.
struct Section {
    bool keyed = false;
    Json value;                          // !keyed: an object
    std::map<std::string, Json> records; // keyed: key -> object
};

// One event of 266 §14 before the host numbers and filters it.
struct GameEvent {
    std::string type;
    std::string key; // empty: left out
    Json data;
    double at_ms = 0;
};

// An action the host has already checked for protocol, permission, epochs, lease, TTL and money limits.
struct Action {
    std::string ticket_id; // the host's own id, passed back in poll() and cancel()
    std::string kind;      // 266 §15
    Json args;
};

enum class Verdict {
    refused,    // nothing was sent; reason says why (error or ticket Rejected)
    no_op,      // already so; nothing was sent
    dispatched, // sent, or a client-side approach that will send has begun; poll() follows it
    done,       // fire and forget: sent, nothing to wait for
};
struct Started {
    Verdict verdict = Verdict::refused;
    std::string reason;
};

enum class Progress { waiting, confirmed, rejected, cancelled, unknown };
struct Polled {
    Progress progress = Progress::waiting;
    std::string reason; // waiting: "Approaching" while the main request is not sent yet, else empty (sent)
    Json result; // optional evidence: {"spent": zeny, "delta": n, ...}
};

// What a purchase, repair or paid trip would cost, asked before dispatch for the player's limits.
struct Price {
    bool known = false;
    std::int64_t zeny = 0;
};

class GamePort {
public:
    virtual ~GamePort() = default;

    // Which sections, action kinds and query methods this build can serve now or later in the session.
    // A name missing here is Unsupported, never an empty answer.
    [[nodiscard]] virtual std::vector<std::string> sections() const = 0;
    [[nodiscard]] virtual std::vector<std::string> actions() const = 0;
    [[nodiscard]] virtual std::vector<std::string> queries() const = 0;

    // The scene, the map-server session and the loaded map. Each value changes when a new one begins
    // (login, reconnect, character select, map change, map reload); the host turns changes into epochs.
    [[nodiscard]] virtual std::uint64_t session_serial() const = 0;
    [[nodiscard]] virtual std::uint64_t map_serial() const = 0;
    // Server, account and character as one stable text, for keeping one character's tickets and spending
    // apart from another's. Host internal, never sent to a plugin. Empty: no character in the game yet.
    [[nodiscard]] virtual std::string character_key() const { return {}; }

    // Empty when the data is not there now (for example before the map is entered).
    [[nodiscard]] virtual std::optional<Section> section(const std::string& name) = 0;
    [[nodiscard]] virtual std::vector<GameEvent> take_events() = 0;

    [[nodiscard]] virtual Started check(const Action& action) = 0; // no side effect; same refusals as start
    [[nodiscard]] virtual Started start(const Action& action) = 0;
    [[nodiscard]] virtual Polled poll(const Action& action) = 0;
    // Stops what has not been sent yet and any approach the client would continue by itself.
    // True when nothing more will be sent for it.
    virtual bool cancel(const Action& action) = 0;
    // Takeover, lost lease, emergency stop, disconnect: ends every approach, repeat attack and navigation
    // a plugin began. Never undoes what the server already has. close_windows: unless the player took over, what
    // the server holds open for the plugin is closed as well, once no payment is under way.
    virtual void stop_automation(bool close_windows) = 0;

    [[nodiscard]] virtual Price price_of(const Action& action) = 0;
    [[nodiscard]] virtual std::int64_t zeny() const = 0;

    // query.* methods of 266 §16. Sets error to a 266 §10 code (code, then ": detail") on failure.
    [[nodiscard]] virtual Json query(const std::string& method, const Json& params, std::string& error) = 0;
    // session.login, session.select_server, session.submit_pin, char.select, char.create.
    [[nodiscard]] virtual Json login_call(const std::string& method, const Json& params, std::string& error) = 0;
};

} // namespace client::game_api
