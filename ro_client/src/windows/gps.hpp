#pragma once

#include "windows/navigation.hpp"
#include "windows/world_info_db.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <map>
#include <optional>
#include <set>
#include <string>
#include <vector>

// GPS (docs/3-features/35-movement/351-gps.md): follows a Navigator
// route by itself. Each step on the hero's map is walked in short pieces;
// a portal is simply walked into; a Kafra step walks up to the Kafra
// Employee, talks to her and answers the script's pages and menus
// (rathena npc/kafras/functions_kafras.txt F_Kafra -> "Use Teleport
// Service" -> F_KafTele destination menu), so the server warps the hero and
// takes the fee. The route only uses walking links, the Kafra teleport
// links of Navi_Link (type 204, "卡普拉" in the label) whose destination
// the Kafra menu names (kafra_menu_name), and the service NPCs of
// windows/gps_services.hpp (ships, the Eden Teleport Officer, the Juno
// Airship Representative) whose menus name the destination. A service step
// that fails (no NPC, a menu without the place, no warp) bans its link and
// plans again.
//
// No GL, SDL or packets here: the client gives a View each frame and the
// dialog packets (on_dialog) and carries out the Commands tick() returns
// (app/client_gps.cpp).
class Gps {
public:
    enum class Phase { off, walking, kafra_walk, talking, warping };
    struct Npc {
        std::uint32_t id = 0;
        std::string name; // the name shown and the server's name, joined
        int x = 0, y = 0;
    };
    // What the client sees this frame.
    struct View {
        double now_ms = 0;
        std::string map;
        ro::GridPoint cell{};
        bool ready = true;   // the map is loaded and the server takes requests
        bool walking = false; // the hero is moving
        bool dead = false;
        const ro::GatMap* gat = nullptr;
        std::vector<Npc> npcs;
        bool dialog_open = false; // the NPC window
        std::uint32_t dialog_npc = 0;
    };
    // One NPC dialog packet: the server's text (options as sent, ':'
    // split) and the options as the window shows them (twRO Chinese).
    struct Dialog {
        enum class Kind { say, next, close, menu, input, clear } kind = Kind::say;
        std::uint32_t npc = 0;
        std::string message;
        std::vector<std::string> options, shown;
    };
    struct Command {
        enum class Kind {
            walk,        // CZ_REQUEST_MOVE to cell
            talk,        // CZ_CONTACTNPC npc
            next,        // CZ_REQ_NEXT_SCRIPT
            choose,      // CZ_CHOOSE_MENU choice (1-based)
            cancel_menu, // CZ_CHOOSE_MENU 0xff
            close,       // CZ_CLOSE_DIALOG (the answer to ZC_CLOSE_DIALOG)
            hide_window  // the script ended by warping: only the window goes
        } kind = Kind::walk;
        ro::GridPoint cell{};
        std::uint32_t npc = 0;
        int choice = 0;
    };

    // Starts on the Navigator's current target (navi.active()): plans again
    // from (map, cell) with the GPS links. False (and a message) when there
    // is no target or no route.
    // budget: the most the trip's service NPCs may take (agent, 266 §15 navigate). 0 leaves every service
    // out; one that names a price over what is left, or no price, is not used. Nothing: no limit.
    bool start(Navigator& navi, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell, double now_ms,
               std::optional<std::int64_t> budget = std::nullopt);
    // How the last trip ended; none while one is running.
    enum class End { none, arrived, no_route, budget, stuck, service, dialog, dead, stopped };
    // Stops with a chat message (empty: none). The route stays on the
    // minimap; the GPS link filter is taken off the Navigator.
    void stop(Navigator& navi, const std::string& message, End end = End::stopped);
    [[nodiscard]] End end() const { return end_; }
    // Somebody gave the Navigator another target since start(): the trip no longer goes where it was sent.
    [[nodiscard]] bool retargeted(const Navigator& navi) const {
        return navi.target_map() != goal_map_ || navi.target_x() != goal_x_ || navi.target_y() != goal_y_;
    }
    // An outside program ordered this trip (it always names a budget). It ends when its target is changed, and a
    // script of the server (navigateto) does not change it.
    [[nodiscard]] bool ordered() const { return active() && budget_.has_value(); }
    // The player moved the hero (a ground click, an attack, a pick-up).
    void player_moved(Navigator& navi);
    void on_dialog(const Dialog& dialog);
    std::vector<Command> tick(Navigator& navi, const WorldInfoDb& db, const View& view);

