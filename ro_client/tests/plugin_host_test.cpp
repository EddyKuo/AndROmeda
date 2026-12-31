// plugins: the host core over a made-up game: handshake, permissions, epochs, snapshots, tickets, lease,
// money, profiles, processes (266, 262 §3-§4). No sockets, no waiting: time is a number.
#include "plugin_fakes.hpp"

using namespace fakes;

namespace {

struct Rig {
    Game game;
    Launch launcher;
    Store store;
    Files files;
    std::shared_ptr<Wire> wire = std::make_shared<Wire>();
    HostSetup setup;
    std::unique_ptr<Host> host;
    double now = 1000;
    std::map<ConnId, std::uint64_t> next_id;
    std::vector<std::string> logs;

    explicit Rig(std::vector<std::string> ids = {"bot"}, bool allow = true) {
        for (const auto& id : ids) {
            setup.manifests.push_back(manifest(id));
            setup.start_ids.push_back(id);
            store.kept.granted[id] = {everything().begin(), everything().end()};
            if (allow) setup.allow_active.insert(id);
        }
        store.kept.limits = {30000, 50000, 5000};
        setup.launcher = &launcher;
        setup.files = &files;
        setup.store = &store;
        setup.transport = wire;
        setup.asset_version = "demo-1";
        setup.tuning.lease_ms = 1000;
        setup.log = [this](const std::string& line) { logs.push_back(line); };
    }
    ~Rig() { // otherwise closing the host really waits for them
        for (auto& program : launcher.programs) program->alive = false;
    }
    void open() { host = make_host(setup); }
    void pump(double ms = 16) {
        now += ms;
        host->pump(game, now);
    }
    void wait(double ms) { // frame by frame
        for (double left = ms; left > 0; left -= 16) pump(std::min(left, 16.0));
    }
    std::uint64_t post(ConnId c, const std::string& cmd, Json params = {}, double age = 0) {
        const auto id = ++next_id[c];
        Json body;
        body.set("id", id).set("cmd", cmd).set("params", std::move(params));
        wire->in.push_back({c, id, cmd, body, age});
        return id;
    }
    Json answer(ConnId c, std::uint64_t id) {
        for (const auto& r : wire->out[c]) {
            if (r["id"].as_number() == double(id)) return r;
        }
        return {};
    }
    Json call(ConnId c, const std::string& cmd, const Json& params = {}) {
        const auto id = post(c, cmd, params);
        pump();
        return answer(c, id);
    }
    Json hello(ConnId c, const std::string& plugin, const std::string& token) {
        const auto id = ++next_id[c];
        Json body;
        body.set("id", id).set("cmd", "plugin.hello").set("protocolVersion", 1).set("pluginId", plugin).set("token", token);
        wire->in.push_back({c, id, "plugin.hello", body, 0});
        pump();
        return answer(c, id);
    }
    // Started, connected, active and in control as connection 1.
    Json control;
    Json welcome;
    void ready(bool with_control = true) {
        open();
        pump();
        welcome = hello(1, "bot", launcher.infos.at(0).token)["result"];
        if (!with_control) return;
        CHECK(call(1, "profile.commit", commit("c1", "active", welcome["profileEpoch"].as_number()))["result"]["status"].as_string() == "committed");
        acquire();
    }
    void acquire() { control = call(1, "control.acquire")["result"]["controlEpoch"]; }
    void beat() { CHECK(call(1, "control.heartbeat", Json(Json::Object{{"controlEpoch", control}}))["ok"].as_bool()); }
    static Json commit(const std::string& id, const std::string& mode, double expected) {
        return J(R"({"candidateId":")" + id + R"(","mode":")" + mode + R"(","permissions":["act.move"],"summary":"go","expectedProfileEpoch":)" + std::to_string(int(expected)) + "}");
    }
    int profile = 1, access = 1, map = 1, session = 1;
    Json order(const std::string& op, const std::string& kind, const std::string& args, int ttl = 500) const {
        Json p;
        p.set("operationId", op).set("kind", kind).set("args", J(args)).set("ttlMs", ttl).set("generation", welcome["generation"]);
        p.set("sessionEpoch", session).set("mapEpoch", map).set("controlEpoch", control).set("profileEpoch", profile).set("accessEpoch", access);
        return p;
    }
    Json submit(const std::string& op, const std::string& kind, const std::string& args, int ttl = 500) { return call(1, "action.submit", order(op, kind, args, ttl)); }
    Json lookup(const std::string& op) { return call(1, "action.lookup", Json(Json::Object{{"operationId", op}}))["result"]; }
    std::string state(const std::string& op) { return lookup(op)["state"].as_string(); }
    // Everything a poll says now, with its events by type.
    Json stream, sequence;
    Json snapshot(const std::string& sections) {
        auto r = call(1, "api.snapshot", J(R"({"sections":)" + sections + "}"));
        stream = r["result"]["streamId"];
        sequence = r["result"]["eventSeq"];
        return r;
    }
    Json poll(const std::string& more = "{}", int wait_ms = 0) {
        auto p = J(more);
        p.set("streamId", stream).set("afterEventSeq", sequence).set("waitMs", wait_ms);
        auto r = call(1, "api.poll_tick", p);
        if (r["ok"].as_bool()) sequence = r["result"]["eventSeq"];
        return r;
    }
    api::PluginRow row(const std::string& id = "bot") {
        for (const auto& r : host->plugins()) {
            if (r.id == id) return r;
        }
        return {};
    }
};

std::string code(const Json& reply) { return reply["error"]["code"].as_string(); }

const Json* find_event(const Json& reply, const std::string& type) {
    for (const auto& e : reply["result"]["events"].as_array()) {
        if (e["type"].as_string() == type) return &e;
    }
    return nullptr;
}

constexpr const char* potion = R"({"index":2,"itemId":501,"fingerprint":"f","amount":1})";
std::string purchase(int amount, int price, const std::string& cap = "1000000") {
    return R"({"shopKey":"s1","revision":1,"items":[{"itemId":501,"amount":)" + std::to_string(amount) + R"(,"unitPrice":)" + std::to_string(price) + R"(}],"maxTotal":)" + cap + "}";
}

void nothing_without_plugins() {
    Rig r;
    r.setup.start_ids.clear();
    r.open();
    r.game.event("UnitSeen", "1:1");
    r.pump();
    r.pump();
    CHECK(r.game.reads.empty() && r.launcher.infos.empty() && r.game.events.size() == 1);
    CHECK(r.row().state == "Disabled" && !r.host->local_command("/agent go") && !r.host->key_pressed("F9", true) && r.host->overlay().is_null());
}

void handshake() {
    Rig r;
    r.setup.storage_root = "root";
    r.open();
    r.pump();
    CHECK(r.launcher.infos.size() == 1 && r.launcher.infos[0].token.size() == 64 && r.launcher.infos[0].port == 4242);
    CHECK(r.row().state == "Handshaking");
    CHECK(code(r.call(7, "api.snapshot", J(R"({"sections":["self"]})"))) == "AuthFailed" && r.wire->closed.contains(7));
    CHECK(code(r.hello(8, "bot", "wrong")) == "AuthFailed");
    CHECK(code(r.hello(9, "other", r.launcher.infos[0].token)) == "AuthFailed");
    CHECK(code(r.hello(10, "bot", "")) == "AuthFailed");
    CHECK(r.game.reads.empty()); // nothing about the game before the handshake
    const auto ok = r.hello(1, "bot", r.launcher.infos[0].token);
    const auto& hi = ok["result"];
    CHECK(ok["ok"].as_bool() && hi["protocolVersion"].as_number() == 1 && hi["mode"].as_string() == "observe" && hi["catalogVersion"].as_string() == "demo-1");
    CHECK(hi["limits"]["leaseMs"].as_number() == 1000 && hi["limits"]["requestBytes"].as_number() == 65536 && hi["pendingOperations"].as_array().empty());
    CHECK(hi["configDir"].as_string() == "root/bot/config" && hi["presetDir"].as_string() == "plugins/bot/presets");
    std::set<std::string> can;
    for (const auto& c : hi["capabilities"].as_array()) can.insert(c.as_string());
    CHECK(can.contains("api.poll_tick") && can.contains("section:units") && can.contains("action:move_to") && !can.contains("section:hazards") && !can.contains("action:pet_feed"));
    CHECK(r.wire->accepted.contains(1) && r.row().state == "Active" && r.host->connected("bot"));
    CHECK(code(r.hello(11, "bot", r.launcher.infos[0].token)) == "AuthFailed"); // used up
    CHECK(code(r.call(1, "char.delete")) == "Unsupported" && code(r.call(1, "no.such")) == "Unsupported");
    for (const auto& line : r.logs) CHECK(line.find(r.launcher.infos[0].token) == std::string::npos);

    Rig v;
    v.open();
    v.pump();
    Json body = J(R"({"id":1,"cmd":"plugin.hello","protocolVersion":2,"pluginId":"bot"})");
    body.set("token", v.launcher.infos[0].token);
    v.wire->in.push_back({3, 1, "plugin.hello", body, 0});
    v.pump();
    CHECK(code(v.answer(3, 1)) == "VersionMismatch");
    CHECK(code(v.hello(4, "bot", v.launcher.infos[0].token)) == "AuthFailed");
}

void required_permission_missing() {
    Rig r;
    r.setup.manifests[0].permissions = {"read.self", "read.bag"};
    r.store.kept.granted["bot"].erase("read.self");
    r.store.kept.granted["bot"].erase("read.bag");
    r.setup.permission_label = [](const std::string& name) { return "<" + name + ">"; };
    r.open();
    r.pump();
    CHECK(r.launcher.infos.empty() && r.row().state == "Faulted" && r.row().last_error.find("<read.self>、<read.bag>") != std::string::npos);
    CHECK(r.row().last_error.find("「權限」") != std::string::npos);
    r.host->set_permission("bot", "read.bag", true);
    r.host->set_permission("bot", "read.self", true);
    r.host->start("bot");
    r.pump();
    CHECK(r.launcher.infos.size() == 1);
    Rig file; // where they are written in a settings file, that is where the player is sent
    file.setup.manifests[0].permissions = {"read.self"};
    file.setup.settings_source = "設定.yaml";
    file.ready(false);
    file.host->set_permission("bot", "read.self", false);
    CHECK(file.row().last_error.find("「設定.yaml」") != std::string::npos && file.row().last_error.find("重載設定") != std::string::npos);
    file.wait(3000);
    file.host->start("bot");
    file.pump();
    CHECK(file.row().state == "Faulted" && file.row().last_error.find("「設定.yaml」") != std::string::npos && file.row().last_error.find("「權限」") == std::string::npos);
    r.host->set_permission("bot", "no.such.permission", true);
    CHECK(!r.store.kept.granted["bot"].contains("no.such.permission"));
}

void snapshots() {
    Rig r;
    r.ready(false);
    const auto first = r.snapshot(R"(["units","self"])");
    CHECK(first["result"]["sections"]["self"]["mode"].as_string() == "full" && first["result"]["sections"]["units"]["data"]["50:79"]["x"].as_number() == 8);
    CHECK(first["result"]["sections"]["self"]["revision"].as_number() == 1 && !first["result"].has("events"));
    CHECK(r.game.reads["bag"] == 0 && r.game.reads["skills"] == 0); // only what is asked for
    r.game.keyed("units", {{"50:82", R"({"x":10,"y":5})"}});
    r.game.event("UnitLost", "50:79");
    r.game.event("UnitSeen", "50:82");
    r.game.event("_ack", "", R"({"secret":1})");
    r.game.event("ChatHeard", "", R"({"text":"hi"})");
    const auto next = r.poll(R"({"knownRevisions":{"self":1,"units":1}})");
    CHECK(next["result"]["sections"]["self"]["mode"].as_string() == "unchanged");
    const auto& units = next["result"]["sections"]["units"];
    CHECK(units["mode"].as_string() == "delta" && units["baseRevision"].as_number() == 1 && units["revision"].as_number() == 2);
    CHECK(units["removed"].as_array().size() == 1 && units["upsert"]["50:82"]["x"].as_number() == 10);
    CHECK(next["result"]["events"].as_array().size() == 2 && next["result"]["events"].as_array()[1]["seq"].as_number() == first["result"]["eventSeq"].as_number() + 2);
    CHECK(next["result"]["streamId"].as_string() == first["result"]["streamId"].as_string());
    CHECK(r.poll(R"({"knownRevisions":{"units":1}})")["result"]["sections"]["units"]["mode"].as_string() == "full"); // the same delta cannot be applied twice

    const auto cost = r.host->snapshot_cost(); // for --frame-log
    CHECK(cost.replies == 3 && cost.whole == 1 && cost.bytes > 300 && cost.ms > 0);

    // Another set of sections is another stream; its events go on.
    r.game.event("UnitSeen", "50:83");
    const auto other = r.poll(R"({"sections":["self"],"knownRevisions":{"self":1}})");
    CHECK(other["ok"].as_bool() && other["result"]["streamId"].as_string() != first["result"]["streamId"].as_string());
    CHECK(other["result"]["sections"]["self"]["mode"].as_string() == "full" && find_event(other, "UnitSeen"));
    CHECK(code(r.poll()) == "Gap"); // the old stream
    CHECK(code(r.call(1, "api.poll_tick", J(R"({"streamId":"s1"})"))) == "InvalidParams");

    // The login screen has no unit list: not known is not empty.
    r.game.data.erase("units");
    CHECK(r.snapshot(R"(["units"])")["result"]["sections"]["units"]["data"].is_null());
    r.game.keyed("units", {});
    CHECK(r.poll(R"({"knownRevisions":{"units":1}})")["result"]["sections"]["units"]["data"].is_object());
    CHECK(code(r.snapshot(R"(["hazards"])")) == "Unsupported" && code(r.snapshot(R"(["passwords"])")) == "Unsupported" && code(r.snapshot(R"("self")")) == "InvalidParams");
}

void one_frame_one_view() {
    Rig r({"bot", "meter"});
    r.open();
    r.pump();
    r.hello(1, "bot", r.launcher.infos[0].token);
    r.hello(2, "meter", r.launcher.infos[1].token);
    r.game.reads.clear();
    const auto a = r.post(1, "api.snapshot", J(R"({"sections":["self","units","session"]})")), b = r.post(2, "api.snapshot", J(R"({"sections":["self","units","session"]})"));
    r.pump();
    CHECK(r.game.reads["self"] == 1 && r.game.reads["units"] == 1 && r.game.reads["session"] == 1);
    CHECK(r.answer(1, a)["result"]["frame"].as_number() == r.answer(2, b)["result"]["frame"].as_number());
    CHECK(r.answer(1, a)["result"]["sections"]["self"]["data"].dump() == r.answer(2, b)["result"]["sections"]["self"]["data"].dump());
}

void long_poll() {
    Rig r;
    r.ready();
    r.snapshot(R"(["self"])");
    r.poll();
    Json p = J(R"({"waitMs":100})");
    p.set("streamId", r.stream).set("afterEventSeq", r.sequence);
    const auto waiting = r.post(1, "api.poll_tick", p);
    r.pump();
    CHECK(r.answer(1, waiting).is_null());
    r.beat(); // the same connection goes on working meanwhile
    CHECK(r.answer(1, waiting).is_null());
    CHECK(code(r.call(1, "api.poll_tick", p)) == "RateLimited");
    r.wait(100);
    CHECK(r.answer(1, waiting)["ok"].as_bool());

    const auto woken = r.post(1, "api.poll_tick", p);
    r.game.event("UnitSeen", "9:9");
    r.pump();
    CHECK(r.answer(1, woken).is_null()); // not worth it
    r.game.event("Death", "self");
    r.pump();
    CHECK(find_event(r.answer(1, woken), "Death") && find_event(r.answer(1, woken), "UnitSeen"));
}

void permissions() {
    Rig r;
    auto& granted = r.store.kept.granted["bot"];
    r.game.action_names.push_back("refine_do");
    for (const char* p : {"read.bag", "act.storage.deposit", "act.storage.withdraw", "query.path", "act.attack", "act.shop.sell"}) granted.erase(p);
    r.ready();
    CHECK(code(r.snapshot(R"(["bag"])")) == "Forbidden" && code(r.snapshot(R"(["storage"])")) == "Forbidden");
    const auto s = r.snapshot(R"(["session","shop"])")["result"]["sections"];
    CHECK(!s["session"]["data"].has("hasCart") && !s["session"]["data"].has("makeList") && !s["session"]["data"].has("storage") && !s["shop"]["data"].has("sellRows"));
    CHECK(s["session"]["data"]["controller"].as_string() == "self" && s["session"]["data"]["mode"].as_string() == "active");
    r.game.event("BagChanged", "", R"({"itemId":501})");
    r.game.event("Death", "50:79");
    const auto polled = r.poll();
    CHECK(!find_event(polled, "BagChanged") && find_event(polled, "Death"));
    CHECK(code(r.call(1, "query.path", J(R"({"mapEpoch":1})"))) == "Forbidden" && r.game.query_calls == 0);
    // Forbidden comes before anything that could tell something about the bag or the shop.
    CHECK(code(r.submit("a", "attack", R"({"bogus":1})")) == "Forbidden" && code(r.submit("b", "use_item", potion)) == "Forbidden");
    CHECK(code(r.submit("c", "shop_sell", R"({})")) == "Forbidden" && code(r.submit("d", "storage_take", "{}")) == "Forbidden");
    CHECK(code(r.submit("e", "pet_feed", "{}")) == "Unsupported" && code(r.submit("e", "delete_character", "{}")) == "Unsupported");
    CHECK(code(r.snapshot(R"(["refine"])")) != "Forbidden");
    r.host->set_permission("bot", "act.refine", false);
    r.access = 2;
    CHECK(code(r.snapshot(R"(["refine"])")) == "Forbidden" && code(r.submit("r", "refine_do", "{}")) == "Forbidden");
    CHECK(r.game.started.empty());
}

void access_revoked() {
    Rig r;
    r.ready();
    r.snapshot(R"(["bag","self"])");
    r.poll();
    r.game.event("BagChanged", "", R"({"itemId":501})");
    r.game.event("ExpGained", "", R"({"base":5})");
    r.pump();
    const auto parked = r.post(1, "api.poll_tick", Json(Json::Object{{"streamId", r.stream}, {"afterEventSeq", r.sequence}, {"waitMs", 100}}));
    r.pump();
    CHECK(r.answer(1, parked).is_null());
    r.host->set_permission("bot", "read.bag", false);
    CHECK(r.wire->withdrawals == 1 && !r.store.kept.granted["bot"].contains("read.bag"));
    r.pump();
    CHECK(code(r.answer(1, parked)) == "Gap");
    CHECK(code(r.snapshot(R"(["bag","self"])")) == "Forbidden");
    CHECK(r.snapshot(R"(["self"])")["result"]["accessEpoch"].as_number() == 2);
    const auto p = r.poll();
    CHECK(!find_event(p, "BagChanged") && find_event(p, "ExpGained") && (*find_event(p, "AccessChanged"))["data"]["reason"].as_string() == "revoked");
    CHECK((*find_event(p, "ControlChanged"))["data"]["reason"].as_string() == "revoked");
    // What is left, so that the plugin can do without the rest and does not have to try.
    const auto left = (*find_event(p, "AccessChanged"))["data"]["grantedPermissions"].dump();
    CHECK(left.find("\"read.self\"") != std::string::npos && left.find("read.bag") == std::string::npos);
    CHECK(code(r.submit("a", "move_to", R"({"x":1,"y":2})")) == "StaleEpoch");
    r.access = 2;
    CHECK(code(r.submit("a", "move_to", R"({"x":1,"y":2})")) == "LeaseLost");
}

void pages() {
    Rig r;
    r.setup.tuning.response_bytes = 4096;
    r.ready(false);
    std::map<std::string, std::string> many;
    for (int i = 0; i < 300; ++i) many[std::to_string(i)] = R"({"index":)" + std::to_string(i) + R"(,"name":")" + std::string(40, 'n') + "\"}";
    r.game.keyed("bag", many);
    r.game.event("Death", "self");
    r.pump();
    r.game.keyed("skills", {{"1", "{}"}});
    const auto read = [&](Json reply, int stop_after = 1000) {
        std::set<std::string> seen;
        const auto frame = reply["result"]["frame"].as_number();
        while (true) {
            for (const auto& [k, v] : reply["result"]["sections"]["bag"]["data"].as_object()) seen.insert(k);
            CHECK(reply["result"]["frame"].as_number() == frame);
            if (reply["result"]["nextCursor"].is_null() || --stop_after <= 0) break;
            Json p;
            p.set("snapshotId", reply["result"]["snapshotId"]).set("cursor", reply["result"]["nextCursor"]);
            reply = r.call(1, "api.page", p);
            r.game.data["bag"].records.erase("7"); // the pages stay as they were
        }
        return seen;
    };
    const auto first = r.snapshot(R"(["bag","self","skills"])");
    CHECK(first["result"]["nextCursor"].is_string() && read(first).size() == 300);
    for (const auto size : r.wire->sizes[1]) CHECK(size <= 4096);

