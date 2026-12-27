// plugins: the inside of the host core. plugin_host.cpp: frames, epochs, lease, processes and the player's
// calls. plugin_host_requests.cpp: what a plugin may ask. plugin_host_actions.cpp: tickets and money.
#pragma once

#include "plugins/plugin_host.hpp"
#include "plugins/plugin_ipc_server.hpp"
#include "plugins/plugin_ledger.hpp"
#include "plugins/plugin_stream.hpp"
#include "plugins/plugin_ui.hpp"

#include <deque>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <vector>

namespace client::plugins {

struct Refusal { // an error reply of 266 §10
    std::string code, message;
    int retry_ms = -1;
};

class HostCore final : public Host {
public:
    explicit HostCore(HostSetup setup);
    ~HostCore() override;

    void pump(game_api::GamePort& game, double now_ms) override;
    void player_acted(game_api::Input what) override;
    void emergency_stop() override;
    void shutdown() override;
    std::vector<game_api::PluginRow> plugins() const override;
    void start(const std::string& id) override;
    void stop(const std::string& id) override;
    void pause(const std::string& id) override;
    void confirm_active(const std::string& id, bool accept) override;
    void set_permission(const std::string& id, const std::string& permission, bool on) override;
    game_api::Limits limits() const override { return settings_.limits; }
    // What the plugin has used up of max_total with this character, open payments included.
    [[nodiscard]] std::int64_t used_up(const std::string& plugin, const std::string& character) const;
    void set_limits(const game_api::Limits& limits) override;
    void replace_limits(const game_api::Limits& limits) override;
    std::vector<game_api::Panel> panels() const override;
    game_api::SnapshotCost snapshot_cost() const override { return cost_; }
    void panel_control(const std::string& plugin_id, const std::string& panel_id, const std::string& control_id, std::uint64_t revision,
                       const std::string& value) override;
    Json overlay() const override;
    bool local_command(const std::string& line) override;
    bool key_pressed(const std::string& key, bool by_hand) override;
    void set_stop_key(const std::string& key) override;
    void forget_game() override { game_ = nullptr; }
    std::uint16_t port() const override { return transport_ ? transport_->port() : 0; }
    bool connected(const std::string& id) const override;
    void offer_attach(const std::string& id) override;
    void start_own(const std::string& id) override;

private:
    enum class Phase { disabled, spawning, handshaking, active, quiescing, stopped, faulted };

    struct Candidate { // one profile.commit (266 §7.5)
        std::string id, mode, summary, meaning;
        std::string status; // committed, awaiting_confirmation, rejected, pending_operations
        std::string character;
        double at_ms = 0;
    };

    struct Poll { // an api.poll_tick waiting for something to tell
        std::uint64_t request = 0, after = 0;
        double until_ms = 0;
        std::vector<std::string> sections;
        std::map<std::string, std::uint64_t> known;
    };

    struct PageSet {
        std::string snapshot_id, header; // header: the members before "sections"
        std::vector<std::string> sections;
        std::uint64_t event_seq = 0;
        double until_ms = 0;
    };

    struct Conn {
        ConnId id = 0;
        std::string plugin;
        std::deque<Transport::Request> waiting; // age_ms holds the time of arrival from here on
        EventQueue events;
        std::optional<Stream> stream;
        Epochs stream_at; // session, map and access the stream was made in
        std::optional<Poll> poll;
        std::optional<PageSet> pages;
        std::vector<std::string> changed; // ticket ids to report with the next poll
    };

    struct Plugin {
        Manifest manifest;
        Phase phase = Phase::disabled;
        std::string last_error, token;
        std::unique_ptr<Process> process;
        bool attach = false;     // an outside program
        bool want_start = false; // at the next pump
        bool paused = false;
        bool overspent = false; // paused by stop_overspender(), not by the player
        bool lost = false; // quiescing because the connection broke, not because the player stopped it
        std::uint64_t generation = 0, profile_epoch = 0, access_epoch = 1;
        ConnId conn = 0;
        double deadline_ms = 0; // of the phase
        double started_ms = 0, restart_ms = -1;
        std::deque<double> faults; // times, last 10 minutes
        int faults_in_a_row = 0;

        bool active = false;          // mode
        std::string active_character; // the one it was confirmed for; empty: the next one
        std::map<std::string, Candidate> candidates;
        std::string awaiting; // candidate id waiting for the player
        std::string deferred; // candidate id waiting for unsettled operations

        std::map<std::string, game_api::Panel> panels;
        Json marks;
        std::uint64_t marks_map = 0;
        std::set<std::string> commands;
        struct Hotkey {
            std::string label, key;
        };
        std::map<std::string, Hotkey> hotkeys;
    };

    struct Lease {
        std::string plugin; // empty: nobody
        double until_ms = 0;
    };

    struct Observed { // one frame's view of the game, read only when somebody asks
        std::map<std::string, std::optional<game_api::Section>> sections;
        std::map<std::string, SectionPtr> texts;
    };

