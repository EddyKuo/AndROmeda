// skill-sweep: plan and resume files (skill_sweep_plan.hpp).
#include "sweep/skill_sweep_plan.hpp"

#include <algorithm>
#include <charconv>
#include <sstream>
#include <type_traits>

namespace client::skill_sweep {

namespace {

std::vector<std::string> split(const std::string& text, char by) {
    std::vector<std::string> out;
    std::size_t at = 0;
    while (true) {
        const auto next = text.find(by, at);
        out.push_back(text.substr(at, next == std::string::npos ? std::string::npos : next - at));
        if (next == std::string::npos) break;
        at = next + 1;
    }
    return out;
}

bool number(const std::string& text, int& out) {
    if (text.empty()) {
        out = 0;
        return true;
    }
    const auto* end = text.data() + text.size();
    const auto [ptr, ec] = std::from_chars(text.data(), end, out);
    return ec == std::errc{} && ptr == end;
}

// "717:1;716:2" or "Arrow:1750;Bullet:13200": pairs split at the last ':'.
template <class First>
std::vector<std::pair<First, std::uint32_t>> pairs(const std::string& text) {
    std::vector<std::pair<First, std::uint32_t>> out;
    if (text.empty()) return out;
    for (const auto& part : split(text, ';')) {
        const auto colon = part.rfind(':');
        if (colon == std::string::npos) continue;
        int value = 0;
        if (!number(part.substr(colon + 1), value)) continue;
        if constexpr (std::is_same_v<First, std::string>) {
            out.emplace_back(part.substr(0, colon), std::uint32_t(value));
        } else {
            int key = 0;
            if (!number(part.substr(0, colon), key)) continue;
            out.emplace_back(First(key), std::uint32_t(value));
        }
    }
    return out;
}

} // namespace

std::vector<PlanRow> read_plan(const std::string& tsv, int* bad) {
    std::vector<PlanRow> rows;
    std::istringstream in(tsv);
    std::string line;
    std::map<std::string, std::size_t> column;
    if (bad) *bad = 0;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (line.empty()) continue;
        const auto cells = split(line, '\t');
        if (column.empty()) {
            for (std::size_t i = 0; i < cells.size(); ++i) column[cells[i]] = i;
            continue;
        }
        const auto get = [&](const char* name) -> std::string {
            const auto it = column.find(name);
            return it != column.end() && it->second < cells.size() ? cells[it->second] : std::string{};
        };
        PlanRow row;
        int skill = 0;
        bool ok = number(get("job_id"), row.job_id) && number(get("skill_id"), skill) &&
                  number(get("max_level"), row.max_level) && number(get("inf"), row.inf) &&
                  number(get("spheres"), row.spheres) && number(get("pre_skill"), row.pre_skill) &&
                  number(get("pre_status"), row.pre_status) && number(get("delay_ms"), row.delay_ms) &&
                  number(get("cooldown_ms"), row.cooldown_ms) && number(get("first_job_id"), row.first_job_id);
        if (!ok || skill <= 0 || skill > 0xffff) {
            if (bad) ++*bad;
            continue;
        }
        row.skill_id = std::uint16_t(skill);
        row.job = get("job");
        row.aegis = get("aegis");
        row.name = get("name");
        row.passive = get("kind") == "passive";
        row.target = get("target");
        row.cast_on = get("cast_on");
        if (row.cast_on.empty()) row.cast_on = cast_on_of(row.target);
        if (const auto effects = get("effects"); !effects.empty()) row.effects = split(effects, ';');
        for (const auto& [id, amount] : pairs<std::uint32_t>(get("items"))) row.items.emplace_back(id, int(amount));
        row.ammo = pairs<std::string>(get("ammo"));
        row.weapons = pairs<std::string>(get("weapons"));
        row.state = get("state");
        row.status = get("status");
        row.flags = get("flags");
        row.first_job = get("first_job");
        row.case_id = get("case_id");
        int mob = 0;
        if (number(get("mob"), mob) && mob > 0) row.mob = std::uint32_t(mob);
        // "|" between commands: they may hold ';' or spaces, never a '|'.
        if (const auto setup = get("setup"); !setup.empty()) row.setup = split(setup, '|');
        if (const auto cleanup = get("cleanup"); !cleanup.empty()) row.cleanup = split(cleanup, '|');
        rows.push_back(std::move(row));
    }
    return rows;
}

std::vector<int> parse_jobs(const std::string& text) {
    std::vector<int> jobs;
    if (text.empty()) return jobs;
    for (const auto& part : split(text, ',')) {
        int job = 0;
        if (!part.empty() && number(part, job)) jobs.push_back(job);
    }
    return jobs;
}