    const auto again = r.snapshot(R"(["bag"])");
    Json p;
    p.set("snapshotId", again["result"]["snapshotId"]).set("cursor", again["result"]["nextCursor"]);
    CHECK(r.call(1, "api.page", p)["ok"].as_bool() && r.call(1, "api.page", p)["ok"].as_bool()); // may be asked for twice
    r.host->set_permission("bot", "read.bag", false);
    CHECK(code(r.call(1, "api.page", p)) == "PageExpired");
    r.host->set_permission("bot", "read.bag", true);

    auto third = r.snapshot(R"(["bag"])");
    p.set("snapshotId", third["result"]["snapshotId"]).set("cursor", third["result"]["nextCursor"]);
    ++r.game.map;
    CHECK(code(r.call(1, "api.page", p)) == "PageExpired");
    third = r.snapshot(R"(["bag"])");
    p.set("snapshotId", third["result"]["snapshotId"]).set("cursor", third["result"]["nextCursor"]);
    r.pump(6000);
    CHECK(code(r.call(1, "api.page", p)) == "PageExpired");

    r.game.keyed("bag", {{"1", R"({"name":")" + std::string(5000, 'n') + "\"}"}});
    CHECK(code(r.snapshot(R"(["bag"])")) == "RecordTooLarge");
}