    // plugin_host.cpp
    void log(const std::string& text) const;
    [[nodiscard]] bool idle() const;
    [[nodiscard]] Plugin* find(const std::string& id);
    [[nodiscard]] const Plugin* find(const std::string& id) const;
    [[nodiscard]] Permissions granted(const Plugin& plugin) const;
    [[nodiscard]] Epochs epochs(const Plugin& plugin) const;
    [[nodiscard]] static const char* mode(const Plugin& plugin) { return plugin.active ? "active" : "observe"; }
    const std::optional<game_api::Section>& section(const std::string& name);
    [[nodiscard]] std::string scene();
    void watch_epochs();
    void take_events();
    void tell(Plugin& plugin, const std::string& type, const std::string& key, Json data, const std::string& permission = {}, bool wake = true);
    void tell_all(const std::string& type, const Json& data);
    void revoke_lease(const std::string& reason);
    void demote(Plugin& plugin, const std::string& reason); // active -> observe
    void access_changed(Plugin& plugin, const std::string& reason);
    void save();
    void begin(Plugin& plugin);
    void end_connection(Plugin& plugin); // everything that belongs to one generation
    void fault(Plugin& plugin, const std::string& why, bool retry);
    void finish_stop(Plugin& plugin);
    void quiesce(Plugin& plugin);
    void supervise();

    // plugin_host_requests.cpp
    using Params = const Json&;
    void receive();
    void hello(ConnId conn, Transport::Request& request);
    void handle(Conn& conn, Transport::Request& request);
    void send(ConnId conn, std::uint64_t request, Json result, bool sensitive = true);
    void refuse(ConnId conn, std::uint64_t request, const Refusal& refusal);
    [[nodiscard]] Json capabilities();
    std::optional<Refusal> read_sections(const Plugin& plugin, const Json& list, std::vector<std::string>& out);
    [[nodiscard]] SectionPtr project(const Plugin& plugin, const std::string& name);
    [[nodiscard]] bool stream_valid(const Conn& conn, const Plugin& plugin) const;
    void open_stream(Conn& conn, const Plugin& plugin, std::vector<std::string> sections);
    void snapshot(Conn& conn, Plugin& plugin, std::uint64_t request, Params params);
    void poll_tick(Conn& conn, Plugin& plugin, std::uint64_t request, Params params, double received_ms);
    void page(Conn& conn, std::uint64_t request, Params params);
    void answer_polls();
    void answer_state(Conn& conn, Plugin& plugin, std::uint64_t request, const Poll* poll);
    void send_page(Conn& conn, std::uint64_t request, std::size_t index, const std::string& first_extra);
    void query(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params);
    void login_call(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params);
    void ui_call(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params);
    void control_call(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params);
    void profile_call(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params);
    void commit(Plugin& plugin, Candidate& candidate);
    void send_candidate(Conn& conn, const Plugin& plugin, std::uint64_t request, const Candidate& candidate);

    // plugin_host_actions.cpp
    void action_call(Conn& conn, Plugin& plugin, std::uint64_t request, const std::string& cmd, Params params, double received_ms);
    void submit(Conn& conn, Plugin& plugin, std::uint64_t request, Params params, double received_ms, bool check_only);
    std::optional<Refusal> check_epochs(const Plugin& plugin, Params params, bool required) const;
    std::optional<Refusal> check_lanes(const ActionSpec& spec, const Json& args) const;
    void stop_overspender(const Ticket& paid);
    // What an owner of control is told: how long it lasts and what the player's limits still let it pay.
    [[nodiscard]] Json lease_answer(const std::string& plugin) const;
    // Empty: affordable, price filled in. Else the ticket reason.
    std::string check_money(const Plugin& plugin, const game_api::Action& action, const ActionSpec& spec, std::int64_t& price);
    [[nodiscard]] static std::string spent_key(const std::string& plugin, const std::string& character);
    void settle(Ticket& ticket, State state, const std::string& reason, const Json& evidence = {});
    void dispatch();
    void supersede_movement(const Ticket& by);
    void follow_tickets();
    void follow(Ticket& ticket);
    void reconcile(Ticket& ticket);
    bool take_back(Ticket& ticket, const std::string& reason); // true: it is settled as never sent
    void cancel_unsent(const std::string& plugin, const std::string& reason);
    [[nodiscard]] Belongings belongings();
    void report_changed();
    [[nodiscard]] Json pending(const Plugin& plugin);
    [[nodiscard]] bool may_read(const Ticket& ticket, const Permissions& granted) const;

    std::string label(const std::string& permission) const { return setup_.permission_label ? setup_.permission_label(permission) : permission; }
    HostSetup setup_;
    HostSettings settings_;
    std::shared_ptr<Transport> transport_;
    std::vector<Plugin> plugins_;
    std::map<ConnId, Conn> conns_;
    Ledger ledger_;
    Lease lease_;
    game_api::GamePort* game_ = nullptr;
    Observed observed_;
    game_api::SnapshotCost cost_;
    double now_ = 0;
    double acted_told_ms_ = -1e18; // the last ManualTakeover, for the ones without a lease
    std::uint64_t frame_ = 0, generation_ = 0, session_epoch_ = 1, map_epoch_ = 1, control_epoch_ = 1, next_stream_ = 0, next_snapshot_ = 0;
    std::uint64_t session_serial_ = 0, map_serial_ = 0;
    double session_since_ = 0;
    std::string character_;
    std::string stop_key_given_, stop_key_; // set_stop_key(): as given, and as key_text() writes it
    bool pumped_ = false, was_idle_ = true, closed_ = false;
    std::optional<Json> session_changed_, map_changed_; // told this frame, once the game's own data is merged in
    std::set<std::string> known_commands_;              // every name ever registered in this run
    std::string attach_token_;                          // HostSetup::attach_token until it is offered
};

} // namespace client::plugins