    [[nodiscard]] bool active() const { return phase_ != Phase::off; }
    [[nodiscard]] Phase phase() const { return phase_; }
    [[nodiscard]] static const char* phase_name(Phase phase);
    // The status line ("GPS：走向卡普拉職員"); empty while off.
    [[nodiscard]] const std::string& status() const { return status_; }
    [[nodiscard]] const std::string& last_message() const { return last_message_; }
    [[nodiscard]] std::uint32_t kafra() const { return talk_npc_; }
    [[nodiscard]] int talk_stage() const { return stage_; }
    [[nodiscard]] const std::set<std::uint32_t>& skipped_links() const { return banned_; }
    [[nodiscard]] std::optional<ro::GridPoint> walk_target() const { return sent_; }

    // Chat lines for the client (drained by the caller).
    std::vector<std::string> messages;
    unsigned version = 0; // changes with the phase / status (redraw)

    // The Kafra teleport menu name of a map (functions_kafras.txt F_KafTele:
    // `if (@wrpD$[.@j] == "Izlude") warp "izlude", ...`); empty when no
    // Kafra menu leads there.
    [[nodiscard]] static std::string kafra_menu_name(const std::string& map);
    // The menu entry (0-based) for a destination: "Izlude -> 600 z" as the
    // server sends it, or the shown option starting with the map's twRO
    // name (Navi_Map); -1 when none.
    [[nodiscard]] static int destination_option(const std::vector<std::string>& options,
                                                const std::vector<std::string>& shown, const std::string& map,
                                                const std::string& display);
    // "Use Teleport Service" (F_Kafra menu) or its twRO text 使用傳送服務.
    [[nodiscard]] static int teleport_option(const std::vector<std::string>& options,
                                             const std::vector<std::string>& shown);
    // A Kafra Employee: "Kafra" in the server's name or 卡普拉 in twRO's.
    [[nodiscard]] static bool is_kafra(const std::string& name);
    // Whether GPS may use a Navi_Link (walking, or a Kafra teleport it can drive).
    [[nodiscard]] static bool usable_link(const WorldInfoDb::Link& link);
    // The same with a budget: nothing left leaves only the links that are walked, and who takes nothing.
    [[nodiscard]] static bool affordable_link(const WorldInfoDb::Link& link, std::optional<std::int64_t> budget);
    // agent: what a program's trip may cost. The Navigator takes a teleport as
    // soon as it saves one map, and nobody pays 600 z not to walk through one
    // door: 0 unless paying saves at least two, or nothing free leads there.
    [[nodiscard]] static std::int64_t fare(const Navigator& like, const WorldInfoDb& db, const std::string& map,
                                           ro::GridPoint cell, const std::string& to, int x, int y, std::int64_t budget);
    // gps-services: the menu entry (0-based) GPS picks on the service NPC of
    // a Navi_Link labelled `label` that leads to `map` (Navi_Map name
    // `display`). *destination is set when the entry names the destination,
    // cleared when it only goes on (Kafra "Use Teleport Service", a ship's
    // "All Aboard!"). -1 when no entry fits.
    [[nodiscard]] static int menu_option(const std::string& label, const std::string& map, const std::string& display,
                                         const std::vector<std::string>& options, const std::vector<std::string>& shown,
                                         bool* destination = nullptr);

private:
    bool replan(Navigator& navi, const WorldInfoDb& db, const std::string& map, ro::GridPoint cell);
    void set_status(std::string text);
    static std::optional<ro::GridPoint> side_step(const ro::GatMap& gat, ro::GridPoint hero, ro::GridPoint refused, int n);
    void say(const std::string& text);
    std::vector<Command> drive_dialog(Navigator& navi, const WorldInfoDb& db, const View& view);
    // A service step failed: ban its link, plan again (stop when no route).
    void skip_link(Navigator& navi, const WorldInfoDb& db, const View& view, const std::string& reason);
    // One menu names every fare of the town, and all its Kafras charge the same (functions_kafras.txt F_KafSet).
    // Without this a hero with too little asked each of them for each place, up and down the town for minutes.
    void learn_prices(const Navigator& navi, const WorldInfoDb& db, const Dialog& menu);

