#include "plugins/plugin_host_core.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>

#ifdef _WIN32
#include <process.h>
static int process_id() { return _getpid(); }
#else
#include <unistd.h>
static int process_id() { return int(getpid()); }
#endif

namespace client::plugins {

namespace {

constexpr int requests_per_frame = 64, queries_per_frame = 4; // of all plugins; of one plugin
constexpr std::size_t envelope_bytes = 1024;                  // around "sections", without the header members

class CostTimer { // adds the time until its end to ms
public:
    explicit CostTimer(double& ms) : ms_(ms) {}
    ~CostTimer() { ms_ += std::chrono::duration<double, std::milli>(std::chrono::steady_clock::now() - from_).count(); }
    CostTimer(const CostTimer&) = delete;
    CostTimer& operator=(const CostTimer&) = delete;

private:
    double& ms_;
    std::chrono::steady_clock::time_point from_ = std::chrono::steady_clock::now();
};

const std::vector<std::string>& storage_permissions() {
    static const std::vector<std::string> list{"act.storage.deposit", "act.storage.withdraw"};
    return list;
}

// One of these is needed for a section of 266 §13; an empty list: free. Null: no such section.
const std::vector<std::string>* section_permissions(const std::string& name) {
    static const std::map<std::string, std::vector<std::string>> table{
        {"session", {}},
        {"login", {}},
        {"self", {"read.self"}},
        {"status", {"read.self"}},
        {"units", {"read.world"}},
        {"ground_items", {"read.world"}},
        {"hazards", {"read.world"}},
        {"bag", {"read.bag"}},
        {"cart", {"read.bag"}},
        {"skills", {"read.skills"}},
        {"party", {"read.party"}},
        {"party_info", {"read.party"}},
        {"companions", {"read.self"}},
        {"quests", {"read.self"}},
        {"nav", {"read.world"}},
        {"dialog", {"act.dialog"}},
        {"shop", {"act.shop.buy", "act.shop.sell", "act.shop.repair"}},
        {"refine", {"act.refine"}},
        {"storage", storage_permissions()}};
    const auto it = table.find(name);
    return it == table.end() ? nullptr : &it->second;
}

bool any(const Permissions& granted, const std::vector<std::string>& wanted) {
    return wanted.empty() || std::any_of(wanted.begin(), wanted.end(), [&](const auto& p) { return granted.contains(p); });
}

const std::map<std::string, std::string>& login_methods() {
    static const std::map<std::string, std::string> table{{"session.login", "act.session.login"},
                                                          {"session.select_server", "act.session.login"},
                                                          {"session.submit_pin", "act.session.login"},
                                                          {"char.select", "act.char.select"},
                                                          {"char.create", "act.char.create"}};
    return table;
}

void wipe(Json& value) { // passwords and tokens do not stay in freed memory
    if (value.is_string()) {
        auto& text = const_cast<std::string&>(value.as_string());
        secure_zero(text.data(), text.size());
    }
    for (auto& [key, member] : const_cast<Json::Object&>(value.as_object())) wipe(member);
    for (auto& item : const_cast<Json::Array&>(value.as_array())) wipe(item);
}

bool same_text(const std::string& a, const std::string& b) { // time does not tell where they differ
    if (a.size() != b.size() || a.empty()) return false;
    unsigned char different = 0;
    for (std::size_t i = 0; i < a.size(); ++i) different |= static_cast<unsigned char>(a[i] ^ b[i]);
    return different == 0;
}

// "Code: detail" from GamePort, as an error of 266 §10.
Refusal split_error(const std::string& error) {
    static const std::set<std::string> codes{"Forbidden", "Unsupported", "InvalidParams", "RecordTooLarge", "RateLimited", "BudgetExceeded", "StaleRevision", "StaleEpoch", "NotFound", "OperationConflict"};
    const auto colon = error.find(':');
    const auto code = error.substr(0, colon);
    if (!codes.contains(code)) return {"InvalidParams", error};
    const auto detail = colon == std::string::npos ? std::string() : error.substr(std::min(error.size(), colon + 2));
    return {code, detail, code == "RateLimited" || code == "BudgetExceeded" ? 100 : -1};
}

std::optional<std::uint64_t> counter(const Json& v) {
    return whole_number(v, 0, 9007199254740991.0) ? std::optional(std::uint64_t(v.as_number())) : std::nullopt;
}

} // namespace

void HostCore::send(ConnId conn, std::uint64_t request, Json result, bool sensitive) {
    Json reply;
    reply.set("id", request).set("ok", true).set("result", std::move(result));
    auto line = reply.dump();
    if (line.size() > setup_.tuning.response_bytes) return refuse(conn, request, {"RecordTooLarge", "the answer does not fit; ask for less"});
    transport_->reply(conn, request, std::move(line), sensitive);
}

void HostCore::refuse(ConnId conn, std::uint64_t request, const Refusal& r) { transport_->reply(conn, request, error_line(request, r.code, r.message, r.retry_ms), false); }

void HostCore::receive() {
    if (!transport_) return;
    for (auto& r : transport_->take()) {
        r.age_ms = now_ - r.age_ms;
        const auto it = conns_.find(r.conn);
        if (it == conns_.end()) hello(r.conn, r);
        else it->second.waiting.push_back(std::move(r));
    }
    for (const auto& closed : transport_->take_closed()) {
        const auto it = conns_.find(closed.conn);
        if (it == conns_.end()) continue;
        auto& p = *find(it->second.plugin);
        const bool stopping = p.phase == Phase::quiescing;
        log("plugin " + p.manifest.id + ": connection ended (" + closed.why + ")");
        end_connection(p);
        if (stopping) continue; // supervise() finishes it
        if (p.attach) {
            // The token is used up: a new one for whoever connects next (262 §4).
            p.phase = Phase::stopped;
            p.want_start = true;
        } else {
            p.phase = Phase::quiescing;
            p.lost = true;
            p.deadline_ms = now_ + setup_.tuning.grace_ms;
        }
    }

    // A sign of life that arrived in time counts, however late this frame is.
    for (auto& [id, conn] : conns_) {
        if (lease_.plugin.empty() || conn.plugin != lease_.plugin) continue;
        for (const auto& r : conn.waiting) {
            const bool beat = r.cmd == "control.heartbeat" || r.cmd == "api.poll_tick";
            if (beat && counter(r.body["params"]["controlEpoch"]) == control_epoch_ && r.age_ms <= lease_.until_ms) {
                lease_.until_ms = std::max(lease_.until_ms, r.age_ms + setup_.tuning.lease_ms);
            }
        }
    }
    if (!lease_.plugin.empty() && now_ > lease_.until_ms) revoke_lease("expired");

    // Stopping comes first, whatever else is waiting (266 §6).
    for (auto& [id, conn] : conns_) {
        for (auto it = conn.waiting.begin(); it != conn.waiting.end();) {
            bool now = it->cmd == "control.release" || it->cmd == "control.heartbeat";
            if (it->cmd == "action.cancel") { // unless its submit is still waiting in front of it
                const auto& params = it->body["params"];
                now = ledger_.by_operation(character_, conn.plugin, params["operationId"].as_string()) || ledger_.by_id(params["ticketId"].as_string());
            }
            if (now) {
                handle(conn, *it);
                it = conn.waiting.erase(it);
            } else {
                ++it;
            }
        }
    }
    int left = requests_per_frame;
    std::map<ConnId, int> queries;
    for (bool more = true; more && left > 0;) { // in turns
        more = false;
        for (auto& [id, conn] : conns_) {
            if (conn.waiting.empty() || left <= 0) continue;
            if (conn.waiting.front().cmd.starts_with("query.") && ++queries[id] > queries_per_frame) continue;
            auto request = std::move(conn.waiting.front());
            conn.waiting.pop_front();
            handle(conn, request);
            --left;
            more = true;
        }
    }
}

void HostCore::hello(ConnId conn, Transport::Request& r) {
    const auto give_up = [&](const Refusal& why) {
        wipe(r.body);
        refuse(conn, r.id, why);
        transport_->close(conn);
    };
    if (r.cmd != "plugin.hello") return give_up({"AuthFailed", "plugin.hello must come first"});
    Plugin* p = nullptr;
    for (auto& candidate : plugins_) {
        if (same_text(candidate.token, r.body["token"].as_string()) && candidate.manifest.id == r.body["pluginId"].as_string()) p = &candidate;
    }
    if (!p || p->phase != Phase::handshaking) return give_up({"AuthFailed", "the token is not valid or was used before"});
    secure_zero(p->token.data(), p->token.size());
    p->token.clear();
    if (p->attach && setup_.files) setup_.files->withdraw();
    if (r.body["protocolVersion"].as_number(0) != 1) {
        p->last_error = "外掛使用的連線協定版本與這個客戶端不合。";
        if (p->attach) { // a launched program's exit is noticed by supervise()
            p->phase = Phase::stopped;
            p->want_start = true;
        }
        return give_up({"VersionMismatch", "this client speaks protocolVersion 1"});
    }
    transport_->accept(conn);
    p->phase = Phase::active;
    p->conn = conn;
    p->started_ms = now_;
    p->last_error.clear();
    auto& c = conns_[conn];
    c.id = conn;
    c.plugin = p->manifest.id;
    wipe(r.body);

    const auto allowed = granted(*p);
    const auto& t = setup_.tuning;
    Json permissions = Json(Json::Array{}), limits, result;
    for (const auto& a : allowed) permissions.push(a);
    limits.set("requestBytes", t.request_bytes).set("responseBytes", t.response_bytes).set("maxPending", t.max_pending).set("maxBatch", t.max_batch);
    limits.set("maxWaitMs", t.max_wait_ms).set("leaseMs", t.lease_ms).set("dedupWindowMs", t.dedup_ms);
    result.set("protocolVersion", 1).set("clientApi", Json(Json::Object{{"major", 1}, {"minor", 0}})).set("hostPid", process_id());
    result.set("pluginId", c.plugin).set("generation", p->generation).set("sessionEpoch", session_epoch_).set("mapEpoch", map_epoch_);
    result.set("controlEpoch", control_epoch_).set("profileEpoch", p->profile_epoch).set("accessEpoch", p->access_epoch).set("mode", mode(*p));
    result.set("grantedPermissions", permissions).set("capabilities", capabilities()).set("catalogVersion", setup_.asset_version);
    result.set("clientVersion", setup_.client_version).set("instanceId", setup_.instance_id);
    result.set("pendingOperations", pending(*p)["operations"]).set("limits", limits).set("nowMs", std::floor(now_));
    if (allowed.contains("store.own")) {
        const auto text = [](const std::filesystem::path& path) {
            const auto utf8 = path.generic_u8string();
            return std::string(utf8.begin(), utf8.end());
        };
        const auto own = setup_.storage_root / p->manifest.id;
        result.set("configDir", text(own / "config")).set("stateDir", text(own / "state")).set("presetDir", text(p->manifest.folder / "presets"));
        result.set("readOnlyStorage", setup_.read_only_storage);
    }
    send(conn, r.id, result);
    log("plugin " + c.plugin + ": connected");
}

Json HostCore::capabilities() {
    Json out = Json(Json::Array{});
    for (const auto* m : {"api.snapshot", "api.poll_tick", "api.page", "action.check", "action.submit", "action.lookup", "action.pending", "action.cancel",
                          "control.acquire", "control.heartbeat", "control.release", "profile.commit", "profile.status", "ui.register_panel", "ui.update_panel",
                          "ui.publish_overlay", "cmd.register", "input.register_action"}) out.push(m);
    for (const auto& [method, permission] : login_methods()) out.push(method);
    for (const auto& q : game_->queries()) out.push(q);
    for (const auto& s : game_->sections()) {
        if (section_permissions(s)) out.push("section:" + s);
    }
    for (const auto& a : game_->actions()) {
        if (find_action(a)) out.push("action:" + a);
    }
    return out;
}

void HostCore::handle(Conn& conn, Transport::Request& r) {
    auto& p = *find(conn.plugin);
    const auto& cmd = r.cmd;
    const Json& given = r.body["params"];
    const Json params = given.is_null() ? Json(Json::Object{}) : given;
    if (!params.is_object()) return refuse(conn.id, r.id, {"InvalidParams", "params must be an object"});
    if (cmd == "api.snapshot") return snapshot(conn, p, r.id, params);
    if (cmd == "api.poll_tick") return poll_tick(conn, p, r.id, params, r.age_ms);
    if (cmd == "api.page") return page(conn, r.id, params);
    if (cmd.starts_with("query.")) return query(conn, p, r.id, cmd, params);
    if (cmd.starts_with("action.")) return action_call(conn, p, r.id, cmd, params, r.age_ms);
    if (cmd.starts_with("control.")) return control_call(conn, p, r.id, cmd, params);
    if (cmd.starts_with("profile.")) return profile_call(conn, p, r.id, cmd, params);
    if (cmd.starts_with("ui.") || cmd == "cmd.register" || cmd == "input.register_action") return ui_call(conn, p, r.id, cmd, params);
    if (login_methods().contains(cmd)) {
        login_call(conn, p, r.id, cmd, params);
        wipe(const_cast<Json&>(params)); // the same strings as in r.body
        return;
    }
    if (cmd == "plugin.hello") return refuse(conn.id, r.id, {"InvalidParams", "already connected"});
    refuse(conn.id, r.id, {"Unsupported", cmd.empty() ? "cmd is missing" : "no such command"});
}

// --- snapshots and events -------------------------------------------------------------------------

std::optional<Refusal> HostCore::read_sections(const Plugin& p, const Json& list, std::vector<std::string>& out) {
    if (!list.is_array() || list.as_array().size() > 32) return Refusal{"InvalidParams", "sections must be a list of names"};
    const auto served = game_->sections();
    const auto allowed = granted(p);
    std::set<std::string> names; // sorted: the same set in another order is the same stream
    for (const auto& item : list.as_array()) {
        const auto& name = item.as_string();
        const auto* wanted = section_permissions(name);
        if (!wanted) return Refusal{"Unsupported", "a section is not known"};
        if (!any(allowed, *wanted)) return Refusal{"Forbidden", "section " + name + " is not permitted"};
        if (std::find(served.begin(), served.end(), name) == served.end()) return Refusal{"Unsupported", "section " + name + " is not available in this client"};
        names.insert(name);
    }
    out.assign(names.begin(), names.end());
    return std::nullopt;
}

SectionPtr HostCore::project(const Plugin& p, const std::string& name) {
    const auto& whole = section(name);
    if (whole && (name == "session" || name == "shop")) { // what depends on who is asking
        const auto allowed = granted(p);
        auto members = whole->value.as_object();
        if (name == "session") {
            members["controller"] = lease_.plugin.empty() ? "none" : lease_.plugin == p.manifest.id ? "self" : "other";
            members["mode"] = mode(p);
            if (!allowed.contains("read.bag")) {
                members.erase("hasCart");
                members.erase("makeList");
            }
            if (!any(allowed, storage_permissions())) members.erase("storage");
            if (!allowed.contains("read.world")) {
                members.erase("room");
                members.erase("rooms");
            }
        } else if (!allowed.contains("read.bag")) {
            members.erase("sellRows");
        }
        return section_text(game_api::Section{false, Json(std::move(members)), {}});
    }
    auto& text = observed_.texts[name];
    if (!text) text = section_text(whole);
    return text;
}

bool HostCore::stream_valid(const Conn& conn, const Plugin& p) const {
    const auto now = epochs(p);
    return conn.stream && conn.stream_at.session == now.session && conn.stream_at.map == now.map && conn.stream_at.access == now.access;
}

void HostCore::open_stream(Conn& conn, const Plugin& p, std::vector<std::string> sections) {
    conn.stream.emplace("s" + std::to_string(++next_stream_), std::move(sections));
    conn.stream_at = epochs(p);
    conn.pages.reset();
}

void HostCore::snapshot(Conn& conn, Plugin& p, std::uint64_t request, Params params) {
    std::vector<std::string> sections;
    if (const auto why = read_sections(p, params["sections"], sections)) return refuse(conn.id, request, *why);
    if (conn.poll) {
        refuse(conn.id, conn.poll->request, {"Gap", "replaced by a new snapshot"});
        conn.poll.reset();
    }
    open_stream(conn, p, std::move(sections));
    const auto allowed = granted(p);
    conn.events.restart([&](const std::string& permission) { return permission.empty() || allowed.contains(permission); });
    answer_state(conn, p, request, nullptr);
}

void HostCore::poll_tick(Conn& conn, Plugin& p, std::uint64_t request, Params params, double received_ms) {
    if (conn.poll) return refuse(conn.id, request, {"RateLimited", "one api.poll_tick at a time", 50});
    Poll poll;
    poll.request = request;
    const auto after = counter(params["afterEventSeq"]);
    if (!after || !params["streamId"].is_string() || !(params["waitMs"].is_null() || whole_number(params["waitMs"], 0, 1e9))) {
        return refuse(conn.id, request, {"InvalidParams", "streamId, afterEventSeq and waitMs are needed"});
    }
    poll.after = *after;
    poll.until_ms = received_ms + std::clamp(params["waitMs"].as_number(0), 0.0, setup_.tuning.max_wait_ms);
    if (!stream_valid(conn, p) || params["streamId"].as_string() != conn.stream->id()) return refuse(conn.id, request, {"Gap", "the stream has ended"});
    if (params.has("sections")) {
        if (const auto why = read_sections(p, params["sections"], poll.sections)) return refuse(conn.id, request, *why);
    } else {
        poll.sections = conn.stream->sections();
    }
    for (const auto& [name, revision] : params["knownRevisions"].as_object()) {
        if (const auto n = counter(revision)) poll.known[name] = *n;
    }
    if (!conn.events.acknowledge(poll.after)) return refuse(conn.id, request, {"Gap", "events were lost"});
    conn.pages.reset();
    conn.poll = std::move(poll);
}

void HostCore::answer_polls() {
    for (auto& [id, conn] : conns_) {
        if (!conn.poll) continue;
        auto& p = *find(conn.plugin);
        const bool valid = stream_valid(conn, p) && !conn.events.gap();
        if (valid && now_ < conn.poll->until_ms && !conn.events.wake_after(conn.poll->after) && conn.changed.empty()) continue;
        const auto poll = *std::exchange(conn.poll, std::nullopt);
        if (!valid) {
            refuse(id, poll.request, {"Gap", conn.events.gap() ? "events were lost" : "the stream has ended"});
            continue;
        }
        if (poll.sections != conn.stream->sections()) open_stream(conn, p, poll.sections); // 266 §16: another set, another stream
        answer_state(conn, p, poll.request, &poll);
    }
}

void HostCore::answer_state(Conn& conn, Plugin& p, std::uint64_t request, const Poll* poll) {
    const CostTimer timer(cost_.ms);
    ++cost_.replies;
    if (!poll) ++cost_.whole;
    std::vector<Part> parts;
    for (const auto& name : conn.stream->sections()) {
        std::optional<std::uint64_t> known;
        if (poll) {
            if (const auto it = poll->known.find(name); it != poll->known.end()) known = it->second;
        }
        parts.push_back(conn.stream->update(name, project(p, name), known));
    }
    PageSet set;
    set.event_seq = conn.events.delivered();
    std::string first_extra;
    if (poll) {
        const auto share = setup_.tuning.response_bytes / 4;
        first_extra = ",\"events\":" + conn.events.text_after(poll->after, share, set.event_seq) + ",\"tickets\":[";
        std::size_t used = 0, taken = 0;
        const auto allowed = granted(p);
        for (; taken < conn.changed.size(); ++taken) {
            const auto* t = ledger_.by_id(conn.changed[taken]);
            if (!t) continue;
            const auto text = Ledger::summary(*t, may_read(*t, allowed)).dump();
            if (used && used + text.size() > share) break;
            first_extra += (used ? "," : "") + text;
            used += text.size() + 1;
        }
        conn.changed.erase(conn.changed.begin(), conn.changed.begin() + std::ptrdiff_t(taken));
        first_extra += "]";
    }
    Json header;
    const auto at = epochs(p);
    header.set("streamId", conn.stream->id()).set("sessionEpoch", at.session).set("mapEpoch", at.map).set("accessEpoch", at.access);
    header.set("controlEpoch", at.control).set("profileEpoch", at.profile).set("frame", frame_).set("nowMs", std::floor(now_)).set("eventSeq", set.event_seq);
    set.header = header.dump();
    set.header.pop_back();
    const auto budget = setup_.tuning.response_bytes - std::min(setup_.tuning.response_bytes, envelope_bytes + set.header.size());
    std::string too_large;
    auto pages = paginate(parts, budget - std::min(budget, first_extra.size()), budget, too_large);
    if (!pages) return refuse(conn.id, request, {"RecordTooLarge", "one record does not fit: " + too_large});
    set.sections = std::move(*pages);
    if (set.sections.size() > 1) set.snapshot_id = "p" + std::to_string(++next_snapshot_);
    set.until_ms = now_ + setup_.tuning.page_ms;
    conn.pages = std::move(set);
    send_page(conn, request, 0, first_extra);
}

void HostCore::send_page(Conn& conn, std::uint64_t request, std::size_t index, const std::string& first_extra) {
    auto& set = *conn.pages;
    std::string line = "{\"id\":" + std::to_string(request) + ",\"ok\":true,\"result\":" + set.header;
    const bool last = index + 1 == set.sections.size();
    if (!set.snapshot_id.empty()) {
        line += ",\"snapshotId\":" + control::quote(set.snapshot_id) + ",\"nextCursor\":" + (last ? "null" : control::quote("c" + std::to_string(index + 1)));
    }
    line += ",\"sections\":" + set.sections[index] + first_extra + "}}";
    cost_.bytes += line.size() + 1;
    transport_->reply(conn.id, request, std::move(line), true);
    set.until_ms = now_ + setup_.tuning.page_ms;
    if (last) conn.events.set_delivered(set.event_seq); // a half-read snapshot is thrown away with its events
    if (last && set.snapshot_id.empty()) conn.pages.reset();
}

void HostCore::page(Conn& conn, std::uint64_t request, Params params) {
    const bool good = conn.pages && params["snapshotId"].as_string() == conn.pages->snapshot_id && now_ <= conn.pages->until_ms && stream_valid(conn, *find(conn.plugin));
    if (!good) {
        conn.pages.reset();
        return refuse(conn.id, request, {"PageExpired", "take a new snapshot"});
    }
    const CostTimer timer(cost_.ms);
    ++cost_.replies;
    for (std::size_t i = 1; i < conn.pages->sections.size(); ++i) {
        if (params["cursor"].as_string() == "c" + std::to_string(i)) return send_page(conn, request, i, "");
    }
    refuse(conn.id, request, {"InvalidParams", "no such cursor"});
}

// --- queries and login ----------------------------------------------------------------------------

void HostCore::query(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params) {
    const auto allowed = granted(p);
    static const std::map<std::string, std::vector<std::string>> needs{// all of them
                                                                       {"query.resolve_name", {"query.catalog"}},
                                                                       {"query.catalog", {"query.catalog"}},
                                                                       {"query.path", {"query.path", "read.world"}},
                                                                       {"query.los", {"query.path", "read.world"}},
                                                                       {"query.route", {"query.path"}},
                                                                       {"query.shop_quote", {"read.bag"}}};
    const auto it = needs.find(cmd);
    const auto served = game_->queries();
    if (it == needs.end() || std::find(served.begin(), served.end(), cmd) == served.end()) return refuse(conn.id, request, {"Unsupported", "no such query in this client"});
    bool ok = std::all_of(it->second.begin(), it->second.end(), [&](const auto& n) { return allowed.contains(n); });
    if (cmd == "query.shop_quote") ok = ok && any(allowed, *section_permissions("shop"));
    if (!ok) return refuse(conn.id, request, {"Forbidden", cmd + " is not permitted"});
    if (cmd == "query.path" || cmd == "query.los") {
        const auto epoch = counter(params["mapEpoch"]);
        if (!epoch) return refuse(conn.id, request, {"InvalidParams", "mapEpoch is needed"});
        if (*epoch != map_epoch_) return refuse(conn.id, request, {"StaleEpoch", "the map has changed"});
    }
    for (const char* list : {"requests", "ids", "items"}) {
        if (params[list].as_array().size() > std::size_t(setup_.tuning.max_batch)) return refuse(conn.id, request, {"InvalidParams", std::string(list) + " is longer than maxBatch"});
    }
    if (params.has("maxNodes") && !whole_number(params["maxNodes"], 1, 100000)) return refuse(conn.id, request, {"InvalidParams", "maxNodes must be 1 to 100000"});
    std::string error;
    auto result = game_->query(cmd, params, error);
    if (!error.empty()) return refuse(conn.id, request, split_error(error));
    send(conn.id, request, std::move(result));
}

void HostCore::login_call(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params) {
    if (!granted(p).contains(login_methods().at(cmd))) return refuse(conn.id, request, {"Forbidden", cmd + " is not permitted"});
    if (p.phase != Phase::active || p.paused) return refuse(conn.id, request, {"Forbidden", "the player has paused this plugin"});
    if (scene() != "login") return refuse(conn.id, request, {"Unsupported", cmd + " only works on the login screens"});
    // Names and what they must be: t text, n a small whole number; ? may be missing.
    static const std::map<std::string, std::map<std::string, std::string>> shapes{
        {"session.login", {{"user", "t?"}, {"password", "t?"}}},
        {"session.select_server", {{"index", "n"}}},
        {"session.submit_pin", {{"pin", "t"}}},
        {"char.select", {{"slot", "n"}}},
        {"char.create", {{"slot", "n"}, {"name", "t"}, {"race", "?"}, {"sex", "?"}, {"hairStyle", "n"}, {"hairColor", "n"}}}};
    const auto& shape = shapes.at(cmd);
    std::string bad;
    for (const auto& [key, value] : params.as_object()) {
        const auto want = shape.find(key);
        if (want == shape.end()) bad = "there is an unknown parameter"; // not its name: it might be a password typed in the wrong place
        else if (want->second[0] == 't' && !(value.is_string() && plain_text(value.as_string(), 128))) bad = key + " must be one line of text";
        else if (want->second[0] == 'n' && !whole_number(value, 0, 65535)) bad = key + " must be a whole number";
        else if (want->second[0] == '?' && !(value.is_string() || value.is_number())) bad = key + " must be text or a number";
    }
    for (const auto& [key, want] : shape) {
        if (want.back() != '?' && !params.has(key)) bad = key + " is missing";
    }
    if (!bad.empty()) return refuse(conn.id, request, {"InvalidParams", bad});
    std::string error;
    auto result = game_->login_call(cmd, params, error);
    if (error.empty()) return send(conn.id, request, result.is_object() ? result : Json(Json::Object{}));
    auto why = split_error(error);
    for (const char* secret : {"password", "pin", "user"}) {
        const auto& text = params[secret].as_string();
        if (!text.empty() && error.find(text) != std::string::npos) why = {"InvalidParams", "refused"};
    }
    refuse(conn.id, request, why);
}

// --- control and profile --------------------------------------------------------------------------

void HostCore::control_call(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params) {
    const auto& id = p.manifest.id;
    if (cmd == "control.acquire") {
        if (!granted(p).contains("control.acquire")) return refuse(conn.id, request, {"Forbidden", "control.acquire is not permitted"});
        if (!p.active) return refuse(conn.id, request, {"Forbidden", "the mode is observe; the player has to confirm active first"});
        if (p.paused || p.phase != Phase::active) return refuse(conn.id, request, {"LeaseLost", "the player has paused this plugin"});
        if (!lease_.plugin.empty() && lease_.plugin != id) return refuse(conn.id, request, {"LeaseLost", "another plugin has control"});
        if (lease_.plugin.empty()) {
            lease_.plugin = id;
            ++control_epoch_;
            log("plugin " + id + ": has control");
        }
        lease_.until_ms = now_ + setup_.tuning.lease_ms;
        auto answer = lease_answer(id);
        return send(conn.id, request, answer.set("controlEpoch", control_epoch_), false);
    }
    if (cmd != "control.heartbeat" && cmd != "control.release") return refuse(conn.id, request, {"Unsupported", "no such command"});
    const auto epoch = counter(params["controlEpoch"]);
    if (!epoch) return refuse(conn.id, request, {"InvalidParams", "controlEpoch is needed"});
    const bool holds = lease_.plugin == id && *epoch == control_epoch_;
    if (cmd == "control.release") {
        if (holds) revoke_lease("released");
        return send(conn.id, request, Json(Json::Object{}), false); // releasing what is gone already is fine
    }
    if (!holds) return refuse(conn.id, request, {"LeaseLost", "control has ended"});
    send(conn.id, request, lease_answer(id), false); // receive() has renewed it
}

void HostCore::send_candidate(Conn& conn, const Plugin& p, std::uint64_t request, const Candidate& c) {
    Json out;
    out.set("status", c.status).set("profileEpoch", p.profile_epoch).set("mode", mode(p)).set("candidateId", c.id);
    send(conn.id, request, out, false);
}

void HostCore::commit(Plugin& p, Candidate& c) {
    c.status = "committed";
    ++p.profile_epoch;
    cancel_unsent(p.manifest.id, "StaleEpoch"); // decided under the old rules
    const bool changed = p.active != (c.mode == "active");
    if (!changed) return;
    p.active = !p.active;
    p.active_character = p.active ? character_ : "";
    tell(p, "ModeChanged", "", Json(Json::Object{{"mode", mode(p)}, {"profileEpoch", p.profile_epoch}, {"reason", "confirmed"}}));
}

void HostCore::profile_call(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params) {
    if (cmd == "profile.status") {
        Candidate none{"", "", "", "", "committed", "", 0};
        if (params["candidateId"].is_null()) {
            const auto it = p.candidates.find(!p.awaiting.empty() ? p.awaiting : p.deferred);
            return send_candidate(conn, p, request, it == p.candidates.end() ? none : it->second);
        }
        const auto it = p.candidates.find(params["candidateId"].as_string());
        if (it == p.candidates.end()) return refuse(conn.id, request, {"NotFound", "no such candidate"});
        return send_candidate(conn, p, request, it->second);
    }
    if (cmd != "profile.commit") return refuse(conn.id, request, {"Unsupported", "no such command"});
    const auto& wanted = params["mode"].as_string();
    const auto& id = params["candidateId"].as_string();
    // A retry only asks what became of it (266 §7.5): it must not switch anything on or off again.
    const auto known = p.candidates.find(id);
    if (known == p.candidates.end() && wanted == "observe" && p.active) demote(p, "released"); // before anything can go wrong below
    for (const auto& [key, value] : params.as_object()) {
        static const std::set<std::string> keys{"expectedProfileEpoch", "candidateId", "mode", "permissions", "summary"};
        if (!keys.contains(key)) return refuse(conn.id, request, {"InvalidParams", "there is an unknown parameter"});
    }
    const auto expected = counter(params["expectedProfileEpoch"]);
    if (!expected || !plain_id(id, 128) || (wanted != "observe" && wanted != "active") || !(params["permissions"].is_array() || params["permissions"].is_null()) ||
        !(params["summary"].is_string() || params["summary"].is_null())) {
        return refuse(conn.id, request, {"InvalidParams", "expectedProfileEpoch, candidateId, mode, permissions and summary are needed"});
    }
    const auto meaning = wanted + params["permissions"].dump() + params["summary"].dump();
    if (known != p.candidates.end()) {
        if (known->second.meaning != meaning) return refuse(conn.id, request, {"OperationConflict", "this candidateId was used for something else"});
        return send_candidate(conn, p, request, known->second);
    }
    if (*expected != p.profile_epoch) return refuse(conn.id, request, {"StaleEpoch", "profileEpoch is " + std::to_string(p.profile_epoch)});
    const auto allowed = granted(p);
    for (const auto& need : params["permissions"].as_array()) {
        if (!allowed.contains(need.as_string())) return refuse(conn.id, request, {"Forbidden", "not permitted: " + clean_text(need.as_string(), 64)});
    }
    if (p.phase != Phase::active) return refuse(conn.id, request, {"Forbidden", "the plugin is being stopped"});
    // One question at a time: a newer candidate takes the place of the one still waiting.
    for (auto* waiting : {&p.awaiting, &p.deferred}) {
        if (const auto old = p.candidates.find(*waiting); old != p.candidates.end()) old->second.status = "rejected";
        waiting->clear();
    }
    if (p.candidates.size() >= 256) p.candidates.clear();
    auto& c = p.candidates[id];
    c = {id, wanted, clean_text(params["summary"].as_string(), 400), meaning, "", character_, now_};
    if (wanted == "active" && !p.active && !setup_.allow_active.contains(p.manifest.id)) {
        c.status = "awaiting_confirmation";
        p.awaiting = id;
    } else if (ledger_.consuming(character_)) {
        c.status = "pending_operations"; // the old rules stay until it is known what was used up
        p.deferred = id;
    } else {
        commit(p, c);
    }
    send_candidate(conn, p, request, c);
}

// --- panels, commands, keys -----------------------------------------------------------------------

void HostCore::ui_call(Conn& conn, Plugin& p, std::uint64_t request, const std::string& cmd, Params params) {
    const auto bad = [&](const std::string& why) { refuse(conn.id, request, {"InvalidParams", why}); };
    const auto done = [&] { send(conn.id, request, Json(Json::Object{}), false); };
    const std::string need = cmd == "cmd.register" ? "command.local" : cmd == "input.register_action" ? "input.binding" : cmd == "ui.publish_overlay" ? "ui.map_overlay" : "ui.panel";
    if (!granted(p).contains(need)) return refuse(conn.id, request, {"Forbidden", need + " is not permitted"});
    if (p.phase != Phase::active) return refuse(conn.id, request, {"Forbidden", "the plugin is being stopped"});

    if (cmd == "ui.register_panel") {
        game_api::Panel panel;
        if (const auto why = check_panel(params, panel); !why.empty()) return bad(why);
        panel.plugin_id = p.manifest.id;
        const auto old = p.panels.find(panel.panel_id);
        if (old == p.panels.end() && p.panels.size() >= 4) return bad("a plugin has at most 4 panels");
        if (old != p.panels.end()) panel.revision = old->second.revision;
        p.panels[panel.panel_id] = std::move(panel);
        return done();
    }
    if (cmd == "ui.update_panel") {
        const auto it = p.panels.find(params["panelId"].as_string());
        if (it == p.panels.end()) return bad("the panel is not registered");
        const auto revision = counter(params["revision"]);
        if (!revision) return bad("revision is needed");
        if (*revision <= it->second.revision) return refuse(conn.id, request, {"StaleRevision", "revision must be over " + std::to_string(it->second.revision)});
        Json rows;
        if (const auto why = check_rows(params["rows"], it->second.controls, rows); !why.empty()) return bad(why);
        if (const auto why = check_values(params["values"], it->second.controls); !why.empty()) return bad(why);
        it->second.rows = rows;
        it->second.revision = *revision;
        return done();
    }
    if (cmd == "ui.publish_overlay") {
        const auto epoch = counter(params["mapEpoch"]);
        if (!epoch) return bad("mapEpoch is needed");
        if (*epoch != map_epoch_) return refuse(conn.id, request, {"StaleEpoch", "the map has changed"});
        Json marks;
        if (const auto why = check_marks(params["marks"], marks); !why.empty()) return bad(why);
        p.marks = marks;
        p.marks_map = map_epoch_;
        return done();
    }
    if (cmd == "cmd.register") {
        const auto name = command_name(params["name"].as_string());
        if (name.empty()) return bad("name must be 1 to 32 letters, digits, _ or -");
        static const std::set<std::string> own{"plugin", "gps", "navi", "sky", "weather"};
        const auto& more = setup_.reserved_commands;
        const bool reserved = own.contains(name) || std::any_of(more.begin(), more.end(), [&](const auto& r) { return command_name(r) == name; });
        const bool taken = std::any_of(plugins_.begin(), plugins_.end(), [&](const Plugin& o) { return &o != &p && o.commands.contains(name); });
        if (reserved || taken) return bad("the name is taken");
        if (p.commands.size() >= 16 && !p.commands.contains(name)) return bad("a plugin has at most 16 commands");
        p.commands.insert(name);
        known_commands_.insert(name);
        return done();
    }
    if (cmd == "input.register_action") {
        const auto& id = params["actionId"].as_string();
        if (!plain_id(id) || !params["label"].is_string()) return bad("actionId and label are needed");
        std::string key;
        if (!params["defaultKey"].is_null()) {
            key = key_text(params["defaultKey"].as_string());
            if (key.empty()) return bad("defaultKey is not a key");
            const auto& more = setup_.reserved_keys;
            bool taken = key == "Ctrl+Shift+F12" || key == stop_key_ || std::any_of(more.begin(), more.end(), [&](const auto& r) { return key_text(r) == key; });
            for (const auto& o : plugins_) {
                for (const auto& [other, hotkey] : o.hotkeys) taken |= hotkey.key == key && !(&o == &p && other == id);
            }
            if (taken) return bad("the key is taken");
        }
        if (p.hotkeys.size() >= 32 && !p.hotkeys.contains(id)) return bad("a plugin has at most 32 actions");
        p.hotkeys[id] = {clean_text(params["label"].as_string(), 96), key};
        return done();
    }
    refuse(conn.id, request, {"Unsupported", "no such command"});
}

} // namespace client::plugins