void map_and_session() {
    Rig r;
    r.ready();
    r.snapshot(R"(["units"])");
    r.submit("go", "navigate", R"({"map":"geffen","x":1,"y":2})");
    CHECK(r.game.started.size() == 1);
    ++r.game.map;
    r.game.value("session", R"({"scene":"map","connected":true,"ready":true,"map":"geffen"})");
    CHECK(code(r.poll()) == "Gap");
    CHECK(r.state("go") == "Sent"); // it is meant to cross maps
    const auto s = r.snapshot(R"(["units"])");
    CHECK(s["result"]["mapEpoch"].as_number() == 2);
    const auto p = r.poll();
    const auto* changed = find_event(p, "MapChanged");
    CHECK(changed && (*changed)["data"]["expected"].as_bool() && (*changed)["data"]["map"].as_string() == "geffen" && (*changed)["data"]["mapEpoch"].as_number() == 2);
    CHECK(code(r.submit("old", "move_to", R"({"x":1,"y":2})")) == "StaleEpoch");
    r.beat(); // the lease goes on over a map change

    r.game.event("MapChanged", "", R"({"map":"payon","expected":false,"mapEpoch":99})");
    ++r.game.map;
    r.game.answers["t1"] = {api::Progress::confirmed, "", Json()};
    r.pump();
    r.snapshot(R"(["units"])");
    const auto q = r.poll();
    int moves = 0;
    for (const auto& e : q["result"]["events"].as_array()) moves += e["type"].as_string() == "MapChanged";
    changed = find_event(q, "MapChanged");
    CHECK(moves == 1 && (*changed)["data"]["mapEpoch"].as_number() == 3); // one event, numbered by the host
    CHECK((*changed)["data"]["map"].as_string() == "payon" && (*changed)["data"]["expected"].is_bool() && !(*changed)["data"]["expected"].as_bool());
    r.game.event("MapChanged", "", R"({"map":"payon"})"); // no new serial: nothing has changed
    CHECK(!find_event(r.poll(), "MapChanged"));

    ++r.game.session;
    r.game.event("SessionChanged", "", R"({"map":"payon","expected":null})");
    CHECK(code(r.call(1, "control.heartbeat", Json(Json::Object{{"controlEpoch", r.control}}))) == "LeaseLost");
    r.snapshot(R"(["units"])");
    const auto t = r.poll();
    CHECK(find_event(t, "SessionChanged") && (*find_event(t, "SessionChanged"))["data"]["sessionEpoch"].as_number() == 2 && find_event(t, "MapChanged"));
    CHECK((*find_event(t, "ControlChanged"))["data"]["reason"].as_string() == "session");
    CHECK(r.host->connected("bot") && r.row().mode == "active"); // the same character came back
    r.game.character = "server/acc/char2";
    ++r.game.session;
    r.pump();
    CHECK(r.row().mode == "observe"); // the player said yes for the other one
}

void tickets() {
    Rig r;
    r.ready();
    r.snapshot(R"(["self"])");
    auto sent = r.submit("m1", "move_to", R"({"x":42,"y":39})");
    CHECK(sent["result"]["state"].as_string() == "Queued" && !sent["result"]["duplicate"].as_bool() && sent["result"]["ticketId"].is_string());
    CHECK(r.game.started.size() == 1 && r.game.started[0].args["x"].as_number() == 42);
    CHECK(r.poll()["result"]["tickets"].as_array().at(0)["state"].as_string() == "Sent");
    sent = r.submit("m1", "move_to", R"({"y":39,"x":42})");
    CHECK(sent["result"]["duplicate"].as_bool() && sent["result"]["state"].as_string() == "Sent" && r.game.started.size() == 1);
    CHECK(code(r.submit("m1", "move_to", R"({"x":43,"y":39})")) == "OperationConflict" && r.game.started.size() == 1);
    r.game.answers["t1"] = {api::Progress::confirmed, "", Json()};
    r.pump();
    CHECK(r.state("m1") == "Confirmed");
    CHECK(r.submit("m1", "move_to", R"({"x":42,"y":39})")["result"]["state"].as_string() == "Confirmed" && r.game.started.size() == 1);

    // Two in one frame: one is sent.
    r.beat();
    const auto a = r.post(1, "action.submit", r.order("p1", "use_item", potion)), b = r.post(1, "action.submit", r.order("p1", "use_item", potion));
    r.pump();
    CHECK(!r.answer(1, a)["result"]["duplicate"].as_bool() && r.answer(1, b)["result"]["duplicate"].as_bool() && r.game.started.size() == 2);
    CHECK(code(r.submit("p2", "use_item", potion)) == "PendingReconciliation");
    r.game.answers["t2"] = {api::Progress::rejected, "Cooldown", Json()};
    r.pump();
    CHECK(r.lookup("p1")["reason"].as_string() == "Cooldown" && r.state("p1") == "Rejected");

    r.game.verdicts["set_sitting"] = {api::Verdict::no_op, ""};
    r.game.verdicts["stop_attack"] = {api::Verdict::done, ""};
    r.game.verdicts["attack"] = {api::Verdict::refused, "OutOfRange"};
    r.submit("s", "set_sitting", R"({"sitting":true})");
    r.submit("t", "stop_attack", "{}");
    r.submit("u", "attack", R"({"target":"50:79"})");
    CHECK(r.state("s") == "NoOp" && r.state("t") == "Dispatched" && r.lookup("u")["reason"].as_string() == "OutOfRange");

    CHECK(r.call(1, "action.check", J(R"({"kind":"attack","args":{"target":"50:79"}})"))["result"]["reason"].as_string() == "OutOfRange");
    CHECK(code(r.call(1, "action.check", J(R"({"kind":"attack","args":{"target":"50:79"},"mapEpoch":9})"))) == "StaleEpoch");
    for (const char* bad : {"ttlMs", "generation", "controlEpoch"}) {
        r.beat();
        Json p = r.order("bad", "move_to", R"({"x":1,"y":2})");
        p.set(bad, Json());
        CHECK(code(r.call(1, "action.submit", p)) == "InvalidParams");
    }
    Json extra = r.order("bad", "move_to", R"({"x":1,"y":2})");
    extra.set("maxCost", 5); // a limit the host does not know must not be lost silently
    CHECK(code(r.call(1, "action.submit", extra)) == "InvalidParams");
    extra = r.order("x", "move_to", R"({"x":1,"y":2})");
    extra.set("operationId", Json());
    CHECK(code(r.call(1, "action.submit", extra)) == "InvalidParams");
    CHECK(code(r.call(1, "action.lookup", J(R"({"operationId":"never"})"))) == "NotFound");
}

