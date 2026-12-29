// plugins: every operation a plugin asked for, with exactly one outcome each (261 §5, 266 §7). It survives
// plugin restarts and character select, so an answer that got lost is looked up instead of sent again.
// Pure logic: it never touches the game.
#pragma once

#include "game_api/game_port.hpp"
#include "plugins/plugin_actions.hpp"

#include <cstdint>
#include <list>
#include <map>
#include <string>
#include <vector>

namespace client::plugins {

struct Epochs { // 266 §4
    std::uint64_t generation = 0, session = 0, map = 0, control = 0, profile = 0, access = 0;
    bool operator==(const Epochs&) const = default;
};

enum class State { Queued, Approaching, Sent, Confirmed, Dispatched, NoOp, Rejected, Cancelled, TimedOut, Unknown };
const char* name(State state);
bool final_state(State state); // Unknown and TimedOut are not: they keep their lock

struct Ticket {
    std::string operation_id, plugin, character, note, reason;
    std::string meaning; // kind and arguments, to tell a retry from a different order
    const ActionSpec* spec = nullptr;
    game_api::Action action; // ticket_id, kind, args
    Epochs epochs;
    State state = State::Queued;
    double created_ms = 0, updated_ms = 0, expires_ms = 0, sent_ms = 0, next_poll_ms = 0, next_compare_ms = 0;
    std::int64_t price = 0; // set aside from the player's limits until it is settled
    std::int64_t reported = -1; // what the game says it has cost so far; -1: nothing said
    control::Json result;       // what the game said of the end (266 §15); null: nothing
    std::uint64_t session_serial = 0; // the game session it was sent in
    Belongings before;
    [[nodiscard]] bool open() const { return !final_state(state); }
    // Uses something up, or may: only one at a time, and an unknown end keeps its lock.
    [[nodiscard]] bool consumes() const { return spec->lane == Lane::consume || spends(*spec, action.args); }
    // Doing it twice by mistake costs more than a potion or a meal.
    [[nodiscard]] bool irreversible() const { return consumes() && spec->lock != Lock::item && spec->lock != Lock::feed; }
    [[nodiscard]] bool may_be_sent() const { return state == State::Sent || state == State::TimedOut || state == State::Unknown; }
};

class Ledger {
public:
    Ticket& add(Ticket ticket); // gives it its ticket id
    // Null for another plugin's or another character's.
    Ticket* by_operation(const std::string& character, const std::string& plugin, const std::string& operation_id);
    Ticket* by_id(const std::string& ticket_id);
    // Every state change goes through here; a final state never changes again. False: it was final already.
    bool settle(Ticket& ticket, State state, const std::string& reason, double now_ms);

    [[nodiscard]] std::list<Ticket>& all() { return tickets_; }
    [[nodiscard]] int count(const std::string& plugin) const;         // also the ended ones still kept
    [[nodiscard]] int open_count(const std::string& plugin) const;    // without Unknown
    [[nodiscard]] const Ticket* unsettled(const std::string& character, Lock lock) const; // what keeps this lock
    [[nodiscard]] const Ticket* consuming(const std::string& character) const;            // any consumption open or unknown
    [[nodiscard]] std::int64_t reserved(const std::string& character, const std::string& plugin) const;
    void forget_old(double now_ms, double keep_ms); // final ones, and only after keep_ms
    // Tickets settled or changed since the last call, for the plugins that own them.
    std::vector<std::string> take_changed();

    static control::Json summary(const Ticket& ticket, bool with_args);

private:
    std::list<Ticket> tickets_; // a list: references stay valid
    std::map<std::string, Ticket*> by_id_;
    std::map<std::string, Ticket*> by_operation_;
    std::vector<std::string> changed_;
    std::uint64_t next_ = 0;
};

} // namespace client::plugins