std::string cast_on_of(const std::string& target) {
    if (target == "Attack") return "enemy";
    if (target == "Support") return "ally";
    if (target == "Self") return "self";
    if (target == "Ground") return "ground";
    if (target == "Trap") return "trap";
    return "passive";
}

std::vector<std::string> casts_of(const PlanRow& row) {
    if (row.passive) return {""};
    if (row.cast_on == "both") return {"enemy", "ally"};
    return {row.cast_on.empty() ? cast_on_of(row.target) : row.cast_on};
}

bool is_done(const std::set<DoneKey>& done, int job, int skill, const std::string& on) {
    return done.contains({job, skill, on}) || done.contains({job, skill, "*"});
}

std::set<DoneKey> read_done(const std::string& raw_tsv) {
    std::set<DoneKey> done;
    std::istringstream in(raw_tsv);
    std::string line;
    std::size_t on_column = 0; // 0: none (job_id is column 0)
    bool header = true;
    while (std::getline(in, line)) {
        if (!line.empty() && line.back() == '\r') line.pop_back();
        const auto cells = split(line, '\t');
        if (header && !cells.empty() && cells[0] == "job_id") {
            for (std::size_t i = 0; i < cells.size(); ++i) {
                if (cells[i] == "cast_on") on_column = i;
            }
            header = false;
            continue;
        }
        int job = 0, skill = 0;
        if (cells.size() >= 2 && !cells[0].empty() && number(cells[0], job) && number(cells[1], skill) && skill > 0) {
            const std::string on = !on_column ? "*" : on_column < cells.size() ? cells[on_column] : "";
            done.insert({job, skill, on});
        }
    }
    return done;
}

std::vector<const PlanRow*> rows_for_job(const std::vector<PlanRow>& plan, int job_id) {
    std::vector<const PlanRow*> rows;
    for (const auto& row : plan) {
        if (row.job_id == job_id && row.own()) rows.push_back(&row);
    }
    // No State first (so a mount or falcon does not get in their way), then
    // one group per State; plan order inside each group.
    std::stable_sort(rows.begin(), rows.end(), [](const PlanRow* a, const PlanRow* b) {
        return a->state.empty() != b->state.empty() ? a->state.empty() : a->state < b->state;
    });
    return rows;
}

std::vector<Task> tasks_for_job(const std::vector<PlanRow>& plan, int job_id) {
    std::vector<Task> tasks;
    for (const auto* row : rows_for_job(plan, job_id)) {
        for (auto& on : casts_of(*row)) tasks.push_back({row, std::move(on)});
    }
    return tasks;
}

std::vector<int> jobs_in_order(const std::vector<PlanRow>& plan, const std::vector<int>& wanted) {
    std::vector<int> jobs;
    for (const auto& row : plan) {
        if (std::find(jobs.begin(), jobs.end(), row.job_id) != jobs.end()) continue;
        if (!wanted.empty() && std::find(wanted.begin(), wanted.end(), row.job_id) == wanted.end()) continue;
        jobs.push_back(row.job_id);
    }
    return jobs;
}

StateSetup state_setup(const std::string& state) {
    if (state == "Cart") return {"@cart 1", ""};
    if (state == "Falcon") return {"@option 0 0 16", "@option 0 0 0"};
    if (state == "Wug") return {"@option 0 0 1048576", "@option 0 0 0"};
    if (state == "Riding" || state == "Ridingdragon" || state == "Mado" || state == "Ridingwug") return {"@mount", "@mount"};
    return {};
}

std::string tsv_line(const std::vector<std::string>& fields) {
    std::string line;
    for (std::size_t i = 0; i < fields.size(); ++i) {
        if (i) line += '\t';
        for (const char c : fields[i]) line += c == '\t' || c == '\n' || c == '\r' ? ' ' : c;
    }
    return line + '\n';
}

bool takes_dead_ally(const PlanRow& row) {
    return std::ranges::find(row.setup, std::string("#stay_dead")) != row.setup.end() ||
           row.flags.find("TargetDead") != std::string::npos;
}

std::vector<std::uint16_t> pre_skills_on_mob(const PlanRow& row) {
    std::vector<std::uint16_t> out;
    for (const auto& line : row.setup) {
        if (!line.starts_with("#pre_skill ")) continue;
        int id = 0;
        const char* first = line.data() + 11;
        if (std::from_chars(first, line.data() + line.size(), id).ec == std::errc{} && id > 0) {
            out.push_back(std::uint16_t(id));
        }
    }
    return out;
}

} // namespace client::skill_sweep
