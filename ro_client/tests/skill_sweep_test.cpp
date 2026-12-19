// skill-sweep: the plan TSV (tools/testing/skill_sweep_list.py), the resume file and
// the State setups (skill_sweep_plan.hpp).
#include "sweep/combo_window.hpp"
#include "sweep/skill_sweep_combo.hpp"
#include "sweep/skill_sweep.hpp"
#include "sweep/skill_sweep_plan.hpp"

#include <cstdlib>
#include <iostream>

namespace {

int failures = 0;

void check(bool ok, const char* what) {
    if (!ok) {
        std::cerr << "FAILED: " << what << '\n';
        ++failures;
    }
}

} // namespace

int main() {
    using namespace client::skill_sweep;
    // Columns in another order than the generator's and one unknown column:
    // read by name.
    const std::string tsv =
        "job_id\tjob\tskill_id\taegis\tname\tmax_level\tkind\ttarget\tinf\teffects\titems\tammo\tweapons\tstate\t"
        "status\tspheres\tdelay_ms\tcooldown_ms\tflags\tfirst_job_id\tfirst_job\textra\r\n"
        "4\tAcolyte\t28\tAL_HEAL\tHeal\t10\tactive\tSupport\t16\t312;320\t\t\t\t\t\t\t500\t0\t\t4\tAcolyte\tx\r\n"
        "4\tAcolyte\t22\tAL_DP\tDivine Protection\t10\tpassive\tPassive\t0\t\t\t\t\t\t\t\t0\t0\t\t4\tAcolyte\t\r\n"
        "4\tAcolyte\t27\tAL_WARP\tWarp\t4\tactive\tGround\t2\t\t717:1\t\t\t\t\t\t1000\t0\t\t4\tAcolyte\t\r\n"
        "8\tPriest\t28\tAL_HEAL\tHeal\t10\tactive\tSupport\t16\t312;320\t\t\t\t\t\t\t500\t0\t\t4\tAcolyte\t\r\n"
        "11\tHunter\t46\tAC_DOUBLE\tDouble Strafe\t10\tactive\tAttack\t1\t\t\tArrow:1750\tBow:1701\t\t\t\t0\t0\t\t3\tArcher\t\n"
        "11\tHunter\t129\tHT_BLITZBEAT\tBlitz Beat\t5\tactive\tAttack\t1\t\t\t\t\tFalcon\t\t\t0\t0\t\t11\tHunter\t\n"
        "11\tHunter\t130\tHT_DETECTING\tDetect\t4\tactive\tGround\t2\t\t\t\t\tFalcon\t\t\t0\t0\t\t11\tHunter\t\n"
        "11\tHunter\t117\tHT_ANKLESNARE\tAnkle Snare\t5\tactive\tTrap\t32\t\t1065:1\t\t\t\t\t\t0\t0\t\t11\tHunter\t\n"
        "11\tHunter\tx\tBAD\tbad\t1\tactive\tSelf\t4\t\t\t\t\t\t\t\t0\t0\t\t11\tHunter\t\n";
    int bad = 0;
    const auto plan = read_plan(tsv, &bad);
    check(plan.size() == 8, "eight good rows");
    check(bad == 1, "one bad row counted");
    check(plan[0].skill_id == 28 && plan[0].aegis == "AL_HEAL" && plan[0].max_level == 10, "heal row");
    check(plan[0].effects.size() == 2 && plan[0].effects[1] == "320", "effect IDs split at ;");
    check(plan[0].delay_ms == 500 && plan[0].target == "Support" && !plan[0].passive, "heal fields");
    check(plan[1].passive, "passive row");
    check(plan[2].items.size() == 1 && plan[2].items[0].first == 717 && plan[2].items[0].second == 1, "item cost");
    check(plan[3].own() == false && plan[3].first_job == "Acolyte", "heal at Priest refers to Acolyte");
    check(plan[4].ammo.size() == 1 && plan[4].ammo[0].first == "Arrow" && plan[4].ammo[0].second == 1750, "ammo");
    check(plan[4].weapons.size() == 1 && plan[4].weapons[0].second == 1701, "weapon");

    // Rows for a job: its own skills only, no State first, then by State.
    const auto hunter = rows_for_job(plan, 11);
    check(hunter.size() == 3, "Hunter tests three of its rows (Double Strafe belongs to Archer)");
    check(hunter.size() == 3 && hunter[0]->skill_id == 117 && hunter[1]->state == "Falcon" && hunter[2]->state == "Falcon",
          "no-State rows first");
    check(rows_for_job(plan, 8).empty(), "Priest's Heal is tested at Acolyte");

    check(jobs_in_order(plan, {}) == std::vector<int>{4, 8, 11}, "jobs in plan order");
    check(jobs_in_order(plan, {11, 4}) == std::vector<int>{4, 11}, "chosen jobs in plan order");
    check(parse_jobs("4,8, 4057") == std::vector<int>{4, 8}, "bad job numbers dropped");
    check(parse_jobs("").empty(), "no jobs: all");
    // Round-3 case columns (tools/skill_cases): case_id, mob, setup and cleanup
    // split at '|' (commands may hold spaces and quotes).
    {
        const std::string cases =
            "job_id\tskill_id\tmax_level\tkind\ttarget\tcast_on\tfirst_job_id\tcase_id\tmob\tsetup\tcleanup\n"
            "4058\t2275\t5\tactive\tSupport\tally\t4058\t4058-2275-ally\t\t#jobchange \"SkillAlly\" 4058|#mount \"SkillAlly\"\t#mount \"SkillAlly\"\n"
            "4\t28\t10\tactive\tSupport\tenemy\t4\t4-28-enemy\t21086\t\t\n";
        const auto rows = read_plan(cases);
        check(rows.size() == 2 && rows[0].case_id == "4058-2275-ally", "case id read");
        check(rows.size() == 2 && rows[0].setup.size() == 2 && rows[0].setup[1] == "#mount \"SkillAlly\"", "setup split at |");
        check(rows.size() == 2 && rows[0].cleanup.size() == 1 && rows[0].mob == 0, "cleanup, no mob");
        check(rows.size() == 2 && rows[1].mob == 21086 && rows[1].setup.empty(), "case monster");
    }

    // Resume: (job, skill) of each result row; the header is skipped. A
    // file from before the cast_on column covers every cast of a skill.
    const auto done = read_done("job_id\tskill_id\tjob\n4\t28\tAcolyte\n4\t27\tAcolyte\tx\n\n");
    check(done.size() == 2 && is_done(done, 4, 28, "enemy") && is_done(done, 4, 28, "ally") && is_done(done, 4, 27, "ground"),
          "resume pairs, old file");
    const auto done2 = read_done("job_id\tskill_id\tjob\tcast_on\r\n4\t28\tAcolyte\tenemy\r\n4\t29\tAcolyte\tally\r\n");
    check(is_done(done2, 4, 28, "enemy") && !is_done(done2, 4, 28, "ally") && is_done(done2, 4, 29, "ally"),
          "resume by cast_on");

    // cast_on: from the column, else from TargetType; "both" casts twice.
    check(plan[0].cast_on == "ally" && plan[4].cast_on == "enemy" && plan[2].cast_on == "ground", "cast_on from target");
    {
        PlanRow both;
        both.cast_on = "both";
        check(casts_of(both) == std::vector<std::string>{"enemy", "ally"}, "both: enemy then ally");
        check(casts_of(plan[1]) == std::vector<std::string>{""}, "passive: one entry");
        const auto with_column = read_plan("job_id\tskill_id\tmax_level\tinf\tspheres\tdelay_ms\tcooldown_ms\t"
                                           "first_job_id\tkind\ttarget\tcast_on\n"
                                           "4\t28\t10\t16\t0\t0\t0\t4\tactive\tSupport\tboth\n");
        check(with_column.size() == 1 && with_column[0].cast_on == "both", "cast_on column");
        const auto tasks = tasks_for_job(with_column, 4);
        check(tasks.size() == 2 && tasks[0].on == "enemy" && tasks[1].on == "ally", "tasks of a both row");
    }

    check(state_setup("Falcon").on == "@option 0 0 16", "falcon on");
    check(state_setup("Cart").on == "@cart 1", "cart on");
    check(state_setup("Water").on.empty(), "no setup for Water");

    check(tsv_line({"a\tb", "c\nd", "e"}) == "a b\tc d\te\n", "tabs and newlines in fields");

    // combo-window and the combo steps (skill_sweep_combo.hpp).
    {
        using client::combo_window::Window;
        check(client::combo_window::is_combo_skill(273) && !client::combo_window::is_combo_skill(28), "combo skills");
        check(client::combo_window::kick_of_stance(412) == 413 && client::combo_window::kick_of_stance(413) == 0,
              "stance -> kick");
        const Window window{1000, 250, 0};
        check(window.opened_since(1000) && !window.opened_since(1001), "opened since");
        check(window.usable_from() == 1250 && window.open(1549) && !window.open(1550), "window times");
        check(!Window{}.open(0), "no window");
        using Kind = ComboStep::Kind;
        check(combo_chain(28).empty(), "no steps for a plain skill");
        const auto finish = combo_chain(273);
        check(finish.size() == 3 && finish[1].kind == Kind::attack && finish[2].kind == Kind::combo &&
                  finish[2].skill == 272, "MO_COMBOFINISH after Triple Attack and MO_CHAINCOMBO");
        const auto crush = combo_chain(372);
        check(crush.size() == 4 && crush.back().skill == 273, "CH_CHAINCRUSH after MO_COMBOFINISH");
        const auto storm = combo_chain(413);
        check(storm.size() == 5 && storm[3].kind == Kind::stance_on && storm[3].skill == 412 &&
                  storm[4].kind == Kind::attack && storm[4].skill == 413, "TK_STORMKICK: stance, then attacks");
        const auto solar = combo_chain(2592);
        check(solar.size() == 2 && solar[0].status == 1040 && solar[1].skill == 2593, "SJ_SOLARBURST");
        check(combo_chain(469).front().kind == Kind::status && combo_chain(469).front().status == 159, "SL_SMA");
        check(combo_chain(124).back().kind == Kind::trap && combo_chain(131).back().skill == 125, "trap skills");
        check(combo_step_timeout_ms(storm[4]) > combo_step_timeout_ms(solar[1]), "attacks wait longest");
    }

    {
        // A row for a dead partner: "#stay_dead" in the case setup (or a
        // TargetDead flag) lets the ally cast go on the partner lying dead.
        using namespace client::skill_sweep;
        PlanRow dead_hill;
        dead_hill.aegis = "WM_DEADHILLHERE";
        dead_hill.setup = {"#stay_dead", "#cmd \"SkillAlly\" @die"};
        check(takes_dead_ally(dead_hill), "#stay_dead row takes the dead ally");
        PlanRow heal;
        heal.aegis = "AL_HEAL";
        check(!takes_dead_ally(heal), "a plain support row does not");
        heal.flags = "TargetDead";
        check(takes_dead_ally(heal), "TargetDead flag does");
        // The party chat line has to reach the partner: rathena eats a line
        // that starts with '#' or '@' as a command (atcommand.cpp is_atcommand).
        for (const std::string line : {stay_dead_on, stay_dead_off}) {
            check(!line.empty() && line[0] != '#' && line[0] != '@', "stay_dead line is not a command");
        }
        // "#pre_skill" lines in order (IQ_THIRD_PUNISH: IQ_FIRST_BRAND 5245, then IQ_SECOND_FLAME 5248).
        PlanRow third;
        third.setup = {"@heal", "#pre_skill 5245 mob", "#pre_skill 5248 mob", "#pre_skill x mob"};
        check(pre_skills_on_mob(third) == std::vector<std::uint16_t>{5245, 5248}, "#pre_skill lines in order");
        check(pre_skills_on_mob(heal).empty(), "no #pre_skill");
    }
    if (failures) return EXIT_FAILURE;
    std::cout << "skill_sweep_test: ok\n";
    return EXIT_SUCCESS;
}