void movement_and_lanes() {
    Rig r;
    r.ready();
    r.submit("m1", "move_to", R"({"x":1,"y":2})");
    r.submit("m2", "move_to", R"({"x":3,"y":4})");
    CHECK(r.lookup("m1")["state"].as_string() == "Cancelled" && r.lookup("m1")["reason"].as_string() == "Superseded" && r.state("m2") == "Sent");
    r.game.cancel_works = false; // walking already: the server has it, and it does not matter
    r.submit("m3", "move_to", R"({"x":5,"y":6})");
    CHECK(r.lookup("m2")["reason"].as_string() == "Superseded");
    r.beat();
    r.game.answers["t4"] = {api::Progress::waiting, "Approaching", Json()};
    r.submit("c1", "cast_unit", R"({"skillId":5,"level":1,"target":"50:79"})");
    CHECK(r.state("c1") == "Approaching");
    r.game.answers["t4"] = {api::Progress::waiting, "", Json()};
    r.pump();
    CHECK(r.state("c1") == "Sent");
    r.submit("m4", "move_to", R"({"x":7,"y":8})");
    CHECK(r.state("c1") == "Sent"); // the server decides about a skill it has
    r.beat();
    r.submit("n1", "navigate", R"({"map":"geffen","x":1,"y":2})");
    CHECK(r.lookup("m4")["reason"].as_string() == "Superseded");
    CHECK(code(r.submit("m5", "move_to", R"({"x":7,"y":8})")) == "OperationConflict" && code(r.submit("d1", "dialog_next", R"({"step":1})")) == "OperationConflict");
    CHECK(r.submit("p1", "use_item", potion)["ok"].as_bool()); // drinking on the way is fine
    CHECK(r.submit("n2", "cancel_navigation", "{}")["ok"].as_bool());

    Rig q;
    q.setup.tuning.max_pending = 2;
    q.ready();
    q.submit("a", "attack", R"({"target":"50:79"})");
    q.game.cancel_works = false;
    q.submit("b", "set_sitting", R"({"sitting":true})");
    CHECK(code(q.submit("c", "set_sitting", R"({"sitting":false})")) == "RateLimited");
}

void time_limits() {
    Rig r;
    r.setup.tuning.actions_per_frame = 1;
    r.ready();
    // Three in one frame: one is sent per frame, the last is too late.
    r.post(1, "action.submit", r.order("a", "set_sitting", R"({"sitting":true})"));
    r.post(1, "action.submit", r.order("b", "set_sitting", R"({"sitting":false})"));
    r.post(1, "action.submit", r.order("c", "stop_attack", "{}", 20));
    r.pump();
    CHECK(r.game.started.size() == 1);
    r.pump();
    CHECK(r.game.started.size() == 2);
    r.pump();
    CHECK(r.game.started.size() == 2 && r.lookup("c")["reason"].as_string() == "Timeout" && r.state("c") == "Cancelled");
    // ttl counts from its arrival, not from this frame.
    const auto id = r.post(1, "action.submit", r.order("late", "stop_attack", "{}", 100), 150);
    r.pump();
    CHECK(r.answer(1, id)["ok"].as_bool() && r.state("late") == "Cancelled");

    // Sent, and no answer: TimedOut, then Unknown, which holds its lock and is never sent again.
    r.beat();
    r.submit("p", "use_item", potion);
    const auto sent = r.game.started.size();
    r.game.cancel_works = false;
    const auto alive = [&](double ms) {
        for (double left = ms; left > 0; left -= 300) {
            r.wait(300);
            r.beat();
        }
    };
    alive(5100);
    CHECK(r.state("p") == "TimedOut");
    CHECK(code(r.submit("p2", "use_item", potion)) == "PendingReconciliation");
    alive(1300);
    CHECK(r.state("p") == "Unknown");
    CHECK(r.submit("p", "use_item", potion)["result"]["duplicate"].as_bool() && r.game.started.size() == sent);
    CHECK(code(r.submit("p3", "use_item", potion)) == "PendingReconciliation" && r.submit("sit", "set_sitting", R"({"sitting":true})")["ok"].as_bool());
    CHECK(r.call(1, "action.pending")["result"]["operations"].as_array().size() >= 1);
    r.game.keyed("bag", {{"2", R"({"index":2,"itemId":501,"amount":9})"}}); // one fewer: it was drunk
    alive(5400);
    CHECK(r.lookup("p")["state"].as_string() == "Confirmed" && r.lookup("p")["reason"].as_string() == "Reconciled");
    CHECK(r.submit("p4", "use_item", potion)["ok"].as_bool());

    // A walk that never arrived is not left hanging.
    r.game.cancel_works = true;
    r.submit("walk", "move_to", R"({"x":1,"y":2})");
    alive(20400);
    CHECK(r.lookup("walk")["state"].as_string() == "Cancelled" && r.lookup("walk")["reason"].as_string() == "Timeout");
}

void lease() {
    Rig r({"bot", "other"});
    r.ready();
    r.hello(2, "other", r.launcher.infos[1].token);
    CHECK(code(r.call(2, "control.acquire")) == "Forbidden"); // observe
    r.call(2, "profile.commit", Rig::commit("c", "active", 0));
    r.beat();
    CHECK(code(r.call(2, "control.acquire")) == "LeaseLost");
    CHECK(code(r.call(2, "control.heartbeat", Json(Json::Object{{"controlEpoch", r.control}}))) == "LeaseLost"); // knowing the number is not enough
    CHECK(r.call(1, "control.acquire")["result"]["controlEpoch"].as_number() == r.control.as_number()); // already ours
    for (int i = 0; i < 10; ++i) {
        r.wait(320);
        r.beat();
    }
    CHECK(r.row().controls);
    // A poll with the number keeps it as well, one without does not.
    r.snapshot(R"(["self"])");
    for (int i = 0; i < 5; ++i) {
        r.wait(400);
        Json p;
        p.set("controlEpoch", r.control);
        CHECK(r.poll(p.dump())["ok"].as_bool());
    }
    CHECK(r.row().controls);
    r.submit("a", "attack", R"({"target":"50:79"})");
    const auto stops = r.game.automation_stops;
    for (int i = 0; i < 3; ++i) {
        r.wait(400);
        r.poll();
    }
    CHECK(!r.row().controls && r.game.automation_stops == stops + 1 && r.state("a") == "Cancelled");
    CHECK(r.game.closes_windows); // nobody is there to close them
    CHECK(code(r.call(1, "control.heartbeat", Json(Json::Object{{"controlEpoch", r.control}}))) == "LeaseLost"); // too late
    CHECK(code(r.submit("b", "move_to", R"({"x":1,"y":2})")) == "LeaseLost");
    const auto old = r.control.as_number();
    r.acquire();
    CHECK(r.control.as_number() > old);
    r.pump(3000); // the client loaded a map: nobody could beat
    CHECK(r.row().controls);
    for (int i = 0; i < 5; ++i) r.pump(400); // but a slow computer does not keep it for ever
    CHECK(!r.row().controls);
    r.acquire();
    r.game.closes_windows = false;
    CHECK(r.call(1, "control.release", Json(Json::Object{{"controlEpoch", r.control}}))["ok"].as_bool() && !r.row().controls);
    CHECK(std::exchange(r.game.closes_windows, false));
    CHECK(r.call(2, "control.acquire")["ok"].as_bool() && r.row("other").controls);
    r.wire->gone.push_back({2, "gone"});
    r.pump();
    CHECK(!r.row("other").controls && r.row("other").state == "Quiescing" && r.game.closes_windows);
}

void takeover() {
    Rig r;
    r.ready();
    r.snapshot(R"(["self"])");
    r.game.answers["t1"] = {api::Progress::waiting, "Approaching", Json()};
    r.submit("a", "attack", R"({"target":"50:79"})");
    r.game.answers.erase("t1");
    // Two more are waiting for their frame when the player clicks.
    r.post(1, "action.submit", r.order("b", "set_sitting", R"({"sitting":true})"));
    r.post(1, "action.submit", r.order("c", "stop_attack", "{}"));
    r.pump();
    const auto started = r.game.started.size();
    CHECK(started == 2);
    r.host->player_acted(api::Input::move);
    CHECK(r.game.automation_stops == 1 && !r.row().controls); // in the same frame
    CHECK(!r.game.closes_windows);                            // what is open is the player's now
    r.post(1, "action.submit", r.order("d", "stop_attack", "{}"));
    r.pump();
    CHECK(r.game.started.size() == started && r.state("a") == "Cancelled" && r.lookup("c")["reason"].as_string() == "LeaseLost");
    CHECK(code(r.call(1, "control.heartbeat", Json(Json::Object{{"controlEpoch", r.control}}))) == "LeaseLost");
    const auto p = r.poll();
    CHECK((*find_event(p, "ManualTakeover"))["data"]["what"].as_string() == "move" && (*find_event(p, "ControlChanged"))["data"]["reason"].as_string() == "takeover");
    CHECK((*find_event(p, "ManualTakeover"))["data"]["held"].as_bool());
    CHECK(r.row().mode == "active");
    // Nobody to take over from: told all the same, so that the plugin sees that the player is still busy.
    const auto busy = [&](api::Input what) {
        r.host->player_acted(what);
        const auto seen = r.poll();
        CHECK(!find_event(seen, "ControlChanged") && r.row().mode == "active");
        const auto* told = find_event(seen, "ManualTakeover");
        if (told) CHECK(!(*told)["data"]["held"].as_bool(true) && (*told)["data"]["what"].as_string() == "skill");
        return told != nullptr;
    };
    r.wait(1000);
    CHECK(busy(api::Input::skill));
    CHECK(!busy(api::Input::skill)); // once a second
    r.wait(1000);
    CHECK(busy(api::Input::skill));

    // A drink the server already has is not called off.
    r.acquire();
    r.submit("p", "use_item", potion);
    r.game.cancel_works = false;
    r.host->player_acted(api::Input::item);
    CHECK(r.state("p") == "Sent");
    r.game.answers[r.lookup("p")["ticketId"].as_string()] = {api::Progress::confirmed, "", Json()};
    r.pump();
    CHECK(r.state("p") == "Confirmed" && !r.row().controls);

    r.acquire();
    r.host->pause("bot");
    CHECK(std::exchange(r.game.closes_windows, false));
    CHECK(r.row().state == "Paused" && code(r.call(1, "control.acquire")) == "LeaseLost");
    r.poll();
    r.host->start("bot");
    CHECK(find_event(r.poll(), "Resumed")); // the plugin cannot know otherwise that it may ask again
    r.host->start("bot");
    CHECK(!find_event(r.poll(), "Resumed"));
    // The plugin's own start / pause key while the host has it paused.
    CHECK(r.call(1, "input.register_action", J(R"({"actionId":"toggle","label":"T","defaultKey":"Ctrl+F9"})"))["ok"].as_bool());
    CHECK(r.call(1, "input.register_action", J(R"({"actionId":"mark","label":"M","defaultKey":"Ctrl+F8"})"))["ok"].as_bool());
    r.host->pause("bot");
    r.poll();
    CHECK(r.host->key_pressed("Ctrl+F9", false) && r.row().state == "Paused"); // a script may not end a pause
    CHECK(r.host->key_pressed("Ctrl+F8", true) && r.row().state == "Paused");  // nor may another of its keys
    auto keys = r.poll();
    CHECK(!find_event(keys, "Resumed") && find_event(keys, "HotkeyTriggered"));
    CHECK(r.host->key_pressed("Ctrl+F9", true) && r.row().state != "Paused");
    keys = r.poll();
    CHECK(find_event(keys, "Resumed") && !find_event(keys, "HotkeyTriggered")); // or the plugin would pause again
    CHECK(r.host->key_pressed("Ctrl+F9", true) && find_event(r.poll(), "HotkeyTriggered"));
    r.acquire();
    CHECK(r.row().controls);
    r.host->emergency_stop();
    CHECK(!r.row().controls && r.row().mode == "observe" && code(r.call(1, "control.acquire")) == "Forbidden");
    CHECK(r.host->connected("bot") && r.game.closes_windows);
}

