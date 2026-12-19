// skill-sweep: --skill-sweep PLAN.tsv casts every active skill of the chosen
// jobs on a test character and records what happened, one row per skill
// (tools/testing/skill_sweep.py drives it and sorts the results).
//
// For each job: GM commands (@jobchange, levels, @allskill, @allstats), then
// for each skill the job lists first (skill_sweep_plan.hpp): @heal and
// @resetcooltime, the items, ammunition, weapon, spirit spheres and State the
// skill needs (rathena skill_db Requires), a target monster (@monster) for
// enemy and ground skills, the cast, a screenshot while the effect plays, and
// a raw row: what the server answered (Online::status() lines), the cast bar,
// the effect IDs played, damage / heal numbers and new status icons.
// tools/testing/skill_sweep.py classifies the rows.
//
// Reads Online's public state only; ClientApp calls observe() just before
// render_effects() (the effect events of this frame are still queued) and
// step() before present() (the frame is drawn, so a screenshot shows it).
#pragma once

#include "sweep/skill_sweep_combo.hpp"
#include "sweep/skill_sweep_plan.hpp"

#include "ro/gat.hpp"

#include <cstdint>
#include <deque>
#include <fstream>
#include <functional>
#include <map>
#include <optional>
#include <array>
#include <set>
#include <string>
#include <vector>

