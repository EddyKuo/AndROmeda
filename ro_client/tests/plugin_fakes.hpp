// A made-up game, launcher and connection for the plugin host's tests.
#pragma once

#include "plugins/plugin_host.hpp"
#include "plugins/plugin_ipc_server.hpp"

#include <algorithm>
#include <cstdlib>
#include <functional>
#include <iostream>
#include <map>
#include <memory>
#include <optional>
#include <set>
#include <string>
#include <vector>

namespace fakes {

using client::control::Json;
using namespace client::plugins;
namespace api = client::game_api;

inline int failures = 0;
#define CHECK(cond)                                                                    \
    do {                                                                               \
        if (!(cond)) {                                                                 \
            std::cerr << __FILE__ << ':' << __LINE__ << ": CHECK(" #cond ") failed\n"; \
            ++fakes::failures;                                                         \
        }                                                                              \
    } while (false)

inline Json J(const std::string& text) {
    std::string error;
    auto out = Json::parse_strict(text, &error);
    if (!out) {
        std::cerr << "bad JSON in a test: " << text << ": " << error << '\n';
        std::abort();
    }
    return *out;
}

struct Game : api::GamePort {
    std::vector<std::string> section_names{"session", "login", "self", "status", "units", "ground_items", "bag", "cart", "skills", "party", "dialog", "shop", "storage", "nav"};
    std::vector<std::string> action_names{"move_to", "set_sitting", "attack", "stop_attack", "cast_unit", "use_item", "pick_up", "navigate", "cancel_navigation", "teleport",
                                          "respawn", "dialog_next", "dialog_choose", "shop_buy", "shop_sell", "repair", "storage_put", "storage_take"};
    std::uint64_t session = 1, map = 1;
    std::string character = "server/acc/char1";
    std::map<std::string, api::Section> data;
    std::map<std::string, int> reads;
    std::vector<api::GameEvent> events;
    std::vector<api::Action> started, cancelled;
    std::map<std::string, api::Polled> answers; // ticket id -> what poll() says; missing: waiting
    std::map<std::string, api::Started> verdicts; // kind -> what start() says; missing: dispatched
    bool cancel_works = true;                   // false: the server has it already
    int automation_stops = 0;
    bool closes_windows = false; // what the last stop asked for
    api::Price price{true, 100};
    std::int64_t money = 100000;
    std::vector<std::pair<std::string, std::string>> logins; // method, params as text
    std::string login_error, query_error;
    Json query_result = J(R"({"ok":1})");
    int query_calls = 0;

    Game() {
        value("session", R"({"scene":"map","connected":true,"ready":true,"map":"prontera","hasCart":true,"storage":{"open":false},"gmFrozen":false})");
        value("self", R"({"key":"1:1","name":"Eva","hp":240,"maxHp":300})");
        value("shop", R"({"open":true,"shopKey":"s1","sellRows":[{"index":2}]})");
        keyed("units", {{"50:79", R"({"x":8,"y":4})"}});
        keyed("bag", {{"2", R"({"index":2,"itemId":501,"amount":10})"}});
        keyed("cart", {});
        keyed("skills", {});
    }
    void value(const std::string& name, const std::string& text) { data[name] = {false, J(text), {}}; }
    void keyed(const std::string& name, const std::map<std::string, std::string>& records) {
        api::Section s{true, Json(), {}};
        for (const auto& [k, v] : records) s.records[k] = J(v);
        data[name] = s;
    }
    void event(const std::string& type, const std::string& key, const std::string& text = "{}") { events.push_back({type, key, J(text), 5.5}); }