void money() {
    Rig r;
    r.ready();
    const auto buy = [&](const std::string& op, std::int64_t price, const std::string& cap = "10000000") {
        r.beat();
        r.game.price = {true, price};
        r.submit(op, "shop_buy", purchase(1, 1, cap));
        return r.lookup(op)["state"].as_string();
    };
    const auto reason = [&](const std::string& op) { return r.lookup(op)["reason"].as_string(); };
    const auto settle = [&](const std::string& op, api::Polled how) {
        r.game.answers[r.lookup(op)["ticketId"].as_string()] = std::move(how);
        r.pump();
    };
    r.game.money = 10000000;
    CHECK(buy("huge", 5000000) == "Rejected" && reason("huge").starts_with("BudgetExceeded"));
    CHECK(buy("cap", 200, "100") == "Rejected");
    r.game.price.known = false;
    r.submit("blind", "shop_buy", purchase(1, 1));
    CHECK(reason("blind") == "BudgetExceeded: the price is not known");
    CHECK(r.game.started.empty());

    CHECK(buy("a", 30000) == "Sent");
    CHECK(r.host->plugins()[0].spent == 30000); // on its way counts
    CHECK(code(r.submit("b", "shop_buy", purchase(1, 1))) == "PendingReconciliation"); // while the first is open
    CHECK(r.submit("a", "shop_buy", purchase(1, 1, "10000000"))["result"]["duplicate"].as_bool());
    settle("a", {api::Progress::confirmed, "", J(R"({"spent":28000})")});
    CHECK(r.lookup("a")["result"]["spent"].as_number() == 28000); // what the game said of the end goes to the plugin
    CHECK(r.store.kept.spent.size() == 1 && r.store.kept.spent.begin()->second == 28000);
    CHECK(r.store.kept.spent.begin()->first.find("acc") == std::string::npos);
    CHECK(r.host->plugins()[0].spent == 28000);
    CHECK(buy("c", 22001) == "Rejected" && buy("d", 22000) == "Sent");
    settle("d", {api::Progress::rejected, "ServerRefused", Json()}); // given back
    CHECK(r.host->plugins()[0].spent == 28000);
    CHECK(buy("e", 22000) == "Sent");
    settle("e", {api::Progress::confirmed, "", Json()}); // no evidence of the sum: the quoted one counts
    CHECK(buy("f", 1) == "Rejected" && r.store.kept.spent.begin()->second == 50000);
    r.host->set_limits({30000, 50000, 5000});
    r.game.money = 6000;
    CHECK(buy("g", 1001) == "Rejected" && buy("h", 1000) == "Sent");
    settle("h", {api::Progress::confirmed, "", Json()});

    // Free trips need no price, paid ones do; both share the budget.
    r.game.price.known = false;
    r.beat();
    CHECK(r.submit("free", "navigate", R"({"map":"geffen","x":1,"y":2})")["result"]["state"].as_string() == "Queued" && r.state("free") == "Sent");
    settle("free", {api::Progress::confirmed, "", Json()});
    CHECK(r.submit("paid", "navigate", R"({"map":"geffen","x":1,"y":2,"maxZeny":500})")["result"]["state"].as_string() == "Rejected");

    // Whoever has control is told what the limits still allow.
    const auto told = [](Rig& rig) {
        const auto said = rig.call(1, "control.heartbeat", Json(Json::Object{{"controlEpoch", rig.control}}))["result"];
        return std::pair{said["payLeft"].as_number(-1), said["payOnce"].as_number(-1)};
    };
    CHECK((told(r) == std::pair{1000.0, 1000.0})); // 6000 in the purse, 5000 to be left
    r.game.money = 1000000;
    CHECK((told(r) == std::pair{49000.0, 30000.0})); // 1000 of 50000 are spent
    r.game.money = 100;
    CHECK((told(r) == std::pair{0.0, 0.0}));

    // The budget is the player's, not the program's: a restart of the client does not refill it.
    r.game.money = 1000000;
    r.game.price = {true, 30000};
    r.beat();
    r.submit("i", "shop_buy", purchase(1, 1));
    settle("i", {api::Progress::confirmed, "", Json()});
    Rig again;
    again.store.kept = r.store.kept;
    again.ready();
    again.game.price = {true, 20000};
    again.game.money = 1000000;
    again.submit("j", "shop_buy", purchase(1, 1));
    CHECK(again.lookup("j")["reason"].as_string() == "BudgetExceeded: over the player's limit in total");

    Rig poor;
    poor.store.kept.limits = {};
    poor.ready();
    poor.game.price = {true, 1};
    CHECK((told(poor) == std::pair{0.0, 0.0}));
    poor.submit("k", "shop_buy", purchase(1, 1));
    CHECK(poor.state("k") == "Rejected"); // no limit set: nothing may be spent
}

void purchase_then_crash() {
    Rig r;
    r.ready();
    r.submit("buy", "shop_buy", purchase(5, 20));
    CHECK(r.state("buy") == "Sent");
    r.game.cancel_works = false;
    r.launcher.programs[0]->alive = false;
    r.launcher.programs[0]->code = 9;
    r.wire->gone.push_back({1, "gone"});
    r.pump();
    ++r.game.session; // and out to character select
    r.game.character.clear();
    r.game.value("session", R"({"scene":"login"})");
    r.pump();
    r.wait(1100);
    CHECK(r.launcher.infos.size() == 2);
    ++r.game.session;
    r.game.character = "server/acc/char2"; // someone else first
    r.game.value("session", R"({"scene":"map","connected":true,"ready":true,"map":"prontera"})");
    CHECK(r.hello(1, "bot", r.launcher.infos[1].token)["result"]["pendingOperations"].as_array().empty());
    CHECK(code(r.call(1, "action.lookup", J(R"({"operationId":"buy"})"))) == "NotFound");
    ++r.game.session;
    r.game.character = "server/acc/char1";
    r.pump();
    const auto pending = r.call(1, "action.pending")["result"]["operations"].as_array();
    CHECK(pending.size() == 1 && pending[0]["state"].as_string() == "Unknown" && pending[0]["operationId"].as_string() == "buy");
    r.welcome = J(R"({"generation":2})");
    r.session = 4;
    r.map = 4;
    CHECK(r.call(1, "profile.commit", Rig::commit("again", "active", 1))["result"]["status"].as_string() == "pending_operations");
    r.pump();
    // Money gone but no potions: nobody can tell, so it stays closed until the player has looked.
    r.game.money = 99900;
    r.wait(3200);
    CHECK(r.state("buy") == "Unknown");
    r.game.keyed("bag", {{"2", R"({"index":2,"itemId":501,"amount":15})"}});
    r.wait(600);
    CHECK(r.state("buy") == "Confirmed" && r.store.kept.spent.begin()->second == 100);
    CHECK(r.row().mode == "active" && r.call(1, "profile.status", J(R"({"candidateId":"again"})"))["result"]["status"].as_string() == "committed");
}