namespace client {

class Online;
struct Character;
struct World;

namespace skill_sweep {

struct Config {
    std::string plan;          // --skill-sweep PLAN.tsv
    std::string out = ".";     // --sweep-out DIR: raw.tsv and shots/ (PNG, half size)
    std::vector<int> jobs;     // --sweep-jobs 4,8 (empty: all)
    // --sweep-skills 41,50: cast only these skills (empty: all). The plan's
    // other rows still count for the job's @questskill list (begin_job).
    std::set<int> skills;
    std::string map = "prt_fild08";
    ro::GridPoint spot{170, 370}; // --sweep-spot MAP,X,Y
    std::uint32_t mob = 2410;  // --sweep-mob ID (DUMMY_100: rathena/db/re/mob_db.yml, Ai 06, 99,999,999 HP)
    int limit = 0;             // --sweep-limit N: stop after N skills (0: no limit)
    bool quit = true;          // --sweep-stay 1: keep the client open when done
    std::string party;         // --sweep-party NAME: @party NAME first (skills that need a party)
    // --sweep-ally NAME: a second character (a client run with
    // --sweep-partner) that the hero invites to its party; ally casts go
    // on it. Without it ally casts go on the hero itself.
    std::string ally;
    // --sweep-mob-at DX,DY: @monster from this many cells off the test spot,
    // then back, so the target does not stand on the hero (0,0: from the spot).
    int mob_dx = 0, mob_dy = 0;
    // --sweep-motion-shots 0,300,800: more screenshots this many ms after the
    // skill's first effect or number (skill-motion), named NAME_mMS.png, with
    // a full-size crop on the hero (NAME_mMS_on.png) to see its action.
    std::vector<int> motion_shots;
};

// --sweep-partner MAP,X,Y: the idle second character. It stands on that cell
// (@warp when it is elsewhere), comes back to life (@alive) and takes any
// party invitation, so the sweep's hero can cast ally skills on it.
struct PartnerConfig {
    std::string map;
    ro::GridPoint spot{};
};
[[nodiscard]] std::optional<PartnerConfig> partner_config(const std::map<std::string, std::string>& args);

// --sweep-* options (the name after "--sweep-" -> value) into a Config.
[[nodiscard]] Config make_config(const std::string& plan, const std::map<std::string, std::string>& args);

// What ClientApp hands over each frame.
struct Frame {
    Online& online;
    Character& hero;
    const World& world;
    const std::string& map_name;
    double now_ms;
    std::function<void(const std::string&)> say; // a chat line / GM command
    // Cancels a skill menu the last skill opened (warp list, Auto Spell, ...;
    // CoverageExtras::owns_dialog); true when one was open.
    std::function<bool()> close_menu;
    // "#pick_list <item>": answers an open item list or making list with this
    // item (true: it was there and the answer went out).
    std::function<bool(std::uint32_t)> pick_item;
    // The chat box lines since the last observe (text, error colour).
    const std::vector<std::pair<std::string, bool>>* chat = nullptr;
    // Where a unit's feet are on the screen, in frame buffer pixels (y down).
    std::function<std::optional<std::array<float, 2>>(std::uint32_t unit)> screen_of;
};

// Shot: the PNG path, and a point of the frame buffer to centre a second,
// full-size crop on (the target monster), when there is one.
using Shoot = std::function<bool(const std::string& path, std::optional<std::array<float, 2>> focus)>;

// A case's "#stay_dead" setup token: the hero tells the partner in party chat
// to stay dead for this case (no @alive), and to come back after it
// (WM_DEADHILLHERE needs a dead party member). The partner gives up waiting
// after stay_dead_max_ms in case the "off" line never comes.
// No leading '#' or '@': rathena takes a party line that starts with the
// charcommand symbol as "#<command> <char name>" (atcommand.cpp is_atcommand,
// sscanf "%255s %23s"), answers "#stay_dead failed. Player not found." and
// never sends it to the party (clif.cpp clif_process_message). Round 5: the
// partner never got "#stay_dead on" and @alive'd itself after "#kill".
inline constexpr const char* stay_dead_on = "sweep: stay_dead on";
inline constexpr const char* stay_dead_off = "sweep: stay_dead off";
inline constexpr double stay_dead_max_ms = 120'000;
// A case's "#ally_equip ID..." setup or cleanup token: the hero tells the
// partner in party chat to wear these items again (same naming rule as
// stay_dead). @jobchange takes off what the new job cannot wear (rathena
// pc.cpp pc_jobchange 10985-10990), so the soul-link cases that change the
// ally's job left it without its Rod, and SOA_TALISMAN_* after them failed
// with cause 95 (talismanofwarrior.cpp:21 needs a weapon in the right hand).
// The partner gives up after ally_equip_max_ms (an item its job cannot wear).
inline constexpr const char* ally_equip_line = "sweep: ally equip";
inline constexpr double ally_equip_max_ms = 10'000;

class Partner {
public:
    explicit Partner(PartnerConfig config) : config_(std::move(config)) {}
    void step(Frame& frame);
    [[nodiscard]] bool staying_dead(double now_ms) const { return stay_dead_until_ms_ > now_ms; }

private:
    PartnerConfig config_;
    double next_say_ms_ = 0;
    double stay_dead_until_ms_ = 0;
    bool was_dead_ = false;
    std::vector<std::uint32_t> to_equip_; // "#ally_equip": items still to put on
    double equip_until_ms_ = 0;
};

class Driver {
    friend class Partner; // inventory_index, worn ("#ally_equip")

public:
    explicit Driver(Config config);
    [[nodiscard]] bool ok() const { return !plan_.empty(); }
    // Effect events, popups and status icons of this frame (before render_effects).
    void observe(Frame& frame);
    // Commands, casts and the screenshot (after the frame is drawn, before
    // present). shoot(path) saves the window as a half-size PNG. Returns
    // false once the sweep is over and the client should quit.
    bool step(Frame& frame, const Shoot& shoot);
    // control (docs/2-dev/21-client/215-mcp-checklist.md MCP-07): each raw.tsv row as it is written, column
    // names and values, for the shared event record (events.jsonl).
    std::function<void(const std::vector<std::string>& names, const std::vector<std::string>& values)> on_row;
    [[nodiscard]] const std::string& out_dir() const { return config_.out; }

private:
    enum class Phase { start, ally_wait, job, job_wait, skill_prep, skill_equip, skill_target, skill_combo, skill_cast, skill_after, finish, done };
    struct Pending {
        std::string say;
        double gap_ms = 0;
    };
    struct Observed {
        std::map<std::string, int> effects;       // EffectTable ID -> count, after the cast bar
        std::map<std::string, int> cast_effects;  // during the cast bar
        std::vector<std::string> popups;          // "self:+123", "target:456"
        std::set<std::uint16_t> self_status;      // EFST IDs that started or were refreshed
        std::set<std::uint32_t> target_status;
        std::set<std::uint32_t> units;            // new ground skill unit types
        std::vector<std::string> lines;           // Online::status() as it changed
        std::vector<std::string> chat;            // chat box lines; "!" in front = error colour
        double cast_ms = 0;
        bool casting = false, cast_seen = false;
        double cast_end_ms = -1;
        double first_event_ms = -1;
    };