    std::vector<std::string> sections() const override { return section_names; }
    std::vector<std::string> actions() const override { return action_names; }
    std::vector<std::string> queries() const override { return {"query.resolve_name", "query.catalog", "query.path", "query.los", "query.route"}; }
    std::uint64_t session_serial() const override { return session; }
    std::uint64_t map_serial() const override { return map; }
    std::string character_key() const override { return character; }
    std::optional<api::Section> section(const std::string& name) override {
        ++reads[name];
        const auto it = data.find(name);
        return it == data.end() ? std::nullopt : std::optional(it->second);
    }
    std::vector<api::GameEvent> take_events() override { return std::exchange(events, {}); }
    api::Started check(const api::Action& a) override {
        const auto it = verdicts.find(a.kind);
        return it == verdicts.end() ? api::Started{api::Verdict::dispatched, ""} : it->second;
    }
    api::Started start(const api::Action& a) override {
        started.push_back(a);
        return check(a);
    }
    api::Polled poll(const api::Action& a) override {
        const auto it = answers.find(a.ticket_id);
        return it == answers.end() ? api::Polled{} : it->second;
    }
    bool cancel(const api::Action& a) override {
        cancelled.push_back(a);
        if (cancel_works && !answers.contains(a.ticket_id)) answers[a.ticket_id] = {api::Progress::cancelled, "", Json()};
        return cancel_works;
    }
    void stop_automation(bool close_windows) override { ++automation_stops, closes_windows = close_windows; }
    api::Price price_of(const api::Action&) override { return price; }
    std::int64_t zeny() const override { return money; }
    Json query(const std::string&, const Json&, std::string& error) override {
        ++query_calls;
        error = query_error;
        return query_result;
    }
    Json login_call(const std::string& method, const Json& params, std::string& error) override {
        logins.emplace_back(method, params.dump());
        error = login_error;
        return {};
    }
};

struct ProcessState {
    bool alive = true, killed = false;
    int code = -1;
};
struct Program : Process {
    std::shared_ptr<ProcessState> state;
    explicit Program(std::shared_ptr<ProcessState> s) : state(std::move(s)) {}
    bool alive() const override { return state->alive; }
    int exit_code() const override { return state->alive ? -1 : state->code; }
    void kill() override {
        state->killed = true;
        state->alive = false;
        state->code = 1;
    }
};
struct Launch : Launcher {
    std::vector<ConnectInfo> infos;
    std::vector<std::shared_ptr<ProcessState>> programs;
    std::string error;
    std::unique_ptr<Process> launch(const Manifest&, const ConnectInfo& info, std::string& why) override {
        if (!error.empty()) return why = error, nullptr;
        infos.push_back(info);
        programs.push_back(std::make_shared<ProcessState>());
        return std::make_unique<Program>(programs.back());
    }
};
struct Store : SettingsStore {
    HostSettings kept;
    int saves = 0;
    HostSettings load() override { return kept; }
    void save(const HostSettings& s) override {
        kept = s;
        ++saves;
    }
};
struct Files : HostFiles {
    std::vector<ConnectInfo> offers;
    int withdrawn = 0;
    bool offer(const ConnectInfo& info, std::string&) override {
        offers.push_back(info);
        return true;
    }
    void withdraw() override { ++withdrawn; }
};

struct Wire : Transport { // a connection without sockets
    std::vector<Request> in;
    std::vector<Closed> gone;
    std::map<ConnId, std::vector<Json>> out;
    std::map<ConnId, std::vector<std::size_t>> sizes;
    std::set<ConnId> accepted, closed;
    int withdrawals = 0;
    bool start(std::string&) override { return true; }
    void stop() override {}
    std::uint16_t port() const override { return 4242; }
    std::vector<Request> take() override { return std::exchange(in, {}); }
    std::vector<Closed> take_closed() override { return std::exchange(gone, {}); }
    void accept(ConnId c) override { accepted.insert(c); }
    void reply(ConnId c, std::uint64_t, std::string line, bool) override {
        sizes[c].push_back(line.size());
        out[c].push_back(J(line));
    }
    void notify(ConnId c, std::string line) override { out[c].push_back(J(line)); }
    void withdraw(ConnId, const std::string&, const std::string&) override { ++withdrawals; }
    void close(ConnId c) override {
        closed.insert(c);
        gone.push_back({c, "test"});
    }
};

inline const std::vector<std::string>& everything() {
    static const std::vector<std::string> list{
        "read.self", "read.world", "read.bag", "read.skills", "read.party", "query.catalog", "query.path", "ui.panel", "ui.map_overlay", "command.local", "input.binding",
        "store.own", "control.acquire", "act.session.login", "act.char.select", "act.char.create", "act.move", "act.attack", "act.skill", "act.item", "act.pickup", "act.equip",
        "act.companion", "act.party", "act.navigate", "act.dialog", "act.shop.buy", "act.shop.sell", "act.shop.repair", "act.refine", "act.storage.deposit", "act.storage.withdraw", "act.allocate.stat",
        "act.allocate.skill"};
    return list;
}

inline Manifest manifest(const std::string& id) {
    Manifest m;
    m.id = m.name = id;
    m.version = "1";
    m.optional_permissions = everything();
    m.folder = "plugins/" + id;
    return m;
}

} // namespace fakes