// A purchase must never be made twice because its answer was slow.
void late_answers() {
    struct Case {
        const char *kind, *args;
    };
    const Case cases[] = {{"shop_buy", R"({"shopKey":"s1","revision":1,"items":[{"itemId":501,"amount":5,"unitPrice":20}],"maxTotal":100})"},
                          {"shop_sell", R"({"shopKey":"s1","revision":1,"items":[{"index":2,"itemId":501,"fingerprint":"f","amount":1}]})"},
                          {"repair", R"({"target":"50:79","maxTotal":500})"},
                          {"navigate", R"({"map":"geffen","x":1,"y":2,"maxZeny":500})"},
                          {"storage_put", R"({"index":2,"itemId":501,"fingerprint":"f","amount":1})"},
                          {"storage_take", R"({"index":2,"itemId":501,"fingerprint":"f","amount":1})"},
                          {"cart_put", R"({"index":2,"itemId":501,"fingerprint":"f","amount":1})"},
                          {"refine_do", R"({"index":2,"itemId":501,"fingerprint":"f","material":984,"maxTotal":500})"},
                          {"barter_buy", R"({"shopKey":"s1","revision":1,"rows":[{"row":0,"itemId":984,"amount":1}],"maxTotal":500})"},
                          {"card_insert", R"({"index":2,"itemId":501,"fingerprint":"f","cardIndex":8,"cardItemId":4003})"},
                          {"allocate_stat", R"({"stat":"str","amount":1})"}};
    for (const auto& c : cases) {
        for (const char* end : {"confirmed", "refused", "evidence", "session"}) {
            Rig r;
            r.game.action_names.insert(r.game.action_names.end(), {"cart_put", "allocate_stat", "refine_do", "barter_buy", "card_insert"});
            r.ready();
            r.game.cancel_works = false;
            const auto alive = [&](double ms) {
                for (double left = ms; left > 0; left -= 300) {
                    r.wait(300);
                    r.beat();
                }
            };
            r.submit("a", c.kind, c.args);
            CHECK(r.state("a") == "Sent");
            r.game.answers["t1"] = {api::Progress::unknown, "", Json()}; // no trace of it any more
            alive(9900);
            CHECK(r.state("a") == "Unknown"); // 5 s of silence prove nothing
            CHECK(code(r.submit("b", c.kind, c.args)) == "PendingReconciliation" && r.game.started.size() == 1);
            const std::string how = end;
            if (how == "confirmed" || how == "refused") {
                r.game.answers["t1"] = {how == "confirmed" ? api::Progress::confirmed : api::Progress::rejected, "", Json()}; // at 10 s
                alive(900);
                CHECK(r.state("a") == (how == "confirmed" ? "Confirmed" : "Rejected"));
                CHECK(r.game.started.size() == 1);
            } else if (how == "evidence" && (std::string(c.kind).starts_with("storage_") || std::string(c.kind) == "cart_put")) {
                alive(3000); // 13 s
                CHECK(r.state("a") == "Unknown");
                alive(3000); // Things moved cost nothing: the server does not take it, and does not say so.
                CHECK(r.lookup("a")["reason"].as_string() == "NoEffect");
                CHECK(code(r.submit("b", c.kind, c.args)) != "PendingReconciliation");
            } else if (how == "evidence") {
                alive(60000);
                CHECK(r.state("a") == "Unknown");
                if (std::string(c.kind) != "shop_buy") continue;
                r.game.money -= 100;
                alive(900);
                CHECK(r.state("a") == "Unknown"); // the money alone may have gone elsewhere
                r.game.keyed("bag", {{"2", R"({"index":2,"itemId":501,"amount":15})"}});
                alive(900);
                CHECK(r.lookup("a")["reason"].as_string() == "Reconciled" && r.store.kept.spent.begin()->second == 100);
            } else {
                ++r.game.session;
                r.wait(2900);
                CHECK(r.state("a") == "Unknown"); // its state is not whole yet
                r.wait(700);
                CHECK(r.state("a") == "Rejected" && r.store.kept.spent.empty());
            }
        }
    }
    { // Whether the smith tried shows in the material. How it ended does not, and is not made up.
        Rig r;
        r.game.action_names.push_back("refine_do");
        r.game.keyed("bag", {{"2", R"({"index":2,"itemId":1201,"amount":1})"}, {"8", R"({"index":8,"itemId":984,"amount":3})"}});
        r.ready();
        r.game.cancel_works = false;
        r.submit("a", "refine_do", R"({"index":2,"itemId":1201,"fingerprint":"f","material":984,"maxTotal":100})");
        r.game.answers["t1"] = {api::Progress::unknown, "MapChanged", J(R"({"spent":1})")};
        r.wait(600);
        CHECK(r.state("a") == "Unknown");
        r.game.money -= 100;
        r.game.keyed("bag", {{"8", R"({"index":8,"itemId":984,"amount":2})"}}); // and the thing is gone: it broke
        for (int i = 0; i < 20; ++i) r.wait(300), r.beat(); // an answer that is only late would still come
        CHECK(r.state("a") == "Confirmed" && r.lookup("a")["reason"].as_string() == "Reconciled" && !r.lookup("a").has("result"));
        CHECK(r.game.started.size() == 1 && r.store.kept.spent.begin()->second == 100);
    }
    // A potion may be drunk again.
    Rig r;
    r.ready();
    r.game.cancel_works = false;
    r.submit("p", "use_item", potion);
    r.wait(12500);
    CHECK(r.lookup("p")["reason"].as_string() == "NoEffect");
}

void paid_in_a_dialog() {
    const auto pay = [](Rig& r, const std::string& op, int spent, api::Progress how = api::Progress::confirmed) {
        r.beat();
        r.submit(op, "dialog_choose", R"({"step":1,"option":0,"text":"Yes"})");
        CHECK(r.state(op) == "Sent");
        r.game.money -= spent;
        r.game.answers[r.lookup(op)["ticketId"].as_string()] = {how, "", J(R"({"spent":)" + std::to_string(spent) + "}")};
        r.pump();
    };
    Rig r;
    r.ready();
    pay(r, "a", 30000);
    CHECK(r.store.kept.spent.begin()->second == 30000 && r.row().state == "Active" && r.row().controls);
    r.game.price = {true, 20001};
    r.submit("buy", "shop_buy", purchase(1, 1));
    CHECK(r.lookup("buy")["reason"].as_string() == "BudgetExceeded: over the player's limit in total"); // both count together
    pay(r, "b", 20000);
    CHECK(r.row().controls); // up to the limit, not over it
    r.beat();
    const auto stops = r.game.automation_stops;
    r.submit("c", "dialog_choose", R"({"step":2,"option":0,"text":"Yes"})");
    r.game.money -= 1;
    r.game.answers[r.lookup("c")["ticketId"].as_string()] = {api::Progress::confirmed, "", J(R"({"spent":1})")};
    r.post(1, "action.submit", r.order("next", "set_sitting", R"({"sitting":true})"));
    const auto sent = r.game.started.size();
    r.pump();
    CHECK(r.state("c") == "Confirmed" && r.store.kept.spent.begin()->second == 50001);
    CHECK(r.row().state == "Paused" && !r.row().controls && !r.row().last_error.empty() && r.game.automation_stops == stops + 1);
    CHECK(r.game.started.size() == sent); // nothing more goes out, not even in that frame
    CHECK(code(r.call(1, "control.acquire")) == "LeaseLost" && r.host->connected("bot"));
    r.host->start("bot");
    CHECK(r.row().state == "Active" && r.row().last_error.empty()); // the player may go on
    r.acquire();
    pay(r, "d", 1);
    CHECK(r.row().state == "Paused"); // and is asked again at the next payment
    CHECK(r.row().last_error.find("設定.yaml") == std::string::npos);
    // Paused for the limits, it goes on when they allow it; paused by the player it waits for the player.
    r.host->set_limits({20000, 0, 0});
    CHECK(r.row().state == "Paused");
    r.host->set_limits({20000, 100000, r.game.money + 1});
    CHECK(r.row().state == "Paused");
    r.host->set_limits({20000, 100000, 0});
    CHECK(r.row().state == "Active" && r.row().last_error.empty() && r.row().spent == 0);
    r.host->pause("bot");
    r.host->set_limits({20000, 200000, 0});
    CHECK(r.row().state == "Paused");
    // From the settings file: other limits, the same budget.
    r.host->start("bot");
    r.acquire();
    r.host->replace_limits({20000, 100, 0});
    pay(r, "e", 101);
    CHECK(r.row().state == "Paused" && r.row().spent == 101);
    r.host->replace_limits({20000, 50, 0});
    CHECK(r.row().state == "Paused" && r.row().spent == 101); // lowered
    r.host->replace_limits({10000, 101, 0});
    CHECK(r.row().state == "Paused" && r.row().spent == 101); // no room yet
    r.host->replace_limits({20000, 1000, r.game.money + 1});
    CHECK(r.row().state == "Paused");
    r.host->replace_limits({20000, 1000, 0});
    CHECK(r.row().state == "Active" && r.row().spent == 101 && r.host->limits().max_total == 1000);

    Rig poor;
    poor.setup.settings_source = "設定.yaml";
    poor.ready();
    poor.game.money = 5100;
    pay(poor, "a", 100);
    CHECK(poor.row().controls);
    pay(poor, "b", 1);
    CHECK(poor.row().state == "Paused" && !poor.row().controls && poor.row().last_error.find("「設定.yaml」") != std::string::npos);

    // Neither the end of the step nor its being called off hides what was paid.
    for (const auto how : {api::Progress::rejected, api::Progress::cancelled, api::Progress::unknown}) {
        Rig q;
        q.ready();
        pay(q, "a", 60000, how);
        CHECK(q.row().state == "Paused");
        q.game.answers["t1"] = {api::Progress::unknown, "", Json()};
        q.wait(7000);
        CHECK(q.store.kept.spent.begin()->second == 60000);
    }
    // A priced purchase that was allowed does not stop anything.
    Rig fine;
    fine.ready();
    fine.game.money = 5100;
    fine.submit("a", "shop_buy", purchase(5, 20));
    fine.game.money = 5000;
    fine.game.answers["t1"] = {api::Progress::confirmed, "", J(R"({"spent":100})")};
    fine.pump();
    CHECK(fine.state("a") == "Confirmed" && fine.row().controls);
}