    void begin_job(Frame& frame, int job);
    void prep_skill(Frame& frame, const PlanRow& row);
    void equip_needs(Frame& frame, const PlanRow& row);
    void cast(Frame& frame, const Task& task);
    // The combo / trap steps before the cast (skill_sweep_combo.hpp).
    void run_combo(Frame& frame);
    void write_row(const Task& task, const std::string& note, int level = 0);
    // The ally's unit ID: the party member named Config::ally (0: none yet).
    [[nodiscard]] std::uint32_t ally_id(const Online& online) const;
    void next_row(double now_ms, double gap_ms = 0);
    void queue(const std::string& line, double gap_ms = 350) { pending_.push_back({line, gap_ms}); }
    [[nodiscard]] std::optional<std::uint32_t> find_target(Frame& frame, std::uint32_t mob) const;
    [[nodiscard]] static std::uint32_t inventory_count(const Online& online, std::uint32_t item);
    [[nodiscard]] static std::optional<std::uint16_t> inventory_index(const Online& online, std::uint32_t item, bool unworn);
    [[nodiscard]] static bool worn(const Online& online, std::uint32_t item);

    Config config_;
    std::vector<PlanRow> plan_;
    std::set<DoneKey> done_;
    std::vector<int> jobs_;
    std::size_t job_at_ = 0;
    int job_ = -1;
    std::vector<Task> rows_;
    std::size_t row_at_ = 0;
    int tested_ = 0;
    std::ofstream raw_;

    Phase phase_ = Phase::start;
    std::deque<Pending> pending_;
    double next_say_ms_ = 0, wait_until_ = 0, phase_since_ = 0;
    std::string state_on_; // the skill_db State set up now
    std::string state_off_;
    std::uint32_t target_ = 0;
    std::uint32_t ally_ = 0;     // the partner, when an ally cast found it in sight
    std::uint32_t cast_to_ = 0;  // the unit the skill was cast on (target_, the ally or the hero)
    std::string cast_note_;      // "ally:self" when an ally cast went on the hero
    double ally_since_ = 0, ally_invite_ms_ = 0;
    std::optional<ro::GridPoint> target_cell_;
    std::string target_info_; // "class name (x,y)" of the target, for raw.tsv
    int retries_ = 0;
    bool rewarped_ = false; // this row was cast again after a warp
    bool spirit_linked_ = false; // @useskill <soul link> sent for this row
    bool setup_sent_ = false; // prep_skill queued the row's setup, so its cleanup runs too
    std::size_t rewarped_row_ = std::size_t(-1);
    double equip_deadline_ = -1; // skill_equip waits for the required gear until then
    std::string gear_note_;      // "gear:..." when the required gear never got worn
    bool ammo_sent_ = false;
    int silent_run_ = 0;          // skills in a row with no answer at all     // the ammo wear request of this row went out
    double cast_at_ = 0, shot_at_ = -1, last_observe_ = 0;
    bool shot_taken_ = false, said_done_ = false;
    std::size_t motion_next_ = 0; // skill-motion: the next of config_.motion_shots
    std::string shot_, crop_;
    Observed seen_;
    std::map<std::uint16_t, double> status_before_;
    std::set<std::uint32_t> target_status_before_;
    std::set<std::uint32_t> units_before_;
    std::string last_line_;
    // skill_combo: the steps of this row, the one running, when it started
    // and whether its request went out; the trap unit the cast goes on.
    std::vector<ComboStep> combo_steps_;
    std::size_t combo_at_ = 0;
    double combo_since_ = 0;
    bool combo_sent_ = false;
    bool combo_retried_ = false; // the chain ran again after a cast with no effect
    std::uint32_t trap_unit_ = 0;
    int combo_resends_ = 0;      // stance casts sent again in this step
    bool combo_cast_seen_ = false; // client batch 12: the status step's own cast began
    double combo_resend_ms_ = 0; // when the row's own combo cast goes again (0: first look)
    std::set<std::uint32_t> combo_units_before_;
    // Round-3 cases (PlanRow::setup): a trap or ground unit was placed since
    // the last "#fresh" (which leaves the map so rathena clears the hero's
    // skill units, battle_config clear_skills_on_warp); the hero's HP / SP
    // when the cast went out ("hpsp" column).
    bool fresh_needed_ = false;
    // "#pre_skill <id> mob" (prep_skill): cast on the row's monster before
    // the row's own skill; "#pick_list <item>": that item from the list or
    // making window the cast opens. 0: none.
    std::vector<std::uint16_t> pre_skill_mob_; // in order (pre_skills_on_mob)
    std::size_t pre_skill_sent_ = 0;           // how many of them went out
    std::uint32_t pick_item_ = 0;
    int hp0_ = 0, sp0_ = 0;
    int hero_hp_ = 0, hero_sp_ = 0; // last seen in observe()
};

} // namespace skill_sweep
} // namespace client