    Phase phase_ = Phase::off;
    std::string status_, last_message_, map_;
    End end_ = End::none;
    std::string goal_map_; // where start() was sent (retargeted)
    int goal_x_ = 0, goal_y_ = 0;
    std::optional<std::int64_t> budget_; // what is left of it
    bool over_budget_ = false;           // a service was left out for its price
    std::set<std::uint32_t> banned_; // Navi_Link ids whose Kafra / service NPC failed
    std::map<std::uint32_t, std::int64_t> prices_; // by Navi_Link id; kept from trip to trip
    // Walking.
    std::optional<ro::GridPoint> sent_;
    double sent_ms_ = -1e12, moved_ms_ = 0, near_ms_ = -1, unreachable_ms_ = -1;
    ro::GridPoint last_cell_{}, behind_{}; // where the hero is, and the cell before it
    // A walk the server ignored (its map differs from the client's .gat:
    // rathena drops a request whose path is over 14 cells without a straight
    // line, unit_walktoxy OFFICIAL_WALKPATH): where the hero stood when it was
    // sent, how much shorter the next piece is (0: 14 cells, then 7, 3, 1),
    // and, once one-cell pieces fail too, which side step to try.
    ro::GridPoint sent_from_{}, refused_{~0u, ~0u}; // refused_: the last single cell it would not walk onto
    int shrink_ = 0, side_ = 0, careful_ = 0;
    // Standing at the nearest cell to a portal the client thinks is blocked:
    // since when, and which cell round the portal to ask for next.
    double at_portal_ms_ = -1;
    int portal_try_ = 0, portal_step_ = -1;
    // Talking: the Kafra, how far the script got (0 asked nothing yet,
    // 1 chose the teleport service, 2 chose the destination), the packet
    // waiting for an answer and when it came.
    std::uint32_t talk_npc_ = 0;
    int stage_ = 0, menus_ = 0;
    std::string who_, label_; // "卡普拉職員" / "船員"; the step's Navi_Link label
    std::string destination_, destination_display_;
    std::optional<Dialog> pending_;
    std::vector<std::string> said_; // lines of the current page (server text)
    double talk_ms_ = 0, pending_ms_ = 0, answered_ms_ = -1; // answered: the last next / choice / close sent
    // A portal whose NPC says something before it warps (academy.txt #intro_to_izlude): its pages are turned, but
    // GPS answers no question there.
    bool portal_talk_ = false;
    std::vector<Dialog> passing_; // what an NPC said while walking, until it is known who it is
    bool talks_at_portal(const Navigator& navi, const View& view) const;
    bool seen_dialog_ = false, closed_ = false;            // closed: GPS closed or cancelled the window itself
};

// The GPS button left of the minimap (WorldInfoWindows::gps_button), four
// states after the user's design (2026-12-11, docs/3-features/35-movement/351-gps.md §2):
//   find   - no route: opens the navigation window and waits for a target;
//   start  - a route and GPS off: sets off (also resumes after a pause);
//   pause  - GPS running: stops walking, the route stays;
//   disarm - pressed again while waiting for a target: stops waiting.
// The fourth state, cancel, is its own 取消 button (gps_cancel_shown).
// has_route: navi.active() && !navi.arrived().
enum class GpsPress { find, start, pause, disarm };
[[nodiscard]] GpsPress gps_press(bool gps_active, bool armed, bool has_route);
// 取消 is shown while there is something to cancel: a route, or GPS waiting
// for a target.
[[nodiscard]] inline bool gps_cancel_shown(bool has_route, bool armed) { return has_route || armed; }
