// skill-sweep: the --skill-sweep driver (skill_sweep.hpp).
#include "sweep/skill_sweep.hpp"

#include "effects/fx_procedural.hpp"
#include "net/online.hpp"
#include "world/second_body.hpp"
#include "world/world.hpp"

#include <algorithm>
#include <cmath>
#include <filesystem>
#include <iostream>
#include <set>
#include <sstream>

namespace client::skill_sweep {

namespace {
// Plan "weapons" entries worn besides the weapon: the shield (State
// Shield) and Requires.Equipment items such as Mado Gear parts.
bool extra_gear(const std::string& type) { return type == "Shield" || type == "Equip"; }
} // namespace

namespace {

// rathena/src/map/status.hpp: OPTION_HIDE 0x2, OPTION_CLOAK 0x4,
// OPTION_CHASEWALK 0x4000. A hidden hero cannot cast the next skill.
constexpr std::uint32_t hidden_options = 0x2 | 0x4 | 0x4000;

int distance(ro::GridPoint a, ro::GridPoint b) {
    return std::max(std::abs(int(a.x) - int(b.x)), std::abs(int(a.y) - int(b.y)));
}

std::string join_counts(const std::map<std::string, int>& counts) {
    std::string out;
    for (const auto& [id, n] : counts) out += (out.empty() ? "" : ",") + id + (n > 1 ? "x" + std::to_string(n) : "");
    return out;
}

template <class Set>
std::string join_set(const Set& set) {
    std::string out;
    for (const auto& v : set) out += (out.empty() ? "" : ",") + std::to_string(v);
    return out;
}

std::string join(const std::vector<std::string>& items, const char* by) {
    std::string out;
    for (const auto& item : items) out += (out.empty() ? "" : by) + item;
    return out;
}

std::string read_file(const std::filesystem::path& path) {
    std::ifstream in(path, std::ios::binary);
    std::stringstream text;
    text << in.rdbuf();
    return text.str();
}

// The columns of raw.tsv (tools/testing/skill_sweep.py reads them by name).
const std::vector<std::string> raw_columns{
    "job_id", "skill_id", "job", "aegis", "name", "target", "level", "note", "lines", "cast_ms",
    "cast_effects", "effects", "popups", "self_status", "target_status", "units", "shot", "target_unit", "chat",
    "cast_on", "crop"};

// "MAP,X,Y" -> map and cell; false when a part is missing.
bool parse_spot(const std::string& value, std::string& map, ro::GridPoint& cell) {
    std::stringstream in(value);
    std::string m, x, y;
    std::getline(in, m, ','), std::getline(in, x, ','), std::getline(in, y, ',');
    if (m.empty() || x.empty() || y.empty()) return false;
    map = m;
    cell = {std::uint32_t(std::stoul(x)), std::uint32_t(std::stoul(y))};
    return true;
}

} // namespace

Config make_config(const std::string& plan, const std::map<std::string, std::string>& args) {
    Config config;
    config.plan = plan;
    for (const auto& [key, value] : args) {
        if (key == "out") config.out = value;
        else if (key == "jobs") config.jobs = parse_jobs(value);
        else if (key == "skills") {
            for (const int id : parse_jobs(value)) config.skills.insert(id); // the same "1,2,3" list
        }
        else if (key == "mob") config.mob = std::uint32_t(std::stoul(value));
        else if (key == "limit") config.limit = std::stoi(value);
        else if (key == "stay") config.quit = value == "0";
        else if (key == "party") config.party = value;
        else if (key == "ally") config.ally = value;
        else if (key == "motion-shots") {
            config.motion_shots.clear();
            std::size_t at = 0;
            while (at < value.size()) {
                const auto comma = value.find(',', at);
                config.motion_shots.push_back(std::stoi(value.substr(at, comma - at)));
                if (comma == std::string::npos) break;
                at = comma + 1;
            }
        }
        else if (key == "mob-at") {
            // DX,DY
            const auto comma = value.find(',');
            if (comma != std::string::npos) {
                config.mob_dx = std::stoi(value.substr(0, comma));
                config.mob_dy = std::stoi(value.substr(comma + 1));
            }
        } else if (key == "spot") {
            parse_spot(value, config.map, config.spot);
        } else if (key == "partner") {
            // the partner client (Partner); not a Driver option
        } else {
            std::cerr << "skill-sweep: unknown option --sweep-" << key << '\n';
        }
    }
    // The ally has to be in the hero's party (PartyOnly skills, rathena
    // skill_castend_id_check BCT_PARTY): a party is made when none is named.
    if (!config.ally.empty() && config.party.empty()) config.party = "SkillSweep";
    return config;
}

std::optional<PartnerConfig> partner_config(const std::map<std::string, std::string>& args) {
    const auto found = args.find("partner");
    if (found == args.end()) return std::nullopt;
    PartnerConfig config;
    if (!parse_spot(found->second, config.map, config.spot)) {
        std::cerr << "skill-sweep: --sweep-partner MAP,X,Y\n";
        return std::nullopt;
    }
    return config;
}

void Partner::step(Frame& frame) {
    auto& online = frame.online;
    if (!online.ready()) return;
    // Any party invitation: yes (the sweep's hero sends one).
    if (online.party_invite) {
        std::cerr << "skill-sweep partner: joining party " << online.party_invite->party_name << '\n';
        online.party_answer(true);
    }
    if (frame.now_ms < next_say_ms_) return;
    if (online.dead()) {
        frame.say("@alive");
        next_say_ms_ = frame.now_ms + 1500;
        return;
    }
    // Hidden by a skill the hero cast (rathena status.hpp OPTION_HIDE 0x2,
    // OPTION_CLOAK 0x4, OPTION_CHASEWALK 0x4000): show again.
    if (online.self_state.option & hidden_options) {
        frame.say("@option 0 0 0");
        next_say_ms_ = frame.now_ms + 1500;
        return;
    }
    if (frame.map_name != config_.map || frame.hero.cell.x != config_.spot.x || frame.hero.cell.y != config_.spot.y) {
        frame.say("@warp " + config_.map + " " + std::to_string(config_.spot.x) + " " + std::to_string(config_.spot.y));
        next_say_ms_ = frame.now_ms + 4000;
    }
}

Driver::Driver(Config config) : config_(std::move(config)) {
    const std::filesystem::path plan_path(reinterpret_cast<const char8_t*>(config_.plan.c_str()));
    int bad = 0;
    plan_ = read_plan(read_file(plan_path), &bad);
    if (plan_.empty()) {
        std::cerr << "skill-sweep: no rows in " << config_.plan << '\n';
        return;
    }
    const std::filesystem::path out(reinterpret_cast<const char8_t*>(config_.out.c_str()));
    std::error_code error;
    std::filesystem::create_directories(out / "shots", error);
    const auto raw_path = out / "raw.tsv";
    const bool fresh = !std::filesystem::exists(raw_path);
    if (!fresh) done_ = read_done(read_file(raw_path));
    raw_.open(raw_path, std::ios::binary | std::ios::app);
    if (fresh) raw_ << tsv_line(raw_columns) << std::flush;
    jobs_ = jobs_in_order(plan_, config_.jobs);
    std::cerr << "skill-sweep: " << plan_.size() << " plan rows (" << bad << " bad), " << jobs_.size() << " jobs, "
              << done_.size() << " already done -> " << config_.out << '\n';
}

void Driver::write_row(const Task& task, const std::string& note, int level) {
    const auto& row = *task.row;
    const std::string full_note = cast_note_.empty() || !note.empty() ? note : cast_note_;
    const std::vector<std::string> values{
        std::to_string(row.job_id), std::to_string(row.skill_id), row.job, row.aegis, row.name,
        row.target, std::to_string(level), full_note, join(seen_.lines, " | "),
        std::to_string(int(seen_.cast_ms)), join_counts(seen_.cast_effects), join_counts(seen_.effects),
        join(seen_.popups, ","), join_set(seen_.self_status), join_set(seen_.target_status),
        join_set(seen_.units), shot_, target_info_, join(seen_.chat, " | "), task.on, crop_};
    raw_ << tsv_line(values) << std::flush;
    if (on_row) on_row(raw_columns, values);
    done_.insert({row.job_id, row.skill_id, task.on});
    std::cerr << "skill-sweep: " << row.job << " " << row.skill_id << " " << row.aegis << " (" << task.on << ") -> "
              << (full_note.empty() ? "cast" : full_note) << " [" << join(seen_.lines, " | ") << "] chat [" << join(seen_.chat, " | ") << "] effects "
              << join_counts(seen_.effects) << '\n';
}

void Driver::next_row(double now_ms, double gap_ms) {
    ++row_at_;
    seen_ = {};
    shot_.clear();
    crop_.clear();
    target_info_.clear();
    gear_note_.clear();
    cast_note_.clear();
    cast_to_ = 0;
    equip_deadline_ = -1;
    ammo_sent_ = false;
    spirit_linked_ = false;
    combo_steps_.clear();
    combo_retried_ = false;
    trap_unit_ = 0;
    phase_ = Phase::skill_prep;
    wait_until_ = now_ms + gap_ms;
}

std::uint32_t Driver::inventory_count(const Online& online, std::uint32_t item) {
    std::uint32_t count = 0;
    for (const auto& [index, it] : online.inventory()) {
        if (it.item_id == item) count += it.amount;
    }
    return count;
}

std::optional<std::uint16_t> Driver::inventory_index(const Online& online, std::uint32_t item, bool unworn) {
    for (const auto& [index, it] : online.inventory()) {
        if (it.item_id == item && (!unworn || !it.wear_state)) return index;
    }
    return std::nullopt;
}

bool Driver::worn(const Online& online, std::uint32_t item) {
    for (const auto& [index, it] : online.inventory()) {
        if (it.item_id == item && it.wear_state) return true;
    }
    return false;
}

std::optional<std::uint32_t> Driver::find_target(Frame& frame, std::uint32_t mob) const {
    // The nearest live monster within 12 cells, ours (mob) first.
    std::optional<std::uint32_t> best;
    int best_score = 1 << 30;
    for (const auto& [id, actor] : frame.online.actors()) {
        if (actor.info.kind != 5 || actor.motion.dead() || actor.remove_in_ms >= 0 || actor.dying) continue; // 5: monster
        const int d = distance(actor.motion.cell, frame.hero.cell);
        if (d > 12) continue;
        const int score = d + (actor.info.look.job == mob ? 0 : 100);
        if (score < best_score) best_score = score, best = id;
    }
    return best;
}

void Driver::begin_job(Frame& frame, int job) {
    job_ = job;
    rows_.clear();
    for (auto& task : tasks_for_job(plan_, job)) {
        if (!config_.skills.empty() && !config_.skills.contains(task.row->skill_id)) continue;
        if (!is_done(done_, task.row->job_id, task.row->skill_id, task.on)) rows_.push_back(std::move(task));
    }
    row_at_ = 0;
    state_on_.clear();
    state_off_.clear();
    if (rows_.empty()) return;
    std::cerr << "skill-sweep: job " << job << " (" << rows_.front().row->job << "), " << rows_.size() << " casts\n";
    queue("@option 0 0 0");
    // The catalysts, arrows and weapons handed out for each skill pile up
    // until the hero is over 90% weight and rathena refuses every skill
    // ("您的重量超過90%"). @itemreset drops what is not worn
    // (ACMD_FUNC(itemreset)); prep_skill gives each skill's items again.
    queue("@itemreset", 800);
    queue("@jobchange " + std::to_string(job), 1200);
    queue("@blvl 999");
    queue("@jlvl 999");
    // pc_allskillup (rathena pc.cpp) skips IsQuest skills while
    // quest_skill_learn is off (conf/battle/player.conf); ACMD_FUNC(questskill)
    // grants one at level 1. Before @allskill, so skills that need a quest
    // skill (AM_REST needs AM_BIOETHICS, db/re/skill_tree.yml) are in the tree.
    // Every IsQuest skill the plan lists for the job, cast this time or not
    // (AM_CALLHOMUN needs AM_BIOETHICS learned, which may be done already).
    std::set<int> quest;
    for (const auto& row : plan_) {
        if (row.job_id == job && row.flags.find("IsQuest") != std::string::npos) quest.insert(row.skill_id);
    }
    for (const int id : quest) queue("@questskill " + std::to_string(id), 300);
    queue("@allskill", 800);
    queue("@allstats");
    // Zeny-cost skills (skill_db Requires ZenyCost: MC_MAMMONITE, GS_GLITTERING, ...).
    if (frame.online.sheet().get(ro::protocol::sp_zeny) < 100000000) queue("@zeny 1000000000");
    queue("@heal");
    if (frame.map_name != config_.map || distance(frame.hero.cell, config_.spot) > 3) {
        queue("@warp " + config_.map + " " + std::to_string(config_.spot.x) + " " + std::to_string(config_.spot.y), 2500);
    }
    phase_ = Phase::job_wait;
}

void Driver::prep_skill(Frame& frame, const PlanRow& row) {
    auto& online = frame.online;
    // rathena drops skill requests while a skill menu waits for an answer
    // (clif_parse_UseSkillToId: menuskill_id); cancel it.
    if (frame.close_menu && frame.close_menu()) std::cerr << "skill-sweep: cancelled a skill menu\n";
    // A combo row (skill_sweep_combo.hpp) leaves the hero attacking the dummy.
    online.stop_attack();
    // A State group starts: take the last one off, put this one on (the
    // rows come grouped by State, rows_for_job).
    const bool state_was_on = row.state == state_on_;
    if (!state_was_on) {
        if (!state_off_.empty()) queue(state_off_, 800);
        const auto setup = state_setup(row.state);
        if (!setup.on.empty()) queue(setup.on, 800);
        state_on_ = row.state;
        state_off_ = setup.off;
    }
    // SU_HIDE's status has no end (skill_db Duration1 -1) and refuses every
    // other skill (status.cpp status_check_skilluse SC_SUHIDE); @option does
    // not end it. It ends on death (status.yml Suhide), so die and get up in
    // place instead of warping away. EFST_SUHIDE 933: StatusConst.js.
    constexpr std::uint32_t efst_suhide = 933;
    const bool hidden_status = online.statuses.contains(efst_suhide);
    if (hidden_status) queue("@die", 800);
    if (online.dead() || hidden_status) queue("@alive", 1200);
    // NC_SELFDESTRUCTION takes the Mado Gear away (OPTION_MADOGEAR
    // 0x00400000, rathena status.hpp): mount again for the next NC skill.
    // Not when the group starts on this row: its @mount is queued but has
    // not run yet, and a second @mount would take the gear off again.
    if (row.state == "Mado" && state_was_on && !(online.self_state.option & 0x00400000u)) {
        queue(state_setup("Mado").on, 800);
    }
    if (online.self_state.option & hidden_options) {
        queue("@option 0 0 0", 600);
        if (const auto setup = state_setup(row.state); !setup.on.empty()) queue(setup.on, 800);
    }
    if (frame.map_name != config_.map || distance(frame.hero.cell, config_.spot) > 8) {
        queue("@warp " + config_.map + " " + std::to_string(config_.spot.x) + " " + std::to_string(config_.spot.y), 2500);
    }
    queue("@heal");
    // Fourth jobs (rathena JOB_DRAGON_KNIGHT 4252 and up) spend AP too
    // (useskill_fail_cause USESKILL_FAIL_AP_INSUFFICIENT, 100).
    if (job_ >= 4252) queue("@healap");
    // PF_HPCONVERSION fails without a message while SP is full (rathena
    // skill.cpp skill_castend_nodamage_id): spend some SP (ACMD_FUNC(heal)
    // takes negative amounts).
    if (row.aegis == "PF_HPCONVERSION") queue("@heal 0 -100");
    queue("@resetcooltime");
    for (const auto& [item, amount] : row.items) {
        // Amount 0 in skill_db: the item must be there but is not used up.
        const auto need = std::uint32_t(std::max(amount, 1));
        if (item && inventory_count(online, item) < need) queue("@item " + std::to_string(item) + " " + std::to_string(need * 10));
    }
    // A making list opens only with something to make (list_materials).
    for (const auto& [item, amount] : list_materials(row.skill_id)) {
        if (inventory_count(online, item) < std::uint32_t(amount)) {
            queue("@item " + std::to_string(item) + " " + std::to_string(amount));
        }
    }
    if (!row.ammo.empty() && row.ammo.front().second && inventory_count(online, row.ammo.front().second) < 50) {
        queue("@item " + std::to_string(row.ammo.front().second) + " 300");
    }
    if (!row.weapons.empty()) {
        const bool any_worn = std::any_of(row.weapons.begin(), row.weapons.end(),
                                          [&](const auto& w) { return !extra_gear(w.first) && worn(online, w.second); });
        const auto& first = row.weapons.front();
        if (!any_worn && !extra_gear(first.first) && first.second && !inventory_count(online, first.second)) {
            queue("@item " + std::to_string(first.second) + " 1");
        }
        for (const auto& [type, item] : row.weapons) {
            if (extra_gear(type) && item && !inventory_count(online, item)) queue("@item " + std::to_string(item) + " 1");
        }
    }
    // Soul Reaper's skills and SOA_EXORCISM_OF_MALICIOUS_SOUL take souls,
    // not spirit spheres (skill.cpp skill_check_condition_castbegin:
    // sd.soulball < require.spiritball -> USESKILL_FAIL_SPIRITS).
    const bool souls = row.aegis.starts_with("SP_") || row.aegis == "SOA_EXORCISM_OF_MALICIOUS_SOUL";
    if (row.spheres > 0) queue((souls ? "@soulball " : "@spiritball ") + std::to_string(row.spheres));
    // Requires.Status: cast the skill that gives it on the hero first.
    // Not while the status is on: stances toggle off when cast again.
    if (row.pre_skill > 0 && row.flags.find("IsSpirit") == std::string::npos &&
        online.skills().contains(std::uint16_t(row.pre_skill)) &&
        !(row.pre_status > 0 && online.statuses.contains(std::uint32_t(row.pre_status)))) {
        queue("#skill " + std::to_string(row.pre_skill), 1500);
    }
    phase_ = Phase::skill_equip;
}

void Driver::equip_needs(Frame& frame, const PlanRow& row) {
    auto& online = frame.online;
    // The @item lines of prep_skill may not have come back yet, and a wear
    // request takes a round trip: stay here until the skill_db Weapon /
    // Ammo needs are worn, so a skill is never cast with the wrong weapon
    // (USESKILL_FAIL_THIS_WEAPON). After 5 s go on and mark the row.
    if (equip_deadline_ < 0) equip_deadline_ = frame.now_ms + 5000;
    bool equipped = false;
    std::vector<std::string> missing;
    if (!row.weapons.empty()) {
        const bool any_worn = std::any_of(row.weapons.begin(), row.weapons.end(),
                                          [&](const auto& w) { return !extra_gear(w.first) && worn(online, w.second); });
        const auto& first = row.weapons.front();
        if (!any_worn && !extra_gear(first.first) && first.second) {
            if (const auto index = inventory_index(online, first.second, true)) online.equip(*index), equipped = true;
            missing.push_back(first.first + ":" + std::to_string(first.second));
        }
        for (const auto& [type, item] : row.weapons) {
            if (!extra_gear(type) || !item || worn(online, item)) continue;
            if (const auto index = inventory_index(online, item, true)) online.equip(*index), equipped = true;
            missing.push_back(type + ":" + std::to_string(item));
        }
    }
    if (!row.ammo.empty() && row.ammo.front().second) {
        const auto ammo = row.ammo.front().second;
        // Wear the ammo again once the weapon is on, even when the client
        // already shows it worn: after @jobchange rathena had the arrows off
        // (skill answered "equip arrows first", ZC_ACTION_FAILURE 0x013b)
        // while the inventory still had them worn. rathena refuses arrows
        // without a bow (pc_isequip, ammo_check_weapon), so only after the
        // weapon is worn.
        const bool weapon_ok = missing.empty();
        if (weapon_ok && !ammo_sent_) {
            if (const auto index = inventory_index(online, ammo, false)) {
                online.equip(*index);
                equipped = true;
                ammo_sent_ = true;
                wait_until_ = frame.now_ms + 700;
                return;
            }
        }
        if (!worn(online, ammo) || !ammo_sent_) missing.push_back(row.ammo.front().first + ":" + std::to_string(ammo));
    }
    if (!missing.empty() && frame.now_ms < equip_deadline_) {
        wait_until_ = frame.now_ms + (equipped ? 700 : 250);
        return; // look again next time
    }
    gear_note_.clear();
    if (!missing.empty()) {
        gear_note_ = "gear:" + join(missing, ",");
        std::cerr << "skill-sweep: required gear not worn after 5 s: " << join(missing, ",") << '\n';
    }
    equip_deadline_ = -1;
    wait_until_ = frame.now_ms + 300;
    phase_ = Phase::skill_target;
}

std::uint32_t Driver::ally_id(const Online& online) const {
    if (config_.ally.empty()) return 0;
    for (const auto& [aid, member] : online.party.members) {
        if (member.info.name == config_.ally) return aid;
    }
    return 0;
}

void Driver::cast(Frame& frame, const Task& task) {
    const auto& row = *task.row;
    auto& online = frame.online;
    const auto self = online.self();
    status_before_.clear();
    for (const auto& [id, status] : online.statuses) status_before_[id] = status.ends_ms;
    // enemy: the monster (a Self combo flagged NoTargetSelf too: rathena
    // clif_parse_UseSkillToId sends it to the caster, unit_skilluse_id2
    // then takes the attacked target); ally: the partner (skill_target
    // picked it, or the hero when there is none); self: the hero; ground
    // and trap: a cell.
    // A TargetType Trap skill goes on the trap the combo steps placed
    // (skill_sweep_combo.hpp); other trap rows place a trap on a cell.
    const bool on_trap = task.on == "trap" && trap_unit_;
    const bool on_cell = !on_trap && (task.on == "ground" || task.on == "trap");
    cast_to_ = on_trap ? trap_unit_ : on_cell ? 0 : task.on == "enemy" ? target_ : task.on == "ally" && ally_ ? ally_ : self;
    target_status_before_.clear();
    if (const auto on = cast_to_ && cast_to_ != self ? cast_to_ : target_) {
        if (const auto found = online.unit_statuses.find(on); found != online.unit_statuses.end()) {
            target_status_before_ = found->second;
        }
    }
    units_before_.clear();
    for (const auto& [id, unit] : online.skill_units) units_before_.insert(id);
    seen_ = {};
    last_line_ = online.status();
    shot_at_ = -1;
    shot_taken_ = false;
    motion_next_ = 0;
    shot_.clear();
    cast_at_ = frame.now_ms;
    last_observe_ = frame.now_ms;
    const auto level = online.skills().at(row.skill_id).level;
    if (on_cell) {
        // Ground skills on the monster's cell; traps two cells from the hero.
        ro::GridPoint cell{frame.hero.cell.x + 2, frame.hero.cell.y};
        if (task.on == "ground" && target_cell_) cell = *target_cell_;
        online.use_skill_ground(row.skill_id, cell);
    } else {
        online.use_skill(row.skill_id, cast_to_, frame.hero, frame.world);
    }
    combo_resend_ms_ = 0;
    std::cerr << "skill-sweep: cast " << row.skill_id << " " << row.aegis << " level " << level << " ("
              << row.target << ", on " << task.on << (cast_note_.empty() ? "" : " " + cast_note_) << ")\n";
    phase_ = Phase::skill_after;
}

void Driver::run_combo(Frame& frame) {
    auto& online = frame.online;
    const double now = frame.now_ms;
    if (combo_at_ >= combo_steps_.size()) {
        phase_ = Phase::skill_cast;
        return;
    }
    const auto& step = combo_steps_[combo_at_];
    using Kind = ComboStep::Kind;
    const auto self = online.self();
    const auto next = [&](double wait_ms) {
        ++combo_at_;
        combo_sent_ = false;
        combo_resends_ = 0;
        wait_until_ = std::max(now, wait_ms);
    };
    if (!combo_sent_) {
        combo_sent_ = true;
        combo_since_ = now;
        const bool on = online.statuses.contains(std::uint16_t(step.status));
        switch (step.kind) {
        case Kind::say:
            queue(step.text, 400);
            next(now);
            return;
        case Kind::stance_on:
        case Kind::stance_off:
            if (on == (step.kind == Kind::stance_on)) {
                next(now);
                return;
            }
            std::cerr << "skill-sweep: combo stance " << step.skill << (on ? " off" : " on") << '\n';
            online.use_skill(step.skill, self, frame.hero, frame.world);
            return;
        case Kind::attack:
            std::cerr << "skill-sweep: combo attack until " << (step.skill ? "kick " + std::to_string(step.skill) : "ZC_COMBODELAY") << '\n';
            online.attack(target_, frame.hero);
            return;
        case Kind::combo:
        case Kind::status:
            std::cerr << "skill-sweep: combo step " << step.skill << '\n';
            online.use_skill(step.skill, target_ ? target_ : self, frame.hero, frame.world);
            return;
        case Kind::trap: {
            combo_units_before_.clear();
            for (const auto& [id, unit] : online.skill_units) combo_units_before_.insert(id);
            const ro::GridPoint cell{frame.hero.cell.x + 2, frame.hero.cell.y};
            std::cerr << "skill-sweep: combo trap " << step.skill << '\n';
            online.use_skill_ground(step.skill, cell);
            return;
        }
        }
        return;
    }
    const auto& window = online.hero_combo;
    switch (step.kind) {
    case Kind::stance_on:
    case Kind::stance_off:
        if (online.statuses.contains(std::uint16_t(step.status)) == (step.kind == Kind::stance_on)) {
            next(now + 300);
            return;
        }
        // A stance cast right after the last one was dropped without a word
        // (the canact delay of the last cast: USESKILL_FAIL_SKILLINTERVAL is
        // not shown unless showdelay is on, rathena clif.cpp clif_skill_fail):
        // send it again every second.
        if (now - combo_since_ >= 1000 * combo_resends_ + 1000) {
            ++combo_resends_;
            online.use_skill(step.skill, self, frame.hero, frame.world);
        }
        break;
    case Kind::attack:
    case Kind::combo:
        // The window this step opened: ZC_COMBODELAY, or the wanted kick.
        if (window.opened_since(combo_since_) && window.kick == (step.kind == Kind::attack ? step.skill : 0)) {
            std::cerr << "skill-sweep: combo window " << int(window.delay_ms) << " ms\n";
            next(window.usable_from() + combo_cast_margin_ms);
            return;
        }
        break;
    case Kind::status:
        if (online.statuses.contains(std::uint16_t(step.status))) {
            next(now + step.wait_ms);
            return;
        }
        break;
    case Kind::trap:
        for (const auto& [id, unit] : online.skill_units) {
            if (unit.creator == self && !combo_units_before_.contains(id)) {
                trap_unit_ = id;
                std::cerr << "skill-sweep: combo trap unit " << id << '\n';
                next(now + 300);
                return;
            }
        }
        break;
    case Kind::say:
        break;
    }
    if (now - combo_since_ > combo_step_timeout_ms(step)) {
        // Cast anyway: the server's answer still says why.
        cast_note_ = "combo:timeout-" + std::to_string(step.skill);
        std::cerr << "skill-sweep: combo step " << int(step.kind) << " " << step.skill << " timed out\n";
        combo_at_ = combo_steps_.size();
        phase_ = Phase::skill_cast;
    }
}

void Driver::observe(Frame& frame) {
    if (phase_ != Phase::skill_after) return;
    auto& online = frame.online;
    const auto self = online.self();
    const double now = frame.now_ms;
    const double since = now - last_observe_;
    last_observe_ = now;
    if (const auto cast = online.casts.find(self); cast != online.casts.end()) {
        seen_.casting = seen_.cast_seen = true;
        seen_.cast_ms = cast->second.total_ms;
    } else if (seen_.casting) {
        seen_.casting = false;
        seen_.cast_end_ms = now;
    }
    for (const auto& event : online.effect_events) {
        // The hero's and the target's effects, new ground units' and cell
        // effects near the hero (not those of the other players around).
        const bool ours = event.unit == self || (target_ && event.unit == target_) ||
                          (cast_to_ && event.unit == cast_to_) || event.other == self ||
                          (event.skill_unit && !units_before_.contains(event.skill_unit)) ||
                          (event.unit == 0 && event.skill_unit == 0 && distance(event.cell, frame.hero.cell) <= 15);
        if (!ours) continue;
        if (seen_.casting) {
            ++seen_.cast_effects[event.id];
        } else {
            ++seen_.effects[event.id];
            if (seen_.first_event_ms < 0) seen_.first_event_ms = now;
        }
    }
    for (const auto& popup : online.popups) {
        if (popup.age_ms > since + 1) continue; // only the ones that appeared since the last frame
        if (popup.target != self && popup.target != target_ && popup.target != cast_to_) continue;
        seen_.popups.push_back((popup.target == self ? "self:" : popup.target == target_ ? "target:" : "ally:") + popup.text);
        if (seen_.first_event_ms < 0 && !seen_.casting) seen_.first_event_ms = now;
    }
    for (const auto& [id, status] : online.statuses) {
        const auto before = status_before_.find(id);
        if (before == status_before_.end() || before->second != status.ends_ms) {
            // Status looks drawn in code (fx_proc::status_effects, started by
            // ClientApp::take_procedural_statuses, not by an effect event):
            // count them as played.
            if (seen_.self_status.insert(id).second) {
                for (const int fx : fx_proc::status_effects(id)) ++seen_.effects[std::to_string(fx)];
                // ...and the copies a status leaves behind the body (second_body.hpp).
                if (const int fx = second_body::ghost_effect(id)) ++seen_.effects[std::to_string(fx)];
            }
        }
    }
    if (const auto on = cast_to_ && cast_to_ != self ? cast_to_ : target_) {
        if (const auto found = online.unit_statuses.find(on); found != online.unit_statuses.end()) {
            for (const auto id : found->second) {
                if (!target_status_before_.contains(id) && seen_.target_status.insert(id).second) {
                    for (const int fx : fx_proc::status_effects(id)) ++seen_.effects[std::to_string(fx)];
                    if (const int fx = second_body::ghost_effect(id)) ++seen_.effects[std::to_string(fx)];
                }
            }
        }
    }
    // Stun and sleep come as opt1 (ZC_STATE_CHANGE body state 3 / 4, rathena
    // status.yml Opt1), not as EFST: the client draws status-stun /
    // status-sleep over the head (render_overlays.cpp). Count that as played.
    if (const auto on = cast_to_ && cast_to_ != self ? cast_to_ : target_) {
        if (const auto it = online.actors().find(on); it != online.actors().end()) {
            const auto body = it->second.info.body_state;
            if (body == 3) ++seen_.effects["status-stun"];
            else if (body == 4) ++seen_.effects["status-sleep"];
        }
    }
    for (const auto& [id, unit] : online.skill_units) {
        if (!units_before_.contains(id)) seen_.units.insert(unit.type);
    }
    if (online.status() != last_line_) {
        last_line_ = online.status();
        seen_.lines.push_back(last_line_);
    }
    if (frame.chat) {
        for (const auto& [text, error] : *frame.chat) seen_.chat.push_back((error ? "!" : "") + text);
    }
}

bool Driver::step(Frame& frame, const Shoot& shoot) {
    auto& online = frame.online;
    const double now = frame.now_ms;
    if (!pending_.empty()) {
        if (now >= next_say_ms_ && online.ready()) {
            const auto& line = pending_.front().say;
            if (line.starts_with("#skill ")) {
                // A skill cast on the hero (a skill's Requires.Status).
                const auto id = std::uint16_t(std::stoi(line.substr(7)));
                std::cerr << "skill-sweep: pre-cast " << id << '\n';
                online.use_skill(id, online.self(), frame.hero, frame.world);
            } else {
                std::cerr << "skill-sweep: say " << line << '\n';
                frame.say(line);
            }
            next_say_ms_ = now + pending_.front().gap_ms;
            pending_.pop_front();
            if (pending_.empty()) wait_until_ = std::max(wait_until_, next_say_ms_);
        }
        return true;
    }
    if (now < wait_until_) return true;
    switch (phase_) {
    case Phase::start:
        if (!online.ready() || !raw_.is_open()) return true;
        // A test spot that cannot be stood on makes every @warp land on a
        // random cell ("Invalid coordinates, using random target cell",
        // rathena ACMD_FUNC(mapmove)): the hero jumped across the map and
        // the next skill warped again. Stop instead.
        if (frame.map_name == config_.map && frame.world.map &&
            !frame.world.map->altitude.tile({config_.spot.x, config_.spot.y}).walkable()) {
            std::cerr << "skill-sweep: the test spot " << config_.map << " " << config_.spot.x << ","
                      << config_.spot.y << " cannot be stood on; pick a walkable cell (--sweep-spot)\n";
            return false;
        }
        if (!config_.party.empty() && !online.party.joined()) queue("@party " + config_.party, 1500);
        phase_ = config_.ally.empty() ? Phase::job : Phase::ally_wait;
        phase_since_ = now;
        return true;
    case Phase::ally_wait:
        // Invite the partner (a client run with --sweep-partner takes it)
        // every 3 s until it shows in the party list; go on without it
        // after 30 s (ally casts then go on the hero).
        if (ally_id(online)) {
            std::cerr << "skill-sweep: ally " << config_.ally << " is in the party\n";
            phase_ = Phase::job;
        } else if (now - phase_since_ > 30000) {
            std::cerr << "skill-sweep: ally " << config_.ally << " did not join; ally casts go on the hero\n";
            phase_ = Phase::job;
        } else if (online.party.joined() && now >= ally_invite_ms_) {
            online.party_invite_player(config_.ally);
            ally_invite_ms_ = now + 3000;
        }
        return true;
    case Phase::job:
        rows_.clear();
        while (job_at_ < jobs_.size()) {
            begin_job(frame, jobs_[job_at_++]);
            if (!rows_.empty()) break;
        }
        if (rows_.empty()) phase_ = Phase::finish;
        phase_since_ = now;
        return true;
    case Phase::job_wait: {
        // The job and its skills arrived (ZC_PAR_CHANGE SP_JOB, ZC_SKILLINFO_LIST).
        const bool job_ok = online.sheet().job == job_;
        const bool skills_ok = std::any_of(rows_.begin(), rows_.end(), [&](const Task& task) {
            return !task.row->passive && online.skills().contains(task.row->skill_id);
        });
        if ((job_ok && skills_ok) || now - phase_since_ > 10000) {
            if (!job_ok) {
                std::cerr << "skill-sweep: job " << job_ << " did not take (still " << online.sheet().job << ")\n";
                for (const auto& task : rows_) {
                    seen_ = {};
                    shot_.clear();
                    crop_.clear();
                    write_row(task, task.row->passive ? "passive" : "skip:jobchange");
                }
                row_at_ = rows_.size();
            }
            phase_ = Phase::skill_prep;
        }
        return true;
    }
    case Phase::skill_prep: {
        if (config_.limit > 0 && tested_ >= config_.limit) {
            phase_ = Phase::finish;
            return true;
        }
        if (row_at_ >= rows_.size()) {
            if (!state_off_.empty()) queue(state_off_, 800);
            state_on_.clear();
            state_off_.clear();
            phase_ = Phase::job;
            return true;
        }
        const auto& task = rows_[row_at_];
        const auto& row = *task.row;
        if (row.passive) {
            write_row(task, "passive");
            next_row(now);
            return true;
        }
        const auto learned = online.skills().find(row.skill_id);
        const bool have = learned != online.skills().end() && learned->second.level > 0;
        // IsSpirit skills show up only while the soul link is on (rathena
        // pc.cpp pc_calc_skilltree, SC_SPIRIT). The SL_* skills are
        // NoTargetSelf (unit.cpp unit_skilluse_id2), so the ally casts the
        // link on the hero: a char command runs ACMD_FUNC(useskill) as the
        // ally (atcommand.cpp is_atcommand, "#cmd \"name\" params").
        if (!have && row.flags.find("IsSpirit") != std::string::npos && row.pre_skill > 0 && !spirit_linked_ &&
            !config_.ally.empty()) {
            spirit_linked_ = true;
            const std::string ally = "\"" + config_.ally + "\"";
            queue("#heal " + ally, 600);
            queue("#useskill " + ally + " " + std::to_string(row.pre_skill) + " 5 " +
                      online.ticket().character.name, 3500);
            return true;
        }
        if (!have) {
            write_row(task, "skip:not-learned");
            next_row(now);
            return true;
        }
        retries_ = 0;
        if (row_at_ != rewarped_row_) rewarped_ = false, rewarped_row_ = row_at_;
        prep_skill(frame, row);
        return true;
    }
    case Phase::skill_equip:
        equip_needs(frame, *rows_[row_at_].row);
        return true;
    case Phase::skill_target: {
        const auto& task = rows_[row_at_];
        const auto& row = *task.row;
        target_ = 0;
        ally_ = 0;
        cast_note_.clear();
        target_cell_.reset();
        target_info_.clear();
        // The row's monster: --sweep-mob, or one that takes statuses (target_mob).
        const auto mob = target_mob(row.skill_id, config_.mob);
        if (const auto found = find_target(frame, mob)) {
            target_ = *found;
            const auto& actor = online.actors().at(target_);
            target_cell_ = actor.motion.cell;
            target_info_ = std::to_string(actor.info.look.job) + " " + actor.info.name + " (" +
                           std::to_string(actor.motion.cell.x) + "," + std::to_string(actor.motion.cell.y) + ")";
        }
        // Combo steps that hit the dummy need it too (SJ_SOLARBURST is a
        // Self skill after SJ_PROMINENCEKICK on the dummy).
        if (combo_steps_.empty()) combo_steps_ = combo_chain(row.skill_id);
        const bool chain_hits = std::any_of(combo_steps_.begin(), combo_steps_.end(), [](const ComboStep& step) {
            return step.kind == ComboStep::Kind::attack || step.kind == ComboStep::Kind::combo ||
                   step.kind == ComboStep::Kind::status;
        });
        const bool needs_target = task.on == "enemy" || task.on == "ground" || chain_hits;
        // Our own monster (--sweep-mob) first: a field monster dies at the
        // first hit and walks away.
        const bool ours = target_ && online.actors().at(target_).info.look.job == mob;
        const auto summon = [&] {
            // From --sweep-mob-at cells off the spot, so the monster does not
            // stand on the hero; the hero then goes back to the spot.
            const bool away = config_.mob_dx || config_.mob_dy;
            const auto spot = [&](int dx, int dy) {
                return "@warp " + config_.map + " " + std::to_string(int(config_.spot.x) + dx) + " " +
                       std::to_string(int(config_.spot.y) + dy);
            };
            if (away) queue(spot(config_.mob_dx, config_.mob_dy), 2500);
            queue("@monster " + std::to_string(mob) + " 1", away ? 1200 : 2500);
            if (away) queue(spot(0, 0), 2500);
        };
        if (needs_target && !ours && retries_ < 3) {
            ++retries_;
            summon();
            return true;
        }
        if (needs_target && !target_) {
            if (retries_++ < 3) {
                summon();
                return true;
            }
            write_row(task, "skip:no-target");
            next_row(now);
            return true;
        }
        if (task.on == "ally") {
            // The partner, once it is in sight; else the hero, unless the
            // skill cannot go on the caster (NoTargetSelf, rathena
            // unit_skilluse_id2).
            const auto aid = ally_id(online);
            const bool in_sight = aid && online.actors().contains(aid) && !online.actors().at(aid).motion.dead() &&
                                  distance(online.actors().at(aid).motion.cell, frame.hero.cell) <= 9;
            if (aid && !in_sight && retries_ < 10) {
                ++retries_;
                wait_until_ = now + 1000; // the partner warps back by itself
                return true;
            }
            if (in_sight) {
                ally_ = aid;
                const auto& actor = online.actors().at(aid);
                target_info_ = "ally " + actor.info.name + " (" + std::to_string(actor.motion.cell.x) + "," +
                               std::to_string(actor.motion.cell.y) + ")";
            } else if (row.flags.find("NoTargetSelf") != std::string::npos) {
                write_row(task, "skip:no-ally");
                next_row(now);
                return true;
            } else {
                cast_note_ = "ally:self";
            }
        }
        combo_at_ = 0;
        combo_sent_ = false;
        trap_unit_ = 0;
        phase_ = combo_steps_.empty() ? Phase::skill_cast : Phase::skill_combo;
        return true;
    }
    case Phase::skill_combo:
        run_combo(frame);
        return true;
    case Phase::skill_cast:
        cast(frame, rows_[row_at_]);
        return true;
    case Phase::skill_after: {
        const auto& task = rows_[row_at_];
        const auto& row = *task.row;
        // A combo or trap cast with no answer yet: send it again every 200 ms
        // for 1.5 s. rathena drops a skill inside the canact delay without a
        // word (clif.cpp clif_parse_skill_toid -> USESKILL_FAIL_SKILLINTERVAL,
        // hidden by clif_skill_fail unless showdelay), and a normal attack
        // sets that delay too (unit.cpp unit_attack_timer_sub: canact_tick);
        // a Taekwon kick window does not say how long the attack's delay is.
        if (!combo_steps_.empty() && seen_.lines.empty() && seen_.effects.empty() && !seen_.cast_seen &&
            now - cast_at_ < 1500 && now >= combo_resend_ms_) {
            if (combo_resend_ms_ > 0) {
                std::cerr << "skill-sweep: combo cast again\n";
                online.use_skill(row.skill_id, cast_to_, frame.hero, frame.world);
            }
            combo_resend_ms_ = now + 200;
        }
        const bool failed = std::any_of(seen_.lines.begin(), seen_.lines.end(),
                                        [](const std::string& line) { return line.find("failed") != std::string::npos; });
        const double cast_end = seen_.cast_seen ? seen_.cast_end_ms : cast_at_;
        if (shot_at_ < 0) {
            if (failed) shot_at_ = now;
            else if (seen_.first_event_ms >= 0) shot_at_ = seen_.first_event_ms + 350;
            else if (!seen_.casting && cast_end >= 0 && now > cast_end + 900) shot_at_ = now;
        }
        if (!shot_taken_ && shot_at_ >= 0 && now >= shot_at_) {
            // A both skill's two casts: _enemy / _ally after the name.
            const std::string variant = row.cast_on == "both" ? "_" + task.on : "";
            const auto name = std::to_string(row.job_id) + "_" + std::to_string(row.skill_id) + "_" + row.aegis + variant;
            const std::filesystem::path out(reinterpret_cast<const char8_t*>(config_.out.c_str()));
            // The second picture: full size, centred on the unit the skill went on
            // (the monster for enemy and ground casts), to see where the
            // effects sit on it.
            std::optional<std::array<float, 2>> focus;
            const auto on = cast_to_ ? cast_to_ : target_;
            if (on && on != online.self() && frame.screen_of) focus = frame.screen_of(on);
            if (shoot(reinterpret_cast<const char*>((out / "shots" / (name + ".png")).u8string().c_str()), focus)) {
                shot_ = "shots/" + name + ".png";
                if (focus) crop_ = "shots/" + name + "_on.png";
            }
            shot_taken_ = true;
        }
        // skill-motion: the extra shots after the first effect or number.
        if (motion_next_ < config_.motion_shots.size() && seen_.first_event_ms >= 0 &&
            now >= seen_.first_event_ms + config_.motion_shots[motion_next_]) {
            const std::string variant = row.cast_on == "both" ? "_" + task.on : "";
            const auto name = std::to_string(row.job_id) + "_" + std::to_string(row.skill_id) + "_" + row.aegis +
                              variant + "_m" + std::to_string(config_.motion_shots[motion_next_]);
            const std::filesystem::path out(reinterpret_cast<const char8_t*>(config_.out.c_str()));
            std::optional<std::array<float, 2>> focus;
            if (frame.screen_of) focus = frame.screen_of(online.self());
            (void)shoot(reinterpret_cast<const char*>((out / "shots" / (name + ".png")).u8string().c_str()), focus);
            ++motion_next_;
        }
        const bool motion_done = motion_next_ >= config_.motion_shots.size() || seen_.first_event_ms < 0;
        const double settle = std::max(cast_end >= 0 ? cast_end + 1800 : 0.0,
                                        seen_.first_event_ms >= 0 ? seen_.first_event_ms + 1500 : 0.0);
        const bool finished = shot_taken_ && motion_done && !seen_.casting &&
                              ((failed && now > shot_at_ + 300) || (cast_end >= 0 && now >= settle));
        if (finished || now - cast_at_ > 20000) {
            // Nothing at all came back: cast once more where the hero stands.
            // No @warp: skill menus that make rathena drop skill requests
            // (clif_parse_UseSkillToId: menuskill_id) are cancelled before
            // each skill (Frame::close_menu), and a warp per silent skill made
            // the hero jump around the map.
            const bool silent = seen_.lines.empty() && seen_.effects.empty() && seen_.popups.empty() &&
                                !seen_.cast_seen && seen_.self_status.empty() && seen_.units.empty() &&
                                seen_.chat.empty();
            if (silent && !rewarped_) {
                rewarped_ = true;
                std::cerr << "skill-sweep: no answer, casting again\n";
                seen_ = {};
                shot_.clear();
                crop_.clear();
                phase_ = Phase::skill_prep;
                return true;
            }
            // A combo cast with nothing to show (the window closed, a kick
            // that was not the one made ready): run the steps once more.
            // (Popups do not count: the hero's normal attacks on the dummy go on.)
            if (!combo_steps_.empty() && !combo_retried_ && seen_.effects.empty()) {
                combo_retried_ = true;
                std::cerr << "skill-sweep: combo cast showed nothing, running the steps again\n";
                seen_ = {};
                shot_.clear();
                crop_.clear();
                phase_ = Phase::skill_prep;
                return true;
            }
            if (seen_.casting) seen_.lines.push_back("(still casting after 20 s)");
            // A run of silent skills means something on the server drops
            // every skill request (an open skill menu, the vending setup,
            // over 90% weight): say so loudly, the results after it are void.
            silent_run_ = silent ? silent_run_ + 1 : 0;
            if (silent_run_ == 5) {
                std::cerr << "skill-sweep: WARNING 5 skills in a row got no answer at all; something may block "
                             "skill requests (skill menu, vending setup, weight)\n";
            }
            write_row(task, gear_note_, online.skills().at(row.skill_id).level);
            ++tested_;
            // After-cast delay (skill_db AfterCastActDelay), at most 3 s:
            // DEX and the GM's gear shorten it, the next @heal waits anyway.
            next_row(now, std::min(row.delay_ms, 3000) + 200);
        }
        return true;
    }
    case Phase::finish:
        if (!state_off_.empty()) queue(state_off_, 800);
        state_off_.clear();
        queue("@killmonster", 1500);
        phase_ = Phase::done;
        return true;
    case Phase::done:
        if (!said_done_) std::cerr << "skill-sweep: done, " << tested_ << " skills cast\n";
        said_done_ = true;
        return !config_.quit;
    }
    return true;
}

} // namespace client::skill_sweep