void unknown_purchase_waits_for_the_player() {
    Rig r({"bot"}, false);
    r.open();
    r.pump();
    r.welcome = r.hello(1, "bot", r.launcher.infos[0].token)["result"];
    r.call(1, "profile.commit", Rig::commit("one", "active", 0));
    CHECK(r.row().awaiting == "go" && !r.row().asked_id.empty() && r.row().mode == "observe" && code(r.call(1, "control.acquire")) == "Forbidden");
    r.host->confirm_active("bot", true);
    r.acquire();
    r.submit("buy", "shop_buy", purchase(5, 20));
    r.game.answers["t1"] = {api::Progress::unknown, "", Json()};
    r.game.money -= 100;
    r.wait(6000);
    CHECK(r.state("buy") == "Unknown");
    r.host->emergency_stop();
    r.call(1, "profile.commit", Rig::commit("two", "active", 1));
    CHECK(r.row().awaiting.find("1 筆") != std::string::npos);
    r.host->confirm_active("bot", true);
    CHECK(r.lookup("buy")["reason"].as_string() == "ClosedByPlayer" && r.store.kept.spent.begin()->second == 100);
    CHECK(r.row().mode == "active");

    // Allowed beforehand (--plugin-allow-active): the player can still settle it, or nothing could end it.
    Rig pre;
    pre.ready();
    pre.submit("buy", "shop_buy", purchase(5, 20));
    pre.game.answers["t1"] = {api::Progress::unknown, "", Json()};
    pre.game.money -= 100;
    pre.wait(6000);
    CHECK(pre.state("buy") == "Unknown");
    auto epoch = int(pre.call(1, "profile.status")["result"]["profileEpoch"].as_number());
    pre.call(1, "profile.commit", Rig::commit("down", "observe", epoch));
    CHECK(pre.row().mode == "observe");
    epoch = int(pre.call(1, "profile.status")["result"]["profileEpoch"].as_number());
    CHECK(pre.call(1, "profile.commit", Rig::commit("again", "active", epoch))["result"]["status"].as_string() == "pending_operations");
    CHECK(pre.row().awaiting.find("1 筆") != std::string::npos);
    pre.wait(200000); // this question has no end of its own
    pre.host->confirm_active("bot", true);
    CHECK(pre.lookup("buy")["reason"].as_string() == "ClosedByPlayer" && pre.row().mode == "active");
    pre.acquire();
    pre.profile = int(pre.call(1, "profile.status")["result"]["profileEpoch"].as_number());
    pre.submit("more", "shop_buy", purchase(1, 1));
    CHECK(pre.state("more") == "Sent"); // the player has looked: trade goes on
}

// --plugin-allow-active is a yes given before the game: the emergency stop takes it back too, or the plugin
// would switch itself on again in the next frame.
void emergency_ends_the_yes_given_beforehand() {
    Rig r;
    r.ready();
    r.host->emergency_stop();
    CHECK(r.row().mode == "observe" && !r.row().controls);
    const auto epoch = int(r.call(1, "profile.status")["result"]["profileEpoch"].as_number());
    CHECK(r.call(1, "profile.commit", Rig::commit("again", "active", epoch))["result"]["status"].as_string() == "awaiting_confirmation");
    CHECK(r.row().mode == "observe" && code(r.call(1, "control.acquire")) == "Forbidden");
    r.host->confirm_active("bot", true);
    CHECK(r.row().mode == "active" && r.call(1, "control.acquire")["ok"].as_bool());
}

// What is on its way to the server counts as spent in the file from the moment it is sent: a client that ends
// or dies before the answer must not hand the same zeny out again.
void budget_outlives_the_client() {
    Rig r;
    r.ready();
    r.game.price = {true, 30000};
    r.game.money = 1000000;
    r.submit("a", "shop_buy", purchase(1, 1));
    CHECK(r.state("a") == "Sent" && r.store.kept.spent.size() == 1 && r.store.kept.spent.begin()->second == 30000);
    Rig again; // the client died here
    again.store.kept = r.store.kept;
    again.ready();
    again.game.price = {true, 20001};
    again.game.money = 1000000;
    again.submit("b", "shop_buy", purchase(1, 1));
    CHECK(again.lookup("b")["reason"].as_string() == "BudgetExceeded: over the player's limit in total");
    r.game.answers["t1"] = {api::Progress::rejected, "ServerRefused", Json()};
    r.pump();
    CHECK(r.state("a") == "Rejected" && r.store.kept.spent.empty()); // given back in the file too
    r.beat();
    r.submit("c", "shop_buy", purchase(1, 1));
    r.game.answers["t2"] = {api::Progress::confirmed, "", J(R"({"spent":29000})")};
    r.pump();
    CHECK(r.store.kept.spent.begin()->second == 29000); // the sum paid takes the place of the one set aside
    r.host->set_limits({30000, 50000, 5000});
    CHECK(r.store.kept.spent.empty());
}

// Refusals that cost the plugin nothing must not fill the memory and slow every frame down.
void ledger_is_bounded() {
    Rig r;
    r.store.kept.limits = {};
    r.ready();
    r.game.price = {true, 1};
    int kept = 0;
    std::string last;
    for (int i = 0; i < 12000 && last != "RateLimited"; ++i) {
        r.post(1, "action.submit", r.order("x" + std::to_string(i), "shop_buy", purchase(1, 1)));
        if (i % 40) continue;
        r.beat();
        r.wire->out[1].clear();
        const auto reply = r.submit("y" + std::to_string(i), "shop_buy", purchase(1, 1));
        last = code(reply), kept = i;
    }
    CHECK(last == "RateLimited" && kept > 2000);
}

void profiles() {
    Rig r({"bot"}, false);
    r.open();
    r.pump();
    r.welcome = r.hello(1, "bot", r.launcher.infos[0].token)["result"];
    const auto commit = [&](const std::string& id, const std::string& mode, int expected) { return r.call(1, "profile.commit", Rig::commit(id, mode, expected)); };
    const auto status = [](const Json& reply) { return reply["result"]["status"].as_string(); };
    CHECK(status(commit("o1", "observe", 0)) == "committed" && commit("o1", "observe", 0)["result"]["profileEpoch"].as_number() == 1); // once
    CHECK(code(commit("o2", "observe", 0)) == "StaleEpoch" && code(commit("o1", "active", 1)) == "OperationConflict");
    auto greedy = Rig::commit("g", "observe", 1);
    greedy.set("permissions", J(R"(["act.fly"])"));
    CHECK(code(r.call(1, "profile.commit", greedy)) == "Forbidden");
    CHECK(status(commit("a1", "active", 1)) == "awaiting_confirmation" && r.row().awaiting == "go");
    r.host->confirm_active("bot", false);
    CHECK(status(commit("a1", "active", 1)) == "rejected" && r.row().awaiting.empty()); // asking again does not ask the player again
    commit("a2", "active", 1);
    r.wait(16);
    r.pump(130000);
    CHECK(r.row().awaiting.empty());
    r.host->confirm_active("bot", true);
    CHECK(r.row().mode == "observe"); // too late
    commit("a3", "active", 1);
    r.host->confirm_active("bot", true);
    CHECK(r.row().mode == "active" && r.call(1, "profile.status")["result"]["profileEpoch"].as_number() == 2);
    r.profile = 2;
    r.acquire();
    CHECK(status(commit("a4", "active", 2)) == "committed"); // the same mode needs no question
    CHECK(code(r.submit("x", "stop_attack", "{}")) == "StaleEpoch");
    r.profile = 3;
    r.submit("p", "use_item", potion);
    CHECK(status(commit("a5", "active", 3)) == "pending_operations" && r.call(1, "profile.status")["result"]["profileEpoch"].as_number() == 3);
    r.game.answers["t1"] = {api::Progress::confirmed, "", Json()};
    r.pump();
    CHECK(r.call(1, "profile.status")["result"]["profileEpoch"].as_number() == 4);
    r.beat();
    // Going down works even when the rest of the request is nonsense.
    auto broken = Rig::commit("b", "observe", 77);
    CHECK(code(r.call(1, "profile.commit", broken)) == "StaleEpoch" && r.row().mode == "observe" && !r.row().controls);
    CHECK(status(commit("a3", "active", 1)) == "committed" && r.row().mode == "observe"); // an old yes does not count again
    // A yes waiting for a trade must not come through after the emergency stop.
    CHECK(status(commit("a6", "active", 4)) == "awaiting_confirmation");
    r.host->emergency_stop();
    r.host->confirm_active("bot", true);
    CHECK(r.row().mode == "observe");
}

void login() {
    Rig r;
    r.ready(false);
    const auto secret = [] { return J(R"({"user":"eva","password":"hunter2"})"); };
    CHECK(code(r.call(1, "session.login", secret())) == "Unsupported" && r.game.logins.empty()); // in the map
    r.game.value("session", R"({"scene":"login"})");
    CHECK(r.call(1, "session.login", secret())["ok"].as_bool() && r.game.logins.at(0).second.find("hunter2") != std::string::npos);
    r.game.login_error = "InvalidParams: hunter2 is wrong";
    const auto shared = secret();
    const auto refused = r.call(1, "session.login", shared);
    CHECK(shared["password"].as_string() == std::string(7, '\0')); // wiped after use
    CHECK(code(refused) == "InvalidParams" && refused.dump().find("hunter2") == std::string::npos);
    r.game.login_error.clear();
    const auto odd = r.call(1, "session.login", J(R"({"hunter2":"x"})"));
    CHECK(code(odd) == "InvalidParams" && odd.dump().find("hunter2") == std::string::npos);
    CHECK(code(r.call(1, "session.submit_pin", J("{}"))) == "InvalidParams" && r.call(1, "session.submit_pin", J(R"({"pin":"1234"})"))["ok"].as_bool());
    CHECK(r.call(1, "char.create", J(R"({"slot":0,"name":"Eva","race":0,"sex":"F","hairStyle":1,"hairColor":2})"))["ok"].as_bool());
    CHECK(code(r.call(1, "char.delete", J(R"({"slot":0})"))) == "Unsupported");
    r.host->set_permission("bot", "act.char.select", false);
    CHECK(code(r.call(1, "char.select", J(R"({"slot":0})"))) == "Forbidden");
    for (const auto& line : r.logs) CHECK(line.find("hunter2") == std::string::npos && line.find("1234") == std::string::npos);
}

void queries() {
    Rig r;
    r.ready(false);
    CHECK(r.call(1, "query.path", J(R"({"mapEpoch":1,"from":[1,2],"to":[3,4],"maxNodes":100})"))["ok"].as_bool());
    CHECK(code(r.call(1, "query.path", J(R"({"mapEpoch":2})"))) == "StaleEpoch" && code(r.call(1, "query.los", J("{}"))) == "InvalidParams");
    CHECK(code(r.call(1, "query.shop_quote", J("{}"))) == "Unsupported");
    r.game.query_error = "BudgetExceeded: maxNodes";
    CHECK(code(r.call(1, "query.route", J("{}"))) == "BudgetExceeded");
    r.game.query_error.clear();
    std::string ids = "1";
    for (int i = 2; i <= 129; ++i) ids += "," + std::to_string(i);
    CHECK(code(r.call(1, "query.catalog", J(R"({"domain":"item","ids":[)" + ids + "]}"))) == "InvalidParams");
    // A burst is spread over frames and does not hold up the heartbeat.
    r.game.query_calls = 0;
    std::vector<std::uint64_t> asked;
    for (int i = 0; i < 10; ++i) asked.push_back(r.post(1, "query.route", J("{}")));
    const auto release = r.post(1, "control.release", J(R"({"controlEpoch":1})"));
    r.pump();
    CHECK(r.game.query_calls == 4 && !r.answer(1, release).is_null() && r.answer(1, asked[5]).is_null());
    r.pump();
    r.pump();
    CHECK(r.game.query_calls == 10 && !r.answer(1, asked[9]).is_null());
}

