#include "plugins/plugin_host_core.hpp"

#include <algorithm>
#include <cstdio>

namespace client::plugins {

using game_api::Progress;
using game_api::Verdict;

namespace {

constexpr double reconcile_every_ms = 500, timed_out_ms = 1000;
// inference: how long after the last chance of an answer (only for what may be done twice, see
// Ticket::irreversible), and after a new session began, the bag and the money are taken as the server's
// final word. The server sends both whole on entering the map.
constexpr double late_answer_ms = 5000, session_settle_ms = 3000;
// inference: the same for things moved into or out of the storage or the cart, from when it was sent.
constexpr double moved_answer_ms = 15000;
// Every ticket is looked at in every frame and kept for ten minutes (dedup_ms): more than a dozen orders a
// second for that long is no way to play.
constexpr int max_kept = 8192;

bool dispatched(const Ticket& t) { return t.sent_ms > 0; }

} // namespace

bool HostCore::may_read(const Ticket& t, const Permissions& granted) const { return t.spec->read.empty() || granted.contains(t.spec->read); }

Json HostCore::pending(const Plugin& p) {
    Json list = Json(Json::Array{});
    const auto allowed = granted(p);
    for (const auto& t : ledger_.all()) {
        if (t.open() && t.plugin == p.manifest.id && t.character == character_) list.push(Ledger::summary(t, may_read(t, allowed)));
    }
    return Json(Json::Object{{"operations", list}});
}

void HostCore::report_changed() {
    for (const auto& id : ledger_.take_changed()) {
        const auto* t = ledger_.by_id(id);
        if (!t || t->character != character_) continue;
        const auto* p = find(t->plugin);
        const auto it = p ? conns_.find(p->conn) : conns_.end();
        if (it == conns_.end()) continue;
        auto& changed = it->second.changed;
        if (std::find(changed.begin(), changed.end(), id) == changed.end()) changed.push_back(id);
    }
}

std::string HostCore::spent_key(const std::string& plugin, const std::string& character) {
    std::uint64_t hash = 14695981039346656037ull; // FNV-1a: the file must not show the account
    for (const char c : character) hash = (hash ^ static_cast<unsigned char>(c)) * 1099511628211ull;
    char text[20];
    std::snprintf(text, sizeof text, "%016llx", static_cast<unsigned long long>(hash));
    return plugin + ":" + text;
}

// The one place where a ticket ends, so what was set aside for it is always booked or given back.
void HostCore::settle(Ticket& t, State state, const std::string& reason, const Json& evidence) {
    const bool told = evidence["spent"].is_number();
    if (told) t.reported = std::max<std::int64_t>(0, std::int64_t(evidence["spent"].as_number()));
    // Reconciling only shows that it was done, not how it ended.
    if (!final_state(t.state)) t.result = reason == "Reconciled" ? Json() : evidence;
    if (!ledger_.settle(t, state, reason, now_)) return;
    const auto reserved = t.price;
    if (!final_state(state)) { // Unknown, but part of it is known to be paid
        t.price = std::max(t.price, t.reported);
        if (t.price > reserved) save();
    } else {
        t.price = 0;
        std::int64_t spent = state == State::Confirmed || state == State::Dispatched ? reserved : 0;
        spent = told ? t.reported : std::max(spent, t.reported);
        if (spent > 0) settings_.spent[spent_key(t.plugin, t.character)] += spent;
        if (spent > 0 || (reserved > 0 && dispatched(t))) save();
        if (spent <= 0) return;
    }
    // Nobody could refuse this beforehand: a payment in a dialog has no price until it is made.
    if (t.reported > reserved) stop_overspender(t);
}

std::int64_t HostCore::used_up(const std::string& plugin, const std::string& character) const {
    const auto it = settings_.spent.find(spent_key(plugin, character));
    return (it == settings_.spent.end() ? 0 : it->second) + ledger_.reserved(character, plugin);
}

void HostCore::stop_overspender(const Ticket& paid) {
    const auto& plugin = paid.plugin;
    auto* p = find(plugin);
    if (!p || !game_ || p->phase != Phase::active || p->paused) return;
    const auto& l = settings_.limits;
    const auto total = used_up(plugin, paid.character);
    if (total <= l.max_total && game_->zeny() >= l.min_zeny_left) return;
    p->last_error = total > l.max_total ? "花費已超過你設定的累計上限，外掛已暫停。" : "身上的 Zeny 已低於你設定的最少留存，外掛已暫停。";
    if (!setup_.settings_source.empty()) p->last_error += "要改上限，請改「" + setup_.settings_source + "」，存檔後按「重載設定」。";
    log("plugin " + plugin + ": paused, over the spending limits");
    pause(plugin);
    p->overspent = true;
}

Json HostCore::lease_answer(const std::string& plugin) const {
    const auto& l = settings_.limits;
    // Told so that a payment in a dialog, which nobody can refuse beforehand, is not begun at all.
    const auto left = std::max<std::int64_t>(0, std::min(l.max_total - used_up(plugin, character_), game_->zeny() - ledger_.reserved(character_, plugin) - l.min_zeny_left));
    return Json(Json::Object{{"leaseMs", setup_.tuning.lease_ms}, {"payLeft", double(left)}, {"payOnce", double(std::min(left, l.max_per_purchase))}});
}

std::string HostCore::check_money(const Plugin& p, const game_api::Action& action, const ActionSpec& spec, std::int64_t& price) {
    price = 0;
    if (!spends(spec, action.args)) return "";
    const auto quote = game_->price_of(action);
    if (!quote.known || quote.zeny < 0) return "BudgetExceeded: the price is not known";
    if (quote.zeny > money_cap(action.args)) return "BudgetExceeded: it costs " + std::to_string(quote.zeny);
    if (quote.zeny == 0) return "";
    const auto& l = settings_.limits;
    const auto reserved = ledger_.reserved(character_, p.manifest.id);
    if (quote.zeny > l.max_per_purchase) return "BudgetExceeded: over the player's limit for one payment";
    if (used_up(p.manifest.id, character_) + quote.zeny > l.max_total) return "BudgetExceeded: over the player's limit in total";
    if (game_->zeny() - reserved - quote.zeny < l.min_zeny_left) return "BudgetExceeded: too little zeny would be left";
    price = quote.zeny;
    return "";
}

std::optional<Refusal> HostCore::check_epochs(const Plugin& p, Params params, bool required) const {
    const auto now = epochs(p);
    const std::pair<const char*, std::uint64_t> list[] = {{"generation", now.generation}, {"sessionEpoch", now.session}, {"mapEpoch", now.map},
                                                          {"profileEpoch", now.profile},  {"accessEpoch", now.access}};
    for (const auto& [name, value] : list) {
        if (!params.has(name) && !required) continue;
        if (!whole_number(params[name], 0, 9007199254740991.0)) return Refusal{"InvalidParams", std::string(name) + " is needed"};
        if (std::uint64_t(params[name].as_number()) != value) return Refusal{"StaleEpoch", std::string(name) + " is " + std::to_string(value)};
    }
    return std::nullopt;
}

std::optional<Refusal> HostCore::check_lanes(const ActionSpec& spec, const Json& args) const {
    const bool pays = spends(spec, args);
    for (const auto& t : const_cast<Ledger&>(ledger_).all()) {
        if (!t.open() || t.character != character_) continue;
        const bool lost = t.state == State::Unknown || t.state == State::TimedOut;
        const auto lane = t.spec->lane;
        const auto& id = t.action.ticket_id;
        // The dead cannot walk on: respawn is always possible.
        if (!lost && lane == Lane::navigate && spec.lane != Lane::none && spec.lane != Lane::consume && spec.kind != "respawn") {
            return Refusal{"OperationConflict", "navigation " + id + " owns movement and dialogs"};
        }
        if (!lost && lane == Lane::dialog && (spec.lane == Lane::dialog || spec.lane == Lane::navigate)) return Refusal{"OperationConflict", "dialog step " + id + " is still open"};
        if (!lost && lane == Lane::consume && (spec.lane == Lane::consume || pays)) return Refusal{"PendingReconciliation", "operation " + id + " is still open"};
        // Same kind of thing with an unknown end, or another payment under way: a new id must not get round it.
        if (t.consumes() && t.spec->lock == spec.lock && (spec.lane == Lane::consume || pays)) {
            return Refusal{"PendingReconciliation", "the result of " + id + " is not known"};
        }
    }
    return std::nullopt;
}

void HostCore::action_call(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params, double received_ms) {
    if (cmd == "action.submit" || cmd == "action.check") return submit(conn, p, request, params, received_ms, cmd == "action.check");
    if (cmd == "action.pending") return send(conn.id, request, pending(p));
    if (cmd != "action.lookup" && cmd != "action.cancel") return refuse(conn.id, request, {"Unsupported", "no such command"});
    auto* t = params.has("ticketId") ? ledger_.by_id(params["ticketId"].as_string()) : ledger_.by_operation(character_, p.manifest.id, params["operationId"].as_string());
    if (!t || t->plugin != p.manifest.id || t->character != character_) return refuse(conn.id, request, {"NotFound", "unknown operation"});
    if (cmd == "action.cancel") take_back(*t, "Cancelled");
    send(conn.id, request, Ledger::summary(*t, may_read(*t, granted(p))));
}

void HostCore::submit(Conn& conn, Plugin& p, std::uint64_t request, Params params, double received_ms, bool check_only) {
    const auto no = [&](const Refusal& why) { refuse(conn.id, request, why); };
    static const std::set<std::string> keys{"operationId", "generation", "sessionEpoch", "mapEpoch", "controlEpoch", "profileEpoch", "accessEpoch", "ttlMs", "kind", "args", "reason"};
    for (const auto& [key, value] : params.as_object()) {
        if (!keys.contains(key)) return no({"InvalidParams", "there is an unknown parameter"});
    }
    game_api::Action action{"", params["kind"].as_string(), params["args"]};
    const auto* spec = find_action(action.kind);
    const auto served = game_->actions();
    if (!spec || std::find(served.begin(), served.end(), action.kind) == served.end()) return no({"Unsupported", "this client cannot do that action"});
    const auto allowed = granted(p);
    if (!permitted(*spec, action.args, allowed)) return no({"Forbidden", action.kind + " is not permitted"});
    if (const auto why = check_args(*spec, action.args); !why.empty()) return no({"InvalidParams", why});
    // args shares nothing with the request from here on: check_args copied it when it changed it.

    if (check_only) {
        if (const auto why = check_epochs(p, params, false)) return no(*why);
        std::int64_t price = 0;
        std::string reason = check_money(p, action, *spec, price);
        bool ok = reason.empty();
        if (ok) {
            const auto started = game_->check(action);
            ok = started.verdict != Verdict::refused;
            reason = started.verdict == Verdict::no_op ? "NoOp" : started.reason;
        }
        return send(conn.id, request, Json(Json::Object{{"ok", ok}, {"reason", reason.empty() ? Json() : Json(reason)}}));
    }

    const auto& operation = params["operationId"].as_string();
    if (!plain_id(operation, 128)) return no({"InvalidParams", "operationId must be 1 to 128 letters, digits, _ - . :"});
    const auto answer = [&](const Ticket& t, bool duplicate) {
        Json out;
        out.set("operationId", t.operation_id).set("ticketId", t.action.ticket_id).set("state", name(t.state)).set("duplicate", duplicate);
        if (!t.reason.empty()) out.set("reason", t.reason);
        send(conn.id, request, out, false);
    };
    const auto meaning = action.kind + action.args.dump();
    if (const auto* before = ledger_.by_operation(character_, p.manifest.id, operation)) {
        if (before->meaning != meaning) return no({"OperationConflict", "this operationId was used for something else"});
        return answer(*before, true);
    }
    if (const auto why = check_epochs(p, params, true)) return no(*why);
    if (!whole_number(params["controlEpoch"], 0, 9007199254740991.0)) return no({"InvalidParams", "controlEpoch is needed"});
    if (!whole_number(params["ttlMs"], 1, 60000)) return no({"InvalidParams", "ttlMs must be 1 to 60000"});
    if (!params["reason"].is_null() && !params["reason"].is_string()) return no({"InvalidParams", "reason must be text"});
    if (!p.active) return no({"Forbidden", "the mode is observe"});
    if (lease_.plugin != p.manifest.id || std::uint64_t(params["controlEpoch"].as_number()) != control_epoch_) return no({"LeaseLost", "control has ended"});
    if (character_.empty()) return no({"StaleEpoch", "no character is in the game"});
    if (ledger_.open_count(p.manifest.id) >= setup_.tuning.max_pending) return no({"RateLimited", "too many open operations", 100});
    if (ledger_.count(p.manifest.id) >= max_kept) return no({"RateLimited", "too many operations in the last minutes", 1000});
    if (const auto why = check_lanes(*spec, action.args)) return no(*why);

    Ticket t;
    t.operation_id = operation;
    t.plugin = p.manifest.id;
    t.character = character_;
    t.note = clean_text(params["reason"].as_string(), 200);
    t.meaning = meaning;
    t.spec = spec;
    t.epochs = epochs(p);
    t.created_ms = t.updated_ms = received_ms;
    t.expires_ms = received_ms + params["ttlMs"].as_number();
    const auto too_dear = check_money(p, action, *spec, t.price);
    t.action = std::move(action);
    auto& kept = ledger_.add(std::move(t));
    if (!too_dear.empty()) settle(kept, State::Rejected, too_dear);
    answer(kept, false);
}

Belongings HostCore::belongings() {
    Belongings out;
    const auto& bag = section("bag");
    if (!bag) return out;
    out.known = true;
    out.zeny = game_->zeny();
    const auto count = [](const std::optional<game_api::Section>& from, std::map<std::int64_t, std::int64_t>& to) {
        if (!from) return;
        for (const auto& [key, item] : from->records) to[std::int64_t(item["itemId"].as_number())] += std::int64_t(item["amount"].as_number());
    };
    count(bag, out.bag);
    count(section("cart"), out.cart);
    return out;
}

// A newer order to go somewhere replaces the older one (266 §15 move_to). What the server already has of an
// attack or a skill stays open until it answers.
void HostCore::supersede_movement(const Ticket& by) {
    if (by.spec->lane != Lane::move && by.spec->lane != Lane::approach && by.spec->lane != Lane::navigate) return;
    for (auto& t : ledger_.all()) {
        if (&t == &by || !t.open() || !dispatched(t) || t.character != character_ || (t.spec->lane != Lane::move && t.spec->lane != Lane::approach)) continue;
        if (t.state == State::Unknown || t.state == State::TimedOut) continue;
        if (!take_back(t, "Superseded") && t.action.kind == "move_to") settle(t, State::Cancelled, "Superseded");
    }
}

void HostCore::dispatch() {
    int left = setup_.tuning.actions_per_frame;
    for (auto& t : ledger_.all()) {
        if (t.state != State::Queued) continue;
        auto* p = find(t.plugin);
        // Everything is checked again: the frame it was asked for in is not the frame it is sent in (266 §4).
        if (!p || !p->active || lease_.plugin != t.plugin) {
            settle(t, State::Cancelled, "LeaseLost");
            continue;
        }
        if (!(t.epochs == epochs(*p)) || !permitted(*t.spec, t.action.args, granted(*p))) {
            settle(t, State::Cancelled, "StaleEpoch");
            continue;
        }
        if (now_ > t.expires_ms) {
            settle(t, State::Cancelled, "Timeout");
            continue;
        }
        if (left <= 0) continue;
        --left;
        if (t.consumes()) t.before = belongings();
        supersede_movement(t);
        t.session_serial = session_serial_;
        const auto started = game_->start(t.action);
        switch (started.verdict) {
        case Verdict::refused: settle(t, State::Rejected, started.reason.empty() ? "Refused" : started.reason); break;
        case Verdict::no_op: settle(t, State::NoOp, started.reason); break;
        case Verdict::done: settle(t, State::Dispatched, started.reason); break;
        case Verdict::dispatched:
            t.sent_ms = std::max(now_, 1.0);
            t.expires_ms = now_ + t.spec->settle_ms;
            settle(t, State::Sent, "");
            if (t.price > 0) save();
            follow(t); // still walking there?
            break;
        }
    }
}

void HostCore::follow_tickets() {
    for (auto& t : ledger_.all()) {
        if (!t.open() || !dispatched(t)) continue;
        if (t.session_serial == session_serial_) follow(t);
        if (t.state == State::Unknown) reconcile(t);
    }
    for (auto& p : plugins_) {
        if (const auto it = p.candidates.find(p.awaiting); it != p.candidates.end() && now_ - it->second.at_ms > setup_.tuning.confirm_ms) {
            it->second.status = "rejected";
            p.awaiting.clear();
        }
        if (p.deferred.empty() || ledger_.consuming(character_)) continue;
        const auto it = p.candidates.find(std::exchange(p.deferred, {}));
        if (it != p.candidates.end()) commit(p, it->second);
    }
}

void HostCore::follow(Ticket& t) {
    const bool lost = t.state == State::Unknown || t.state == State::TimedOut;
    if (lost && now_ < t.next_poll_ms) return;
    const auto polled = game_->poll(t.action);
    switch (polled.progress) {
    case Progress::confirmed: return settle(t, State::Confirmed, polled.reason, polled.result);
    case Progress::rejected: return settle(t, State::Rejected, polled.reason.empty() ? "ServerRefused" : polled.reason, polled.result);
    case Progress::cancelled: return settle(t, State::Cancelled, polled.reason.empty() ? "Cancelled" : polled.reason, polled.result);
    case Progress::unknown:
        t.next_poll_ms = now_ + reconcile_every_ms;
        if (t.state != State::Unknown) settle(t, State::Unknown, polled.reason.empty() ? "Timeout" : polled.reason, polled.result);
        return;
    case Progress::waiting: break;
    }
    if (t.state == State::Unknown) {
        t.next_poll_ms = now_ + reconcile_every_ms;
        return;
    }
    if (t.state == State::TimedOut) { // looked at once more, and still nothing
        t.next_poll_ms = now_ + reconcile_every_ms;
        return settle(t, State::Unknown, "Timeout");
    }
    // The map is another one: a target or cell of the old map cannot be reached any more. The answer to
    // something used up still can come.
    const bool map_bound = t.spec->lane == Lane::approach || t.action.kind == "move_to";
    const bool left_map = map_bound && t.epochs.map != map_epoch_;
    if (!left_map && now_ <= t.expires_ms) {
        const auto state = polled.reason == "Approaching" && t.state != State::Sent ? State::Approaching : State::Sent;
        // Sent is the first state after start(); one that is only walking there goes back once.
        const bool first = t.state == State::Sent && polled.reason == "Approaching" && t.updated_ms == now_;
        return settle(t, first ? State::Approaching : state, "");
    }
    const std::string why = left_map ? "MapChanged" : "Timeout";
    if (take_back(t, why) || !t.open()) return;
    t.next_poll_ms = now_ + timed_out_ms;
    settle(t, left_map ? State::Unknown : State::TimedOut, why);
}

bool HostCore::take_back(Ticket& t, const std::string& reason) {
    if (!t.open()) return false;
    if (t.state == State::Queued) {
        settle(t, State::Cancelled, reason);
        return true;
    }
    if (!game_ || !dispatched(t) || t.session_serial != session_serial_ || t.state == State::Unknown || t.state == State::TimedOut) return false;
    const bool walking = t.state == State::Approaching;
    const bool stopped = game_->cancel(t.action);
    const auto polled = game_->poll(t.action);
    if (polled.progress == Progress::confirmed) settle(t, State::Confirmed, polled.reason, polled.result);
    else if (polled.progress == Progress::rejected) settle(t, State::Rejected, polled.reason.empty() ? "ServerRefused" : polled.reason, polled.result);
    else if (polled.progress == Progress::cancelled || (walking && stopped)) {
        settle(t, State::Cancelled, reason, polled.result);
        return true;
    }
    return false; // the server has it: the answer decides
}

void HostCore::cancel_unsent(const std::string& plugin, const std::string& reason) {
    for (auto& t : ledger_.all()) {
        if (t.open() && t.plugin == plugin) take_back(t, reason);
    }
}

// An Unknown ticket whose answer can no longer come: compare what the character has now with what it had
// before (261 §5 case 3).
void HostCore::reconcile(Ticket& t) {
    if (t.character != character_ || scene() != "map") return;
    if (const auto& s = section("session"); !s || (s->value["ready"].is_bool() && !s->value["ready"].as_bool()) || (s->value["connected"].is_bool() && !s->value["connected"].as_bool())) return;
    const bool same_session = t.session_serial == session_serial_;
    if (same_session ? now_ - t.updated_ms < late_answer_ms : now_ - session_since_ < session_settle_ms) return;
    if (now_ < t.next_compare_ms) return;
    t.next_compare_ms = now_ + reconcile_every_ms;
    const bool money = t.consumes() && t.spec->lock == Lock::money;
    const auto now = t.consumes() ? belongings() : Belongings{};
    const auto evidence = t.consumes() ? compare(*t.spec, t.action.args, t.before, now) : Evidence::none;
    if (evidence == Evidence::happened) {
        Json paid;
        if (spends(*t.spec, t.action.args) && t.price == 0) paid.set("spent", double(std::min(t.before.zeny - now.zeny, money_cap(t.action.args))));
        return settle(t, State::Confirmed, "Reconciled", paid);
    }
    // While the connection lasts the server may still answer, however late, and then a second order would be
    // one too many. Only a new session's state, or the player (confirm_active), ends it without evidence.
    // Not so for things moved between the bag, the storage and the cart: that costs nothing, a second order at worst
    // moves them once more, and a server that keeps quiet about what it does not take would end all trade for good.
    // A card is not moved: it never comes out again, and the game itself says when it was not taken (ActionRunner).
    const bool moves = t.spec->lock == Lock::storage && t.action.kind != "card_insert";
    const bool only_moved = moves && evidence == Evidence::nothing_changed && now_ - t.sent_ms >= moved_answer_ms;
    if (same_session && t.irreversible() && !only_moved) return;
    if (evidence == Evidence::nothing_changed) return settle(t, State::Rejected, "NoEffect");
    // Nothing can be lost by asking again for the others, and what the character has now is known; a payment
    // with mixed evidence waits for the player (confirm_active).
    if (!money) settle(t, State::Rejected, "NoEvidence");
}

} // namespace client::plugins
