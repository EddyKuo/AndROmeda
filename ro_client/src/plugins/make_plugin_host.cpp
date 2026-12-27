#include "plugins/make_plugin_host.hpp"

#include "app/client_options.hpp"
#include "app/preferences.hpp"
#include "plugins/attach_host.hpp"
#include "plugins/plugin_instances.hpp"
#include "plugins/plugin_manifest.hpp"
#include "plugins/plugin_permissions.hpp"
#include "plugins/plugin_policy.hpp"
#include "plugins/plugin_process.hpp"
#include "plugins/plugin_settings.hpp"
#include "plugins/private_file.hpp"
#include "windows/command_table.hpp"
#include "world/emotions.hpp"

#include <SDL3/SDL_filesystem.h>

#include <algorithm>
#include <cstdio>
#include <iostream>
#include <random>
#include <system_error>

namespace client::plugins {

namespace {

namespace fs = std::filesystem;
using game_api::PluginRow;

// The project has no release number yet; own choice, raised by hand with the plugin platform.
constexpr const char* client_version = "1.0.0";

// Changes when a game archive is swapped or updated, so that a plugin drops what it cached.
std::string asset_fingerprint(const std::vector<std::string>& sources) {
    std::uint64_t hash = 1469598103934665603ull; // FNV-1a
    const auto add = [&](std::string_view text) {
        for (const char c : text) hash = (hash ^ static_cast<unsigned char>(c)) * 1099511628211ull;
        hash = (hash ^ 0xff) * 1099511628211ull;
    };
    for (const auto& source : sources) {
        const auto path = path_from(source);
        std::error_code error;
        add(path_utf8(path.filename()));
        const auto size = fs::file_size(path, error);
        add(error ? "-" : std::to_string(size));
        const auto time = fs::last_write_time(path, error);
        add(error ? "-" : std::to_string(time.time_since_epoch().count()));
    }
    char text[17];
    std::snprintf(text, sizeof text, "%016llx", static_cast<unsigned long long>(hash));
    return text;
}

std::string new_instance_id() {
    std::random_device random;
    char text[17];
    std::snprintf(text, sizeof text, "%08x%08x", unsigned(random()), unsigned(random()));
    return text;
}

// Commands the chat box already has; a plugin cannot take them.
std::vector<std::string> own_commands() {
    std::vector<std::string> out{"plugin"};
    for (const auto& category : command_table::categories()) {
        for (const auto& entry : category.entries) out.push_back(entry.command);
    }
    for (const auto& emotion : emotions) {
        for (const auto& name : emotion.commands) {
            if (!name.empty()) out.emplace_back(name);
        }
    }
    return out;
}

// What the player wrote in the settings file of the program that started this client (--plugin-policy). What was
// spent counts for this run: there is nothing to keep.
class PolicyFile final : public SettingsStore {
public:
    explicit PolicyFile(const std::string& file) : file_(path_from(file)) {
        if (file.empty()) return;
        if (const auto text = read_small_file(file_, max_policy)) policy_ = parse_policy(text_ = *text);
        if (!policy_) tell("cannot be used; permissions and limits are those of the plugin window");
    }
    [[nodiscard]] const std::optional<Policy>& policy() const { return policy_; }
    // The new one when the player has changed it. A mistake in it leaves the old one in force.
    std::optional<Policy> changed() {
        const auto text = read_small_file(file_, max_policy);
        if (!text) {
            // Once is no sign of anything: it is being replaced.
            if (++missed_ == 2) tell("is gone; what it said last stays in force");
            return std::nullopt;
        }
        missed_ = 0;
        if (*text == text_) return std::nullopt;
        text_ = *text;
        auto now = parse_policy(text_);
        if (!now || now->plugin != policy_->plugin) {
            tell("is damaged; what it said before stays in force");
            return std::nullopt;
        }
        return policy_ = std::move(now);
    }
    HostSettings load() override { return policy_ ? HostSettings{{{policy_->plugin, policy_->permissions}}, policy_->limits, {}} : HostSettings{}; }
    void save(const HostSettings&) override {}

private:
    static constexpr std::size_t max_policy = 64 * 1024;
    void tell(const char* what) const { std::cerr << "plugins: " << path_utf8(file_) << ' ' << what << '\n'; }
    fs::path file_;
    std::string text_;
    std::optional<Policy> policy_;
    int missed_ = 0;
};

class ClientPlugins final : public game_api::PluginHost, public AttachHost {
public:
    ClientPlugins(const Options& options, const HostPlaces& places, ManifestScan scan, const CoreFactory& core)
        : settings_(places.settings), policy_(options.plugin_policy), launcher_(make_launcher(places.root.empty() ? fs::path{} : places.root / "logs" / "plugins")) {
        for (const auto& bad : scan.bad) {
            PluginRow row;
            row.id = row.name = bad.folder;
            row.state = "Invalid", row.last_error = bad.reason;
            invalid_.push_back(std::move(row));
            std::cerr << "plugins: " << bad.folder << ": " << bad.reason << '\n';
        }

        HostSetup setup;
        setup.launcher = launcher_.get(), setup.store = &settings_;
        setup.client_version = client_version, setup.asset_version = asset_fingerprint(options.sources);
        setup.instance_id = new_instance_id();
        setup.read_only_storage = places.root.empty();
        if (!places.root.empty()) setup.storage_root = places.root / "plugins";
        setup.reserved_commands = own_commands();
        setup.allow_active = options.plugin_allow_active;
        if (const auto& policy = policy_.policy()) {
            setup.store = &policy_, setup.settings_source = policy->source;
            if (policy->allow_active) setup.allow_active.insert(policy->plugin);
        }
        const auto ruled_out = [&](const std::string& id) { return policy_.policy() && policy_.policy()->plugin != id; };
        setup.permission_label = permission_label;
        if (options.trace) setup.log = [](const std::string& line) { std::cerr << "plugins: " << line << '\n'; };

        const auto installed = [&](const std::string& id) {
            return std::ranges::find(scan.manifests, id, &Manifest::id) != scan.manifests.end();
        };
        std::vector<std::string> wanted;
        for (const auto& id : options.plugins) {
            if (!installed(id)) std::cerr << "--plugin " << id << ": not installed in " << path_utf8(places.plugins) << '\n';
            else if (ruled_out(id)) std::cerr << "--plugin " << id << ": --plugin-policy is for another plugin\n";
            else if (std::ranges::find(wanted, id) == wanted.end()) wanted.push_back(id);
        }
        if (!options.plugin_attach.empty()) {
            if (options.plugins.empty() && scan.manifests.size() == 1 && !ruled_out(scan.manifests.front().id)) wanted.push_back(scan.manifests.front().id);
            if (wanted.empty()) std::cerr << "--plugin-attach: name the plugin with --plugin ID\n";
            else attach_id_ = wanted.front();
        }
        setup.attach_id = outside_id_ = attach_id_;
        for (const auto& id : wanted) {
            if (id != attach_id_) setup.start_ids.push_back(id);
        }

        seen_.server = options.account.host + ":" + std::to_string(options.account.port);
        const auto instances = places.root.empty() ? fs::path{} : places.root / "runtime" / "instances";
        if (!instances.empty()) remove_stale_instances(instances);
        files_ = std::make_unique<InstanceFiles>(instances, path_from(options.plugin_attach), options.instance, setup.instance_id);
        if (options.plugin_ipc_folder) files_->remove_folder_at_end();
        setup.files = files_.get();

        const auto manifests = scan.manifests;
        setup.manifests = std::move(scan.manifests);
        core_ = core(std::move(setup));
        if (!core_) return; // make_plugin_host() gives this object up
        // With a policy nothing is asked: what it lacks is told in the panel, with the name of its settings file.
        if (policy_.policy()) wanted.clear();
        consent_ = std::make_unique<Consent>(consent_asks(manifests, core_->plugins(), wanted), *this, [this](const std::string& id) {
            if (id == attach_id_) files_->refuse(id);
        });
    }

