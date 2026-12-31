#include "plugins/plugin_host_core.hpp"

#include <algorithm>
#include <chrono>
#include <cmath>
#include <thread>

namespace client::plugins {

using game_api::GamePort;

namespace {

constexpr double fault_window_ms = 600000, stall_ms = 250;
constexpr int config_error_exit = 77; // 262 §4: the plugin's own settings are wrong, starting again cannot help

// The permission an event of 266 §14 needs. Nothing: not an event the game side may send to a plugin.
std::optional<std::string> event_permission(const std::string& type, const std::string& key) {
    static const std::map<std::string, std::string> table{
        {"UnitSeen", "read.world"},     {"UnitLost", "read.world"},   {"DamageObserved", "read.world"}, {"CastStarted", "read.world"},
        {"CastEnded", "read.world"},    {"SkillUsed", "read.world"},  {"SkillFailed", "read.self"},     {"StatusChanged", "read.self"},
        {"BagChanged", "read.bag"},     {"ItemUsed", "read.bag"},     {"ExpGained", "read.self"},       {"LevelUp", "read.self"},
        {"ZenyChanged", "read.self"},   {"DialogOpened", "act.dialog"}, {"DialogClosed", "act.dialog"}, {"Disconnected", ""},
        {"Reconnected", ""}};
    if (type == "Death") return key == "self" ? "read.self" : "read.world";
    const auto it = table.find(type);
    return it == table.end() ? std::nullopt : std::optional(it->second);
}

// Worth answering a waiting poll before its time (266 §5).
bool urgent(const game_api::GameEvent& e) {
    static const std::set<std::string> types{"Death", "CastStarted", "SkillFailed", "DialogOpened", "DialogClosed", "Disconnected", "Reconnected"};
    return types.contains(e.type) || (e.type == "DamageObserved" && e.data["target"].as_string() == "self");
}

const char* name(game_api::Input what) {
    switch (what) {
    case game_api::Input::move: return "move";
    case game_api::Input::attack: return "attack";
    case game_api::Input::skill: return "skill";
    case game_api::Input::item: return "item";
    case game_api::Input::dialog: return "dialog";
    case game_api::Input::other: break;
    }
    return "other";
}

} // namespace

HostCore::HostCore(HostSetup setup) : setup_(std::move(setup)), transport_(setup_.transport), attach_token_(setup_.attach_token) {
    if (setup_.store) settings_ = setup_.store->load();
    for (const auto& manifest : setup_.manifests) {
        Plugin p;
        p.manifest = manifest;
        p.attach = manifest.id == setup_.attach_id;
        p.want_start = p.attach || std::find(setup_.start_ids.begin(), setup_.start_ids.end(), manifest.id) != setup_.start_ids.end();
        plugins_.push_back(std::move(p));
    }
}

HostCore::~HostCore() {
    game_ = nullptr;
    shutdown();
}

void HostCore::log(const std::string& text) const {
    if (setup_.log) setup_.log(text);
}

HostCore::Plugin* HostCore::find(const std::string& id) {
    const auto it = std::find_if(plugins_.begin(), plugins_.end(), [&](const Plugin& p) { return p.manifest.id == id; });
    return it == plugins_.end() ? nullptr : &*it;
}
const HostCore::Plugin* HostCore::find(const std::string& id) const { return const_cast<HostCore*>(this)->find(id); }

bool HostCore::connected(const std::string& id) const {
    const auto* p = find(id);
    return p && p->conn != 0;
}

Permissions HostCore::granted(const Plugin& plugin) const {
    Permissions out;
    const auto it = settings_.granted.find(plugin.manifest.id);
    if (it == settings_.granted.end()) return out;
    // Only what the manifest asks for: an old settings file must not give a new version more.
    for (const auto* list : {&plugin.manifest.permissions, &plugin.manifest.optional_permissions}) {
        for (const auto& p : *list) {
            if (it->second.contains(p)) out.insert(p);
        }
    }
    return out;
}

Epochs HostCore::epochs(const Plugin& p) const { return {p.generation, session_epoch_, map_epoch_, control_epoch_, p.profile_epoch, p.access_epoch}; }

void HostCore::save() {
    if (!setup_.store) return;
    // What is on its way counts as spent: if this client ends before the answer, nobody will ever know better.
    auto kept = settings_;
    for (const auto& t : ledger_.all()) {
        if (t.open() && t.sent_ms > 0 && t.price > 0) kept.spent[spent_key(t.plugin, t.character)] += t.price;
    }
    setup_.store->save(kept);
}

const std::optional<game_api::Section>& HostCore::section(const std::string& name) {
    static const std::optional<game_api::Section> nothing;
    if (!game_) return nothing;
    const auto it = observed_.sections.find(name);
    if (it != observed_.sections.end()) return it->second;
    return observed_.sections.emplace(name, game_->section(name)).first->second;
}

std::string HostCore::scene() {
    const auto& s = section("session");
    return s ? s->value["scene"].as_string() : "";
}

bool HostCore::idle() const {
    if (!conns_.empty()) return false;
    for (const auto& p : plugins_) {
        const bool resting = p.phase == Phase::disabled || p.phase == Phase::stopped || p.phase == Phase::faulted;
        if (!resting || p.want_start || p.restart_ms >= 0) return false;
    }
    const auto& tickets = const_cast<Ledger&>(ledger_).all();
    return std::none_of(tickets.begin(), tickets.end(), [](const Ticket& t) { return t.open(); });
}

void HostCore::pump(GamePort& game, double now_ms) {
    if (closed_) return;
    // While the game loads a map no frame runs and no heartbeat can be read. Nothing was sent in that time
    // either, so what goes beyond a slow frame does not count against the lease.
    if (pumped_ && now_ms - now_ > stall_ms) lease_.until_ms += now_ms - now_ - stall_ms;
    now_ = now_ms;
    if (idle()) { // reads nothing from the game
        game_ = &game;
        if (port()) receive();
        was_idle_ = true;
        return;
    }
    game_ = &game;
    ++frame_;
    observed_ = {};
    session_changed_.reset();
    map_changed_.reset();
    watch_epochs();
    take_events();
    follow_tickets();
    receive();
    dispatch();
    report_changed();
    answer_polls();
    supervise();
    ledger_.forget_old(now_, setup_.tuning.dedup_ms);
    observed_ = {}; // the next frame must not see this one's data, and nothing outside pump() reads it
    was_idle_ = false;
}

void HostCore::watch_epochs() {
    const auto session = game_->session_serial(), map = game_->map_serial();
    if (!pumped_) {
        session_serial_ = session;
        map_serial_ = map;
        session_since_ = now_;
        pumped_ = true;
    }
    const bool new_session = session != session_serial_, new_map = map != map_serial_ || new_session;
    session_serial_ = session;
    map_serial_ = map;
    auto character = game_->character_key();
    if (new_session) {
        ++session_epoch_;
        session_since_ = now_;
        for (auto& t : ledger_.all()) {
            if (!t.open() || t.state == State::Unknown) continue;
            // The old connection is gone: what was sent may or may not have counted (266 §7.4).
            settle(t, t.may_be_sent() ? State::Unknown : State::Cancelled, t.may_be_sent() ? "SessionChanged" : "StaleEpoch");
        }
        revoke_lease("session");
        character_.clear();
        session_changed_.emplace(Json::Object{{"sessionEpoch", session_epoch_}});
    }
    if (character.empty()) {
        // An implementation without character_key(): the name has to do. Looked up once per session.
        if (character_.empty() && scene() == "map") {
            if (const auto& self = section("self"); self && !self->value["name"].as_string().empty()) character = "name:" + self->value["name"].as_string();
        } else {
            character = character_;
        }
    }
    character_ = character;
    if (new_map) {
        ++map_epoch_;
        // A movement of ours that crosses maps, or a dialog answer a moment ago, makes the change expected.
        bool expected = false;
        for (auto& t : ledger_.all()) {
            const bool travels = t.spec->lane == Lane::navigate || t.spec->lane == Lane::dialog || t.action.kind == "teleport" || t.action.kind == "respawn";
            if (travels && t.sent_ms > 0 && (t.open() || now_ - t.updated_ms <= 5000)) expected = true;
            if (t.state == State::Queued) settle(t, State::Cancelled, "StaleEpoch");
        }
        map_changed_.emplace(Json::Object{{"mapEpoch", map_epoch_}, {"expected", expected && !new_session}});
        if (const auto& s = section("session"); s && s->value["map"].is_string()) map_changed_->set("map", s->value["map"]);
        if (session_changed_) session_changed_->set("map", (*map_changed_)["map"]).set("expected", false);
    }
    if (character_.empty()) return;
    for (auto& p : plugins_) {
        if (!p.active) continue;
        // The player said yes for one character (266 §7.5b).
        if (p.active_character.empty()) p.active_character = character_;
        else if (p.active_character != character_) demote(p, "session");
    }
}

void HostCore::take_events() {
    auto events = game_->take_events();
    if (was_idle_) events.clear(); // from before anybody listened
    // The host alone sends SessionChanged and MapChanged, once per change of the serial; the game's event of
    // that frame only knows better where to and whether it was expected.
    const auto merge = [](std::optional<Json>& own, const Json& data) {
        if (!own) return;
        if (data["map"].is_string()) own->set("map", data["map"]);
        if (data["expected"].is_bool()) own->set("expected", data["expected"]);
    };
    const auto tell_own = [&](std::optional<Json>& own, const char* type) {
        if (own) tell_all(type, *std::exchange(own, std::nullopt));
    };
    const bool has_session = std::any_of(events.begin(), events.end(), [](const auto& e) { return e.type == "SessionChanged"; });
    const bool has_map = std::any_of(events.begin(), events.end(), [](const auto& e) { return e.type == "MapChanged"; });
    if (!has_session) tell_own(session_changed_, "SessionChanged");
    if (!has_map && !session_changed_) tell_own(map_changed_, "MapChanged");
    for (const auto& e : events) {
        if (e.type.starts_with('_')) continue; // evidence for the client itself
        if (e.type == "SessionChanged") {
            merge(session_changed_, e.data);
            tell_own(session_changed_, "SessionChanged");
            if (!has_map) tell_own(map_changed_, "MapChanged");
        } else if (e.type == "MapChanged") {
            merge(map_changed_, e.data);
            tell_own(map_changed_, "MapChanged");
        } else if (const auto permission = event_permission(e.type, e.key)) {
            const auto text = event_text(e.type, e.key, e.data, e.at_ms);
            for (auto& [id, conn] : conns_) {
                if (auto* p = find(conn.plugin); p && (permission->empty() || granted(*p).contains(*permission))) conn.events.push(*permission, text, urgent(e));
            }
        }
    }
}

void HostCore::tell(Plugin& plugin, const std::string& type, const std::string& key, Json data, const std::string& permission, bool wake) {
    const auto it = conns_.find(plugin.conn);
    if (it == conns_.end() || (!permission.empty() && !granted(plugin).contains(permission))) return;
    it->second.events.push(permission, event_text(type, key, data, now_), wake);
}

void HostCore::tell_all(const std::string& type, const Json& data) {
    for (auto& p : plugins_) tell(p, type, "", data);
}

void HostCore::revoke_lease(const std::string& reason) {
    if (lease_.plugin.empty()) return;
    const auto holder = std::exchange(lease_.plugin, {});
    ++control_epoch_;
    cancel_unsent(holder, "LeaseLost");
    if (game_) game_->stop_automation(reason != "takeover");
    tell_all("ControlChanged", Json(Json::Object{{"controlEpoch", control_epoch_}, {"reason", reason}}));
    log("plugin " + holder + ": control ended (" + reason + ")");
}

void HostCore::demote(Plugin& p, const std::string& reason) {
    if (lease_.plugin == p.manifest.id) revoke_lease(reason);
    // Nothing that was asked for before may switch it on again afterwards.
    for (auto* waiting : {&p.awaiting, &p.deferred}) {
        const auto it = p.candidates.find(*waiting);
        if (it == p.candidates.end() || it->second.mode != "active") continue;
        it->second.status = "rejected";
        waiting->clear();
    }
    if (!p.active) return;
    p.active = false;
    p.active_character.clear();
    tell(p, "ModeChanged", "", Json(Json::Object{{"mode", "observe"}, {"profileEpoch", p.profile_epoch}, {"reason", reason}}));
}

void HostCore::player_acted(game_api::Input what) {
    const bool held = !lease_.plugin.empty();
    // Nobody to take over from: a plugin that waits for the player to be done still has to see that they are not.
    if (!held && now_ - acted_told_ms_ < 1000) return;
    acted_told_ms_ = now_;
    tell_all("ManualTakeover", Json(Json::Object{{"what", name(what)}, {"held", held}}));
    if (!held) return;
    revoke_lease("takeover");
    report_changed();
}

void HostCore::emergency_stop() {
    revoke_lease("emergency");
    for (auto& p : plugins_) demote(p, "emergency");
    setup_.allow_active.clear(); // a plugin that asks again must not get the yes given before the game
    if (game_) game_->stop_automation(true); // also what was left without a lease
    report_changed();
}

void HostCore::begin(Plugin& p) {
    p.want_start = false;
    p.restart_ms = -1;
    p.lost = false;
    const auto refuse = [&](const std::string& why) {
        p.phase = Phase::faulted;
        p.last_error = why;
        log("plugin " + p.manifest.id + " not started: " + why);
    };
    const auto allowed = granted(p);
    std::string missing; // all at once, or the player finds them one start after the other
    for (const auto& needed : p.manifest.permissions) {
        if (!allowed.contains(needed)) missing += (missing.empty() ? "" : "、") + label(needed);
    }
    if (!missing.empty()) return refuse("尚未允許必要權限：" + missing + "。請在" + (setup_.settings_source.empty() ? "「權限」勾選" : "「" + setup_.settings_source + "」允許，重載設定") + "後再按「開始」。");
    if (p.manifest.protocol_major != 1 || p.manifest.protocol_minor > 0) return refuse("外掛需要的介面版本與這個客戶端不合。");
    std::string error;
    if (!transport_) {
        TransportLimits limits;
        limits.request_bytes = setup_.tuning.request_bytes;
        transport_ = make_ipc_server(limits);
    }
    if (!transport_->start(error)) return refuse("無法開啟本機連線：" + error);
    p.generation = ++generation_;
    p.token = p.attach && !attach_token_.empty() ? std::exchange(attach_token_, {}) : random_token();
    ConnectInfo info{transport_->port(), p.token, setup_.instance_id, p.manifest.id, setup_.client_version, setup_.asset_version};
    p.phase = Phase::spawning;
    if (p.attach) {
        if (!setup_.files || !setup_.files->offer(info, error)) {
            p.token.clear();
            return refuse("無法寫出連線檔：" + error);
        }
    } else {
        p.process = setup_.launcher ? setup_.launcher->launch(p.manifest, info, error) : nullptr;
        if (!p.process) {
            p.token.clear();
            return refuse("無法啟動外掛程式：" + error);
        }
    }
    secure_zero(info.token.data(), info.token.size());
    p.phase = Phase::handshaking;
    p.deadline_ms = now_ + setup_.tuning.handshake_ms;
    p.started_ms = now_;
    log("plugin " + p.manifest.id + (p.attach ? ": waiting for a program" : ": started") + ", generation " + std::to_string(p.generation));
}

void HostCore::end_connection(Plugin& p) {
    demote(p, "released");
    cancel_unsent(p.manifest.id, "Disconnected");
    if (p.conn) {
        transport_->close(p.conn);
        conns_.erase(p.conn);
        p.conn = 0;
    }
    if (!p.token.empty()) {
        secure_zero(p.token.data(), p.token.size());
        p.token.clear();
        if (p.attach && setup_.files) setup_.files->withdraw();
    }
    p.candidates.clear();
    p.deferred.clear();
    p.panels.clear();
    p.marks = Json();
    p.commands.clear();
    p.hotkeys.clear();
}

void HostCore::finish_stop(Plugin& p) {
    end_connection(p);
    if (p.process && p.process->alive()) p.process->kill();
    p.process.reset();
    p.phase = Phase::stopped;
    p.lost = false;
}

void HostCore::fault(Plugin& p, const std::string& why, bool retry) {
    finish_stop(p);
    p.phase = Phase::faulted;
    p.last_error = why;
    log("plugin " + p.manifest.id + " failed: " + why);
    if (!retry) return;
    p.faults.push_back(now_);
    while (now_ - p.faults.front() > fault_window_ms) p.faults.pop_front();
    if (p.faults.size() >= 3) {
        p.last_error += "（十分鐘內失敗三次，已停用）";
        return;
    }
    static constexpr double delays[] = {1000, 5000, 30000};
    p.restart_ms = now_ + delays[std::min(p.faults_in_a_row++, 2)];
}

void HostCore::quiesce(Plugin& p) {
    demote(p, "released");
    cancel_unsent(p.manifest.id, "Disconnected");
    if (!p.conn) return finish_stop(p); // it has not even said hello
    Json params;
    params.set("graceMs", setup_.tuning.grace_ms);
    Json line;
    line.set("cmd", "plugin.shutdown").set("params", params);
    transport_->notify(p.conn, line.dump());
    p.phase = Phase::quiescing;
    p.deadline_ms = now_ + setup_.tuning.grace_ms;
}

void HostCore::supervise() {
    for (auto& p : plugins_) {
        const bool gone = p.process && !p.process->alive();
        const auto ended = [&](int code) { // by itself
            if (code == 0) finish_stop(p);
            else if (code == config_error_exit) fault(p, "外掛設定檔有錯，請修正後再啟動。", false);
            else fault(p, "外掛程式意外結束（代碼 " + std::to_string(code) + "）。", true);
        };
        switch (p.phase) {
        case Phase::disabled:
        case Phase::stopped:
        case Phase::faulted:
            if (p.want_start || (p.restart_ms >= 0 && now_ >= p.restart_ms)) begin(p);
            break;
        case Phase::spawning:
        case Phase::handshaking:
            if (gone) ended(p.process->exit_code());
            else if (!p.attach && now_ > p.deadline_ms) fault(p, "外掛沒有在時限內完成連線。", true);
            break;
        case Phase::active:
            if (gone) ended(p.process->exit_code());
            else if (now_ - p.started_ms > fault_window_ms) p.faults_in_a_row = 0;
            break;
        case Phase::quiescing:
            if (gone && p.lost) ended(p.process->exit_code());
            else if (gone || (!p.process && !p.conn)) finish_stop(p);
            else if (now_ > p.deadline_ms && p.lost) fault(p, "外掛連線中斷。", true);
            else if (now_ > p.deadline_ms) finish_stop(p);
            break;
        }
    }
}

void HostCore::start(const std::string& id) {
    auto* p = find(id);
    if (!p || closed_) return;
    p->overspent = false;
    if (std::exchange(p->paused, false)) {
        p->last_error.clear();
        tell(*p, "Resumed", "", Json(Json::Object{})); // it lost control with the pause and would wait for ever
    }
    p->faults.clear();
    p->faults_in_a_row = 0;
    if (p->phase == Phase::active || p->phase == Phase::handshaking) return;
    p->last_error.clear();
    p->want_start = true;
}

void HostCore::offer_attach(const std::string& id) {
    auto* p = find(id);
    if (!p || closed_) return;
    const bool running = p->phase != Phase::disabled && p->phase != Phase::stopped && p->phase != Phase::faulted;
    const bool taken = std::any_of(plugins_.begin(), plugins_.end(), [&](const Plugin& o) {
        return &o != p && o.attach && (o.want_start || o.phase == Phase::handshaking || o.phase == Phase::active || o.phase == Phase::quiescing);
    });
    if (running || taken) {
        p->last_error = running ? "外掛已在執行，請先停止。" : "另一個外掛正在等待外部程式連線。";
        return;
    }
    for (auto& o : plugins_) o.attach = false;
    p->attach = true;
    start(id);
}

void HostCore::start_own(const std::string& id) {
    auto* p = find(id);
    if (!p || closed_) return;
    if (p->phase == Phase::disabled || p->phase == Phase::stopped || p->phase == Phase::faulted) p->attach = false;
    start(id);
}

void HostCore::stop(const std::string& id) {
    auto* p = find(id);
    if (!p) return;
    p->want_start = false;
    p->restart_ms = -1;
    p->paused = false;
    if (p->phase == Phase::active || p->phase == Phase::handshaking || p->phase == Phase::spawning) quiesce(*p);
    else if (p->phase == Phase::faulted) p->phase = Phase::stopped;
    p->lost = false;
    report_changed();
}

void HostCore::pause(const std::string& id) {
    auto* p = find(id);
    if (!p || p->phase != Phase::active) return;
    p->paused = true;
    p->overspent = false;
    if (lease_.plugin == id) revoke_lease("revoked");
    report_changed();
}

void HostCore::confirm_active(const std::string& id, bool accept) {
    auto* p = find(id);
    if (!p) return;
    // With nothing asked by the plugin, the question on screen is about operations with an unknown end (plugins()).
    const bool settling = p->awaiting.empty();
    const auto it = p->candidates.find(settling ? p->deferred : p->awaiting);
    p->awaiting.clear(), p->deferred.clear();
    if (it == p->candidates.end()) return;
    auto& c = it->second;
    const bool same_character = c.character.empty() || c.character == character_;
    if (!accept || !same_character || (!settling && now_ - c.at_ms > setup_.tuning.confirm_ms)) {
        c.status = "rejected";
        tell(*p, "ModeChanged", "", Json(Json::Object{{"mode", mode(*p)}, {"profileEpoch", p->profile_epoch}, {"reason", "rejected"}}));
        return;
    }
    for (auto& t : ledger_.all()) {
        if (t.state != State::Unknown || t.plugin != id || t.character != character_) continue;
        // The player has looked. The money stays counted as spent: nobody knows better.
        settle(t, State::Rejected, "ClosedByPlayer", Json(Json::Object{{"spent", double(t.price)}}));
    }
    if (settling && ledger_.consuming(character_)) {
        p->deferred = c.id; // something else is still on its way
        return;
    }
    commit(*p, c);
}

void HostCore::set_permission(const std::string& id, const std::string& permission, bool on) {
    auto* p = find(id);
    if (!p) return;
    const auto listed = [&](const std::vector<std::string>& list) { return std::find(list.begin(), list.end(), permission) != list.end(); };
    const bool required = listed(p->manifest.permissions);
    if (!required && !listed(p->manifest.optional_permissions)) return;
    auto& set = settings_.granted[id];
    if (on ? !set.insert(permission).second : !set.erase(permission)) return;
    save();
    access_changed(*p, on ? "granted" : "revoked");
    if (!on && required && (p->phase == Phase::active || p->phase == Phase::handshaking)) {
        stop(id);
        p->last_error = "必要權限已關閉：" + label(permission);
        if (!setup_.settings_source.empty()) p->last_error += "。請在「" + setup_.settings_source + "」允許，重載設定後再按「開始」。";
    }
    report_changed();
}

void HostCore::access_changed(Plugin& p, const std::string& reason) {
    ++p.access_epoch;
    if (reason == "revoked" && lease_.plugin == p.manifest.id) revoke_lease("revoked");
    const auto now = granted(p);
    if (!now.contains("ui.panel")) p.panels.clear();
    if (!now.contains("ui.map_overlay")) p.marks = Json();
    if (!now.contains("command.local")) p.commands.clear();
    if (!now.contains("input.binding")) p.hotkeys.clear();
    const auto it = conns_.find(p.conn);
    if (it == conns_.end()) return;
    it->second.pages.reset();
    it->second.changed.clear(); // their arguments may show what may no longer be read; action.pending has them
    transport_->withdraw(p.conn, "StaleEpoch", "permissions changed");
    // The old stream answers Gap from now on; its events are filtered again when the next one begins.
    Json names = Json(Json::Array{});
    for (const auto& name : now) names.push(name);
    tell(p, "AccessChanged", "", Json(Json::Object{{"accessEpoch", p.access_epoch}, {"reason", reason}, {"grantedPermissions", names}}));
}

void HostCore::set_limits(const game_api::Limits& limits) {
    settings_.spent.clear(); // a new budget the player has just approved
    replace_limits(limits);
}

void HostCore::replace_limits(const game_api::Limits& limits) {
    settings_.limits.max_per_purchase = std::max<std::int64_t>(0, limits.max_per_purchase);
    settings_.limits.max_total = std::max<std::int64_t>(0, limits.max_total);
    settings_.limits.min_zeny_left = std::max<std::int64_t>(0, limits.min_zeny_left);
    save();
    if (!game_ || game_->zeny() < settings_.limits.min_zeny_left) return;
    for (const auto& p : plugins_) {
        if (p.paused && p.overspent && used_up(p.manifest.id, character_) < settings_.limits.max_total) start(p.manifest.id);
    }
}

std::vector<game_api::PluginRow> HostCore::plugins() const {
    std::vector<game_api::PluginRow> out;
    for (const auto& p : plugins_) {
        game_api::PluginRow row;
        row.id = p.manifest.id;
        row.name = p.manifest.name;
        row.version = p.manifest.version;
        static constexpr const char* names[] = {"Disabled", "Spawning", "Handshaking", "Active", "Quiescing", "Stopped", "Faulted"};
        row.state = p.phase == Phase::active && p.paused ? "Paused" : p.phase == Phase::handshaking && p.attach ? "Waiting" : names[int(p.phase)];
        row.mode = mode(p);
        row.last_error = p.last_error;
        const auto allowed = granted(p);
        row.permissions.assign(allowed.begin(), allowed.end());
        row.wanted_permissions = p.manifest.permissions;
        row.wanted_permissions.insert(row.wanted_permissions.end(), p.manifest.optional_permissions.begin(), p.manifest.optional_permissions.end());
        row.controls = lease_.plugin == p.manifest.id;
        row.spent = used_up(p.manifest.id, character_);
        int unknown = 0;
        for (const auto& t : const_cast<Ledger&>(ledger_).all()) {
            if (t.plugin != p.manifest.id || !t.open()) continue;
            ++row.pending;
            unknown += t.state == State::Unknown;
        }
        if (const auto it = p.candidates.find(p.awaiting); it != p.candidates.end()) {
            row.asked_id = it->first;
            row.awaiting = it->second.summary.empty() ? "要求開始自動操作" : it->second.summary;
            if (unknown) row.awaiting += "（另有 " + std::to_string(unknown) + " 筆操作結果不明，請先自行核對）";
        } else if (unknown && p.candidates.contains(p.deferred)) {
            // Evidence may still settle it. Until then only the player can, also when active mode was allowed beforehand.
            row.asked_id = p.deferred;
            row.awaiting = "有 " + std::to_string(unknown) + " 筆操作結果不明，請自行核對後再繼續";
        }
        out.push_back(std::move(row));
    }
    return out;
}

std::vector<game_api::Panel> HostCore::panels() const {
    std::vector<game_api::Panel> out;
    for (const auto& p : plugins_) {
        for (const auto& [id, panel] : p.panels) out.push_back(panel);
    }
    return out;
}

void HostCore::panel_control(const std::string& plugin_id, const std::string& panel_id, const std::string& control_id, std::uint64_t revision,
                             const std::string& value) {
    auto* p = find(plugin_id);
    if (!p) return;
    const auto it = p->panels.find(panel_id);
    // A click on a picture of an older program or of a panel that has changed its controls since.
    if (it == p->panels.end() || revision > it->second.revision || !check_control_value(it->second.controls, control_id, value).empty()) return;
    tell(*p, "UiControlTriggered", "",
         Json(Json::Object{{"generation", p->generation}, {"panelId", panel_id}, {"controlId", control_id}, {"revision", revision}, {"value", value}}), "ui.panel");
}

Json HostCore::overlay() const {
    Json out;
    for (const auto& p : plugins_) {
        if (p.marks_map != map_epoch_) continue;
        for (const auto& mark : p.marks.as_array()) out.push(mark);
    }
    return out;
}

bool HostCore::local_command(const std::string& line) {
    const auto command = split_command(line);
    if (command.name.empty() || !known_commands_.contains(command.name)) return false;
    Json args = Json(Json::Array{});
    for (const auto& a : command.args) args.push(a);
    for (auto& p : plugins_) {
        if (p.commands.contains(command.name)) tell(p, "LocalCommand", "", Json(Json::Object{{"name", command.name}, {"args", args}}), "command.local");
    }
    return true;
}

bool HostCore::key_pressed(const std::string& key, bool by_hand) {
    const auto wanted = key_text(key);
    if (wanted.empty()) return false;
    for (auto& p : plugins_) {
        for (const auto& [id, hotkey] : p.hotkeys) {
            if (hotkey.key != wanted) continue;
            // While the host has it paused, a plugin is refused the lease, so its start key would do nothing. Not told
            // as well: the plugin would take the same press for a pause.
            if (id == "toggle" && p.paused && by_hand) {
                start(p.manifest.id);
                return true;
            }
            tell(p, "HotkeyTriggered", "", Json(Json::Object{{"actionId", id}}), "input.binding");
            return true;
        }
    }
    return false;
}

void HostCore::set_stop_key(const std::string& key) {
    if (key == stop_key_given_) return;
    stop_key_given_ = key;
    stop_key_ = key_text(key);
    if (stop_key_.empty()) return;
    // The stop comes first anyway (plugin_keys.cpp): a plugin's label must not say that the key does something else.
    for (auto& p : plugins_) {
        for (auto& [id, hotkey] : p.hotkeys) {
            if (hotkey.key == stop_key_) hotkey.key.clear();
        }
    }
}

void HostCore::shutdown() {
    if (closed_) return;
    closed_ = true;
    for (auto& p : plugins_) {
        if (p.phase == Phase::active || p.phase == Phase::handshaking) quiesce(p);
    }
    const auto running = [&] {
        for (const auto& c : transport_ ? transport_->take_closed() : std::vector<Transport::Closed>{}) {
            for (auto& p : plugins_) {
                if (p.conn == c.conn) p.conn = 0;
            }
        }
        return std::any_of(plugins_.begin(), plugins_.end(), [](const Plugin& p) { return p.phase == Phase::quiescing && (p.process ? p.process->alive() : p.conn != 0); });
    };
    const auto until = std::chrono::steady_clock::now() + std::chrono::duration<double, std::milli>(setup_.tuning.grace_ms);
    while (running() && std::chrono::steady_clock::now() < until) std::this_thread::sleep_for(std::chrono::milliseconds(10));
    for (auto& p : plugins_) {
        if (p.phase == Phase::quiescing) finish_stop(p);
    }
    if (transport_) transport_->stop();
    game_ = nullptr;
}

std::unique_ptr<Host> make_host(HostSetup setup) { return std::make_unique<HostCore>(std::move(setup)); }

} // namespace client::plugins
