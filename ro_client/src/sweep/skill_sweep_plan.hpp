// skill-sweep: the plan (tools/testing/skill_sweep_list.py's TSV) and the result
// file that --skill-sweep reads to resume. No SDL / OpenGL here, so the unit
// test (tests/skill_sweep_test.cpp) can link it alone.
#pragma once

#include <cstdint>
#include <map>
#include <set>
#include <string>
#include <tuple>
#include <utility>
#include <vector>

namespace client::skill_sweep {

// One skill-tree slot (one TSV row of tools/testing/skill_sweep_list.py).
struct PlanRow {
    int job_id = 0;
    std::string job;
    std::uint16_t skill_id = 0;
    std::string aegis, name;
    int max_level = 1;
    bool passive = false;
    std::string target; // rathena TargetType (Attack, Ground, Self, Support, Trap) or Passive
    // Who the sweep casts it on (tools/testing/skill_sweep_list.py cast_on): enemy,
    // self, ally, both (an enemy and an ally: two casts), ground, trap,
    // passive. A plan without the column: from target (cast_on_of).
    std::string cast_on;
    int inf = 0;        // rathena INF_* bits for that TargetType
    std::vector<std::string> effects;                      // EffectTable IDs from SkillEffect.js
    std::vector<std::pair<std::uint32_t, int>> items;      // ItemCost: item ID, amount
    std::vector<std::pair<std::string, std::uint32_t>> ammo;    // Ammo type, an item of it
    std::vector<std::pair<std::string, std::uint32_t>> weapons; // Weapon type (or Shield), an item of it
    std::string state, status, flags;
    int spheres = 0;
    int pre_skill = 0;
    int pre_status = 0;  // EFST of the Requires.Status (0: unknown): no pre-cast while it is on  // skill giving Requires.Status, cast on the hero first (0: none)
    int delay_ms = 0, cooldown_ms = 0;
    int first_job_id = 0;
    std::string first_job;
    // Round-3 cases (tools/skill_cases/cases.json, docs/4-status/43-testing/434-skill-cases.md);
    // empty in a plain skill_sweep_list.py plan.
    std::string case_id;
    std::uint32_t mob = 0;              // the monster this case casts on (0: target_mob / --sweep-mob)
    std::vector<std::string> setup;     // commands before the cast ("@...", "#cmd \"Ally\" ...", "#fresh", "#lightbag")
    std::vector<std::string> cleanup;   // commands after the row
    // Tested at this row: the first job that lists the skill.
    [[nodiscard]] bool own() const { return first_job_id == job_id; }
};

// Whether an ally cast of this row goes on the partner while it lies dead:
// the case keeps it dead ("#stay_dead" in its setup, WM_DEADHILLHERE,
// PR_REDEMPTIO) or the skill is flagged TargetDead. Else a dead partner is
// not a target and the cast falls back to the hero.
[[nodiscard]] bool takes_dead_ally(const PlanRow& row);

// The "#pre_skill <id> mob" lines of a case setup, in order: each is cast
// on the row's monster before the row's own skill, 1.5 s apart
// (IQ_THIRD_*: IQ_FIRST_BRAND, then an IQ_SECOND_*).
[[nodiscard]] std::vector<std::uint16_t> pre_skills_on_mob(const PlanRow& row);

// cast_on for a plan without that column: Attack enemy, Self self,
// Support ally, Ground ground, Trap trap, Passive passive.
[[nodiscard]] std::string cast_on_of(const std::string& target);

// The casts of one row: "both" is an enemy cast and then an ally cast, a
// passive row one "" entry, the others their cast_on.
[[nodiscard]] std::vector<std::string> casts_of(const PlanRow& row);

// One cast of the sweep: a plan row and who it goes on (casts_of).
struct Task {
    const PlanRow* row = nullptr;
    std::string on;
};

// A result row's key: job, skill and the cast_on of that cast ("*" for a
// result file from before the cast_on column: every cast of the skill).
using DoneKey = std::tuple<int, int, std::string>;
[[nodiscard]] bool is_done(const std::set<DoneKey>& done, int job, int skill, const std::string& on);

// The TSV text (header line first). Unknown columns are ignored; rows with a
// bad number are skipped and counted in bad (when given).
[[nodiscard]] std::vector<PlanRow> read_plan(const std::string& tsv, int* bad = nullptr);

// "4,8,4057" -> {4, 8, 4057}; "" -> {} (every job).
[[nodiscard]] std::vector<int> parse_jobs(const std::string& text);

// The (job, skill, cast_on) of the rows the sweep's raw result file already
// has (job_id and skill_id are its first two columns; cast_on is read by
// name, "*" when the file has no such column), so a new run skips them.
[[nodiscard]] std::set<DoneKey> read_done(const std::string& raw_tsv);

// The rows to test for one job, in test order: the job's own skills (first
// listed there), those needing no State first, then grouped by State.
[[nodiscard]] std::vector<const PlanRow*> rows_for_job(const std::vector<PlanRow>& plan, int job_id);
// The same rows as casts (casts_of), in that order.
[[nodiscard]] std::vector<Task> tasks_for_job(const std::vector<PlanRow>& plan, int job_id);

// The jobs of the plan in plan order, or the wanted ones in that order.
[[nodiscard]] std::vector<int> jobs_in_order(const std::vector<PlanRow>& plan, const std::vector<int>& wanted);

// GM commands that put the character in a skill_db State and take it out
// again ("" when the sweep cannot set it up). rathena/src/map/atcommand.cpp
// ACMD_FUNC(mount_peco), ACMD_FUNC(option), ACMD_FUNC(cart); option bits from
// rathena/src/map/status.hpp (OPTION_FALCON 0x10, OPTION_WUG 0x100000).
struct StateSetup {
    std::string on, off;
};
[[nodiscard]] StateSetup state_setup(const std::string& state);

// One line of the raw result file: tabs and newlines in the fields become spaces.
[[nodiscard]] std::string tsv_line(const std::vector<std::string>& fields);

} // namespace client::skill_sweep