    Consent& consent() { return *consent_; }
    [[nodiscard]] bool has_core() const { return core_ != nullptr; }

    void pump(game_api::GamePort& game, double now_ms) override {
        core_->pump(game, now_ms);
        if (!restart_.empty()) start_stopped();
        files_->set_attached(!attach_id_.empty() && core_->connected(attach_id_));
        if (now_ms >= next_look_ms_) next_look_ms_ = now_ms + 1000, look(game), follow_policy(), files_->set_own(own_plugins()), answer_request();
        if (!hand_over_.empty() && resting(state(hand_over_))) offer_attach(std::exchange(hand_over_, {}));
        files_->update(seen_, now_ms);
    }
    void player_acted(game_api::Input what) override { core_->player_acted(what); }
    void emergency_stop() override {
        restart_.clear();
        hand_over_.clear();
        core_->emergency_stop();
    }
    void shutdown() override {
        restart_.clear();
        hand_over_.clear();
        core_->shutdown();
    }

    std::vector<PluginRow> plugins() const override {
        auto rows = core_->plugins();
        rows.insert(rows.end(), invalid_.begin(), invalid_.end());
        if (const auto& policy = policy_.policy()) { // the others have no permission and cannot run
            std::erase_if(rows, [&](const PluginRow& row) { return row.id != policy->plugin; });
            if (rows.empty()) {
                PluginRow missing;
                missing.id = missing.name = policy->plugin, missing.state = "Invalid", missing.last_error = "沒有安裝這個外掛。";
                rows.push_back(std::move(missing));
            }
        }
        return rows;
    }
    void start(const std::string& id) override {
        if (hand_over_ == id) return; // its place is promised to the program outside
        // Still saying goodbye: started again once it is gone.
        if (state(id) == "Quiescing") {
            if (std::ranges::find(restart_, id) == restart_.end()) restart_.push_back(id);
        } else {
            core_->start(id);
        }
    }
    void stop(const std::string& id) override {
        std::erase(restart_, id);
        if (hand_over_ == id) hand_over_.clear();
        core_->stop(id);
    }
    void pause(const std::string& id) override { core_->pause(id); }
    void offer_attach(const std::string& id) override {
        // Refused by the core while it runs or another one waits: the place stays with whom it had.
        if (resting(state(id)) && (attach_id_.empty() || attach_id_ == id || resting(state(attach_id_)))) attach_id_ = id;
        core_->offer_attach(id);
    }
    void start_own(const std::string& id) override {
        const auto was = state(id);
        if (was == "Quiescing") return start(id); // a restart keeps the way it was started
        if (id == outside_id_ && resting(was)) return offer_attach(id);
        core_->start_own(id);
        if (attach_id_ == id && resting(was)) attach_id_.clear();
    }
    void confirm_active(const std::string& id, bool accept) override { core_->confirm_active(id, accept); }
    void set_permission(const std::string& id, const std::string& permission, bool on) override { core_->set_permission(id, permission, on); }
    game_api::Limits limits() const override { return core_->limits(); }
    void set_limits(const game_api::Limits& limits) override { core_->set_limits(limits); }
    std::string settings_source() const override { return policy_.policy() ? policy_.policy()->source : std::string{}; }
    std::vector<game_api::Panel> panels() const override { return core_->panels(); }
    game_api::SnapshotCost snapshot_cost() const override { return core_->snapshot_cost(); }
    void panel_control(const std::string& plugin_id, const std::string& panel_id, const std::string& control_id,
                       std::uint64_t revision, const std::string& value) override {
        core_->panel_control(plugin_id, panel_id, control_id, revision, value);
    }
    game_api::Json overlay() const override { return core_->overlay(); }
    bool local_command(const std::string& line) override { return core_->local_command(line); }
    bool key_pressed(const std::string& key, bool by_hand) override { return core_->key_pressed(key, by_hand); }
    void set_stop_key(const std::string& key) override { core_->set_stop_key(key); }

private:
    static bool resting(const std::string& state) { return state == "Disabled" || state == "Stopped" || state == "Faulted"; }
    std::vector<std::string> own_plugins() const {
        std::vector<std::string> out;
        for (const auto& row : core_->plugins()) {
            if (row.id != attach_id_ && !resting(row.state)) out.push_back(row.id);
        }
        return out;
    }
    // A program started outside wants the place of the same plugin. Only where the player has let that plugin run:
    // the copy that this client started makes room, or the client was started to be used from outside. One that is
    // connected from outside already is never sent away: two of them would take turns for ever.
    void answer_request() {
        if (consent_->visible()) return; // the player's answer comes first
        const auto id = files_->take_request();
        if (!id) return;
        const auto own = own_plugins();
        if (std::ranges::find(own, *id) != own.end()) {
            stop(*id);
            hand_over_ = *id;
        } else if (*id == outside_id_ && resting(state(*id))) {
            offer_attach(*id);
        }
    }
    std::string state(const std::string& id) const {
        for (const auto& row : core_->plugins()) {
            if (row.id == id) return row.state;
        }
        return {};
    }
    void start_stopped() {
        std::erase_if(restart_, [&](const std::string& id) {
            if (state(id) == "Quiescing") return false;
            core_->start(id);
            return true;
        });
    }
    void follow_policy() {
        if (!policy_.policy()) return;
        const auto before = *policy_.policy();
        const auto now = policy_.changed();
        if (!now) return;
        for (const auto& name : before.permissions) {
            if (!now->permissions.contains(name)) core_->set_permission(now->plugin, name, false);
        }
        for (const auto& name : now->permissions) {
            if (!before.permissions.contains(name)) core_->set_permission(now->plugin, name, true);
        }
        if (now->limits != before.limits) core_->replace_limits(now->limits); // what was spent in this run stays spent
    }
    // What `ro-agent --attach` lists this client by.
    void look(game_api::GamePort& game) {
        InstanceInfo info;
        const auto session = game.section("session"), self = game.section("self");
        if (session) info.map = session->value["map"].as_string();
        if (self) {
            info.character = self->value["name"].as_string(), info.job = self->value["jobName"].as_string();
            const auto& level = self->value["baseLevel"];
            if (level.is_number()) info.level = int(level.as_number());
        }
        info.server = seen_.server;
        seen_ = std::move(info); // on the login screen again: no character
    }