void screen() {
    Rig r({"bot", "other"});
    r.ready(false);
    r.hello(2, "other", r.launcher.infos[1].token);
    r.snapshot(R"(["session"])");
    CHECK(r.call(1, "ui.register_panel", J(R"({"panelId":"main","title":"Agent","controls":[{"id":"go","type":"button","label":"Go"}]})"))["ok"].as_bool());
    CHECK(r.call(1, "ui.update_panel", J(R"({"panelId":"main","revision":3,"rows":[{"type":"text","text":"a"}]})"))["ok"].as_bool());
    CHECK(code(r.call(1, "ui.update_panel", J(R"({"panelId":"main","revision":3,"rows":[]})"))) == "StaleRevision");
    CHECK(code(r.call(2, "ui.update_panel", J(R"({"panelId":"main","revision":4,"rows":[]})"))) == "InvalidParams"); // not its panel
    CHECK(r.host->panels().size() == 1 && r.host->panels()[0].revision == 3 && r.host->panels()[0].plugin_id == "bot");
    r.host->panel_control("bot", "main", "go", 3, "");
    r.host->panel_control("bot", "main", "stop", 3, "");
    r.host->panel_control("bot", "main", "go", 9, "");
    CHECK(r.call(1, "cmd.register", J(R"({"name":"/Agent","help":"h"})"))["ok"].as_bool());
    for (const char* taken : {"gps", "PLUGIN"}) CHECK(code(r.call(1, "cmd.register", Json(Json::Object{{"name", taken}}))) == "InvalidParams");
    CHECK(code(r.call(2, "cmd.register", J(R"({"name":"agent"})"))) == "InvalidParams");
    CHECK(r.host->local_command("/agent reload now") && !r.host->local_command("/agents") && !r.host->local_command("agent"));
    CHECK(r.call(1, "input.register_action", J(R"({"actionId":"pause","label":"P","defaultKey":"ctrl+F9"})"))["ok"].as_bool());
    CHECK(code(r.call(2, "input.register_action", J(R"({"actionId":"p","label":"P","defaultKey":"Ctrl+F9"})"))) == "InvalidParams");
    CHECK(code(r.call(2, "input.register_action", J(R"({"actionId":"p","label":"P","defaultKey":"Shift+Ctrl+F12"})"))) == "InvalidParams");
    CHECK(r.host->key_pressed("Ctrl+F9", true) && !r.host->key_pressed("F9", true));
    r.host->set_stop_key("CTRL + F10"); // where the player has put the emergency stop
    CHECK(code(r.call(2, "input.register_action", J(R"({"actionId":"p","label":"P","defaultKey":"Ctrl+F10"})"))) == "InvalidParams");
    CHECK(r.call(2, "input.register_action", J(R"({"actionId":"p","label":"P","defaultKey":"Ctrl+F11"})"))["ok"].as_bool() && r.host->key_pressed("Ctrl+F11", true));
    r.host->set_stop_key("CTRL + F11"); // moved onto a key a plugin has
    CHECK(!r.host->key_pressed("Ctrl+F11", true) && r.host->key_pressed("Ctrl+F9", true));
    const auto p = r.poll();
    int clicks = 0;
    for (const auto& e : p["result"]["events"].as_array()) clicks += e["type"].as_string() == "UiControlTriggered";
    CHECK(clicks == 1 && (*find_event(p, "LocalCommand"))["data"]["args"].as_array().size() == 2 && find_event(p, "HotkeyTriggered"));
    CHECK(r.call(1, "ui.publish_overlay", J(R"({"mapEpoch":1,"marks":[{"shape":"cell","x":1,"y":2}]})"))["ok"].as_bool() && r.host->overlay().as_array().size() == 1);
    ++r.game.map;
    r.pump();
    CHECK(r.host->overlay().is_null());
    CHECK(code(r.call(1, "ui.publish_overlay", J(R"({"mapEpoch":1,"marks":[]})"))) == "StaleEpoch");
    r.launcher.programs[0]->alive = false;
    r.launcher.programs[0]->code = 0;
    r.pump();
    CHECK(r.host->panels().empty() && r.row().state == "Stopped" && !r.host->key_pressed("Ctrl+F9", true));
    CHECK(r.host->local_command("/agent reload")); // still not chat
}

void processes() {
    Rig r;
    r.open();
    r.pump();
    const auto crash = [&](int with) {
        r.launcher.programs.back()->alive = false;
        r.launcher.programs.back()->code = with;
        r.pump();
    };
    crash(3);
    CHECK(r.row().state == "Faulted" && r.launcher.infos.size() == 1);
    r.wait(900);
    CHECK(r.launcher.infos.size() == 1);
    r.wait(200);
    CHECK(r.launcher.infos.size() == 2 && r.launcher.infos[1].token != r.launcher.infos[0].token);
    crash(3);
    r.wait(4900);
    CHECK(r.launcher.infos.size() == 2);
    r.wait(200);
    CHECK(r.launcher.infos.size() == 3);
    crash(3);
    r.wait(40000);
    CHECK(r.launcher.infos.size() == 3 && r.row().last_error.find("停用") != std::string::npos); // three in ten minutes
    r.host->start("bot");
    r.pump();
    CHECK(r.launcher.infos.size() == 4);
    crash(77);
    r.wait(40000);
    CHECK(r.launcher.infos.size() == 4 && r.row().state == "Faulted"); // its settings are wrong: no use trying

    r.host->start("bot");
    r.pump();
    r.wait(15100);
    CHECK(r.launcher.programs.back()->killed && r.row().state == "Faulted"); // never said hello

    r.host->start("bot");
    r.pump();
    CHECK(r.hello(1, "bot", r.launcher.infos.back().token)["ok"].as_bool());
    r.host->stop("bot");
    CHECK(r.row().state == "Quiescing" && r.wire->out[1].back()["cmd"].as_string() == "plugin.shutdown" && r.wire->out[1].back()["params"]["graceMs"].as_number() == 1500);
    CHECK(code(r.call(1, "control.acquire")) == "Forbidden");
    r.wait(1300);
    CHECK(!r.launcher.programs.back()->killed);
    r.wait(300);
    CHECK(r.launcher.programs.back()->killed && r.row().state == "Stopped" && !r.host->connected("bot"));
    const auto launches = r.launcher.infos.size();
    r.wait(2000);
    CHECK(r.launcher.infos.size() == launches);

    r.launcher.error = "no such file";
    r.host->start("bot");
    r.pump();
    CHECK(r.row().state == "Faulted" && r.row().last_error.find("no such file") != std::string::npos);
}

void attaching() {
    Rig r({"bot", "other"});
    r.setup.start_ids.clear();
    r.setup.attach_id = "bot";
    r.setup.attach_token = std::string(64, 'a');
    r.open();
    r.pump();
    CHECK(r.launcher.infos.empty() && r.files.offers.size() == 1 && r.files.offers[0].token == r.setup.attach_token);
    r.wait(60000);
    CHECK(r.row().state == "Waiting"); // as long as it takes
    CHECK(r.hello(1, "bot", r.files.offers[0].token)["result"]["generation"].as_number() == 1 && r.files.withdrawn == 1);
    r.host->offer_attach("other");
    CHECK(!r.row("other").last_error.empty());
    r.wire->gone.push_back({1, "gone"});
    r.pump();
    CHECK(r.files.offers.size() == 2 && r.files.offers[1].token != r.files.offers[0].token);
    CHECK(code(r.hello(2, "bot", r.files.offers[0].token)) == "AuthFailed");
    CHECK(r.hello(3, "bot", r.files.offers[1].token)["result"]["generation"].as_number() == 2);
    r.host->stop("bot");
    r.pump();
    r.wire->gone.push_back({3, "gone"});
    r.pump();
    CHECK(r.row().state == "Stopped" && r.files.offers.size() == 2);
    r.host->offer_attach("other");
    r.pump();
    CHECK(r.files.offers.size() == 3 && r.files.offers[2].plugin_id == "other");
    r.host->stop("other");
    CHECK(r.files.withdrawn == 3 && r.row("other").state == "Stopped");
    r.host->start("other"); // a restart waits again
    r.pump();
    CHECK(r.files.offers.size() == 4 && r.launcher.infos.empty());
    r.host->start_own("other"); // waiting already: nothing changes
    CHECK(r.row("other").state == "Waiting");
    r.host->stop("other");
    r.host->start_own("other"); // the player's "start": launched here
    r.pump();
    CHECK(r.files.offers.size() == 4 && r.launcher.infos.size() == 1 && r.row("other").state == "Handshaking");
}

} // namespace

int main() {
    nothing_without_plugins();
    handshake();
    required_permission_missing();
    snapshots();
    one_frame_one_view();
    long_poll();
    permissions();
    access_revoked();
    pages();
    map_and_session();
    tickets();
    movement_and_lanes();
    time_limits();
    lease();
    takeover();
    money();
    purchase_then_crash();
    late_answers();
    paid_in_a_dialog();
    unknown_purchase_waits_for_the_player();
    emergency_ends_the_yes_given_beforehand();
    budget_outlives_the_client();
    ledger_is_bounded();
    profiles();
    login();
    queries();
    screen();
    processes();
    attaching();
    if (!failures) std::cout << "plugin host ok\n";
    return failures ? 1 : 0;
}
