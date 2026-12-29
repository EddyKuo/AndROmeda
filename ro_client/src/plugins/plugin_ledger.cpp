#include "plugins/plugin_ledger.hpp"

#include <algorithm>
#include <cmath>
#include <utility>

namespace client::plugins {

namespace {
std::string operation_key(const std::string& character, const std::string& plugin, const std::string& operation_id) {
    return plugin + '\n' + operation_id + '\n' + character;
}
bool holds(const Ticket& t) { return t.open() && t.consumes(); } // a free navigation cannot lose anything
} // namespace

const char* name(State state) {
    switch (state) {
    case State::Queued: return "Queued";
    case State::Approaching: return "Approaching";
    case State::Sent: return "Sent";
    case State::Confirmed: return "Confirmed";
    case State::Dispatched: return "Dispatched";
    case State::NoOp: return "NoOp";
    case State::Rejected: return "Rejected";
    case State::Cancelled: return "Cancelled";
    case State::TimedOut: return "TimedOut";
    case State::Unknown: return "Unknown";
    }
    return "Unknown";
}

bool final_state(State s) {
    return s == State::Confirmed || s == State::Dispatched || s == State::NoOp || s == State::Rejected || s == State::Cancelled;
}

Ticket& Ledger::add(Ticket ticket) {
    ticket.action.ticket_id = "t" + std::to_string(++next_);
    auto& kept = tickets_.emplace_back(std::move(ticket));
    by_id_[kept.action.ticket_id] = &kept;
    by_operation_[operation_key(kept.character, kept.plugin, kept.operation_id)] = &kept;
    changed_.push_back(kept.action.ticket_id);
    return kept;
}

Ticket* Ledger::by_operation(const std::string& character, const std::string& plugin, const std::string& operation_id) {
    const auto it = by_operation_.find(operation_key(character, plugin, operation_id));
    return it == by_operation_.end() ? nullptr : it->second;
}

Ticket* Ledger::by_id(const std::string& ticket_id) {
    const auto it = by_id_.find(ticket_id);
    return it == by_id_.end() ? nullptr : it->second;
}

bool Ledger::settle(Ticket& t, State state, const std::string& reason, double now_ms) {
    if (final_state(t.state)) return false;
    if (t.state == state && t.reason == reason) return true;
    t.state = state;
    t.reason = reason;
    t.updated_ms = now_ms;
    changed_.push_back(t.action.ticket_id);
    return true;
}

int Ledger::count(const std::string& plugin) const {
    return int(std::count_if(tickets_.begin(), tickets_.end(), [&](const Ticket& t) { return t.plugin == plugin; }));
}

int Ledger::open_count(const std::string& plugin) const {
    return int(std::count_if(tickets_.begin(), tickets_.end(), [&](const Ticket& t) { return t.plugin == plugin && t.open() && t.state != State::Unknown; }));
}

const Ticket* Ledger::unsettled(const std::string& character, Lock lock) const {
    if (lock == Lock::none) return nullptr;
    for (const auto& t : tickets_) {
        if (holds(t) && t.character == character && t.spec->lock == lock && (t.state == State::Unknown || t.state == State::TimedOut)) return &t;
    }
    return nullptr;
}

const Ticket* Ledger::consuming(const std::string& character) const {
    for (const auto& t : tickets_) {
        if (holds(t) && t.character == character) return &t;
    }
    return nullptr;
}

std::int64_t Ledger::reserved(const std::string& character, const std::string& plugin) const {
    std::int64_t sum = 0;
    for (const auto& t : tickets_) {
        if (t.open() && t.character == character && t.plugin == plugin) sum += t.price;
    }
    return sum;
}

void Ledger::forget_old(double now_ms, double keep_ms) {
    for (auto it = tickets_.begin(); it != tickets_.end();) {
        if (it->open() || now_ms - it->updated_ms <= keep_ms) {
            ++it;
            continue;
        }
        by_id_.erase(it->action.ticket_id);
        by_operation_.erase(operation_key(it->character, it->plugin, it->operation_id));
        it = tickets_.erase(it);
    }
}

std::vector<std::string> Ledger::take_changed() { return std::exchange(changed_, {}); }

control::Json Ledger::summary(const Ticket& t, bool with_args) {
    control::Json out;
    out.set("operationId", t.operation_id).set("ticketId", t.action.ticket_id).set("kind", t.action.kind).set("state", name(t.state));
    if (with_args) out.set("args", t.action.args);
    out.set("reason", t.reason.empty() ? control::Json() : control::Json(t.reason));
    if (with_args && t.result.is_object() && !t.result.as_object().empty()) out.set("result", t.result);
    out.set("createdMs", std::floor(t.created_ms)).set("updatedMs", std::floor(t.updated_ms)).set("expiresMs", std::floor(t.expires_ms));
    return out;
}

} // namespace client::plugins