    // In this order: the core uses the first four until it is gone.
    SettingsFile settings_;
    PolicyFile policy_;
    std::unique_ptr<Launcher> launcher_;
    std::unique_ptr<InstanceFiles> files_;
    std::unique_ptr<Host> core_;
    std::unique_ptr<Consent> consent_;
    std::string attach_id_;
    std::string outside_id_; // for whom this client was started: --plugin-attach, --plugin-ipc-file
    std::string hand_over_;  // our own copy is saying goodbye; then an outside one is let in
    std::vector<PluginRow> invalid_;
    std::vector<std::string> restart_;
    InstanceInfo seen_;
    double next_look_ms_ = 0;
};

} // namespace

HostPlaces host_places(const Options& options) {
    HostPlaces out;
    if (!options.plugin_dir.empty()) {
        out.plugins = path_from(options.plugin_dir);
    } else if (const char* base = SDL_GetBasePath()) {
        out.plugins = path_from(base) / "plugins";
    }
    if (options.no_prefs) return out;
    const auto standard = Preferences::default_file();
    if (standard) out.root = standard->parent_path();
    const auto preferences = options.prefs_file.empty() ? standard.value_or(fs::path{}) : path_from(options.prefs_file);
    if (!preferences.empty()) {
        out.settings = preferences;
        out.settings.replace_extension(".plugins.json"); // preferences.ini -> preferences.plugins.json
    }
    return out;
}

std::unique_ptr<game_api::PluginHost> make_plugin_host(const Options& options, const HostPlaces& places, const CoreFactory& core) {
    const bool asked = !options.plugins.empty() || !options.plugin_attach.empty() || !options.plugin_dir.empty();
    if (const char* why = plugins_off(options)) {
        if (asked) std::cerr << "plugins: off in this run (" << why << ")\n";
        return nullptr;
    }
    auto scan = scan_plugins(places.plugins);
    if (scan.manifests.empty() && scan.bad.empty() && !asked) return nullptr;
    auto out = std::make_unique<ClientPlugins>(options, places, std::move(scan), core);
    return out->has_core() ? std::move(out) : nullptr;
}

std::unique_ptr<game_api::PluginHost> make_plugin_host(const Options& options) {
    return make_plugin_host(options, host_places(options), make_host);
}

Consent* login_consent(game_api::PluginHost* host) {
    auto* ours = dynamic_cast<ClientPlugins*>(host);
    return ours ? &ours->consent() : nullptr;
}

} // namespace client::plugins
