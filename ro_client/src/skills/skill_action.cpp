// skill_action.hpp: SkillAction.js and EntityAction.js action names.
#include "skills/skill_action.hpp"

#include <algorithm>
#include <array>
#include <iterator>

namespace skill_action {
namespace {

constexpr Row rows[] = {
#include "skills/skill_action_table.inc"
};

// roBrowserLegacy src/DB/Jobs/JobClassification.js isDoram: 4217-4220,
// 4308, 4315.
bool doram(std::uint32_t job) { return (job >= 4217 && job <= 4220) || job == 4308 || job == 4315; }

// src/DB/Jobs/JobGroups.js S_JOBS_MONK (ids from src/DB/Jobs/JobConst.js):
// MONK, MONK_H, MONK_B, SURA, SURA_H, SURA_B, SHEEP_MONK, SHEEP_SURA,
// SHEEP_CHAMP, SHEEP_MONK_B, SHEEP_SURA_B, INQUISITOR, INQUISITOR_RIDING,
// SURA_2ND.
bool monk(std::uint32_t job) {
    static constexpr std::array<std::uint32_t, 14> jobs{15, 4016, 4038, 4070, 4077, 4106, 4125,
                                                        4127, 4139, 4166, 4179, 4262, 4275, 4342};
    return std::ranges::find(jobs, job) != jobs.end();
}

const Row& special(int key) {
    const auto found = std::ranges::find(rows, key, &Row::skill);
    return *found; // the generator always writes the three DEFAULT rows
}

} // namespace

const Row& row_for(std::uint16_t skill, std::uint32_t job) {
    const auto found = std::ranges::lower_bound(rows, int(skill), {}, &Row::skill);
    if (found != std::end(rows) && found->skill == int(skill)) return *found;
    if (doram(job)) return special(-3);
    if (monk(job)) return special(-2);
    return special(-1);
}

std::optional<unsigned> group_of(Name name, Kind kind, std::uint32_t job) {
    // EntityAction.js Init, per Entity.TYPE_*.
    switch (kind) {
    case Kind::pc:
    case Kind::disguised:
        switch (name) {
        case Name::idle: return 0;
        case Name::walk: return 1;
        case Name::sit: return 2;
        case Name::pickup: return 3;
        case Name::readyfight: return 4;
        case Name::attack1: return 5;
        case Name::attack2: return 10;
        case Name::attack3: return 11;
        case Name::skill: return 12;
        default: return std::nullopt;
        }
    case Kind::merc:
        if (job == 6017 || job == 6027 || job == 6037) {
            // Bowman, Spearman / Fencer: READYFIGHT is left out ("Gets stuck").
            switch (name) {
            case Name::idle: return 0;
            case Name::walk: return 1;
            case Name::sit: return 2;
            case Name::pickup: return 3;
            case Name::attack1: return 5;
            case Name::attack2: return 10;
            case Name::attack3: return 11;
            case Name::skill: return 12;
            default: return std::nullopt;
            }
        }
        [[fallthrough]]; // the other mercenaries use the monster names below
    case Kind::hom:
    case Kind::elem:
        switch (name) {
        case Name::idle: return 0;
        case Name::walk: return 1;
        case Name::attack: return 2;
        case Name::attack2: return 5;
        case Name::attack3: return 6;
        case Name::action: return 7;
        default: return std::nullopt;
        }
    case Kind::mob:
    case Kind::npc_abr:
    case Kind::npc_bionic:
    case Kind::pet:
        switch (name) {
        case Name::idle: return 0;
        case Name::walk: return 1;
        case Name::attack: return 2;
        default: return std::nullopt;
        }
    case Kind::npc:
    case Kind::npc2:
        switch (name) {
        case Name::idle: return 0;
        case Name::walk: return 1;
        default: return std::nullopt;
        }
    }
    return std::nullopt;
}

Play choose(std::uint16_t skill, Kind kind, std::uint32_t job, unsigned player_attack) {
    const auto& row = row_for(skill, job);
    Play out;
    if (row.action == Name::none) return out; // SkillAction[x] = false
    std::optional<unsigned> group;
    if (row.action == Name::attack && (kind == Kind::pc || kind == Kind::disguised)) {
        // setAction: [ATTACK1, ATTACK2, ATTACK3][DB.getWeaponAction(...)] (TYPE_PC only).
        group = kind == Kind::pc ? std::optional<unsigned>(player_attack) : group_of(Name::attack1, kind, job);
    } else if (row.action == Name::attack) {
        // ACTION.ATTACK of the type; -2 (not set) becomes ATTACK1.
        group = group_of(Name::attack, kind, job);
        if (!group) group = group_of(Name::attack1, kind, job);
    } else {
        group = group_of(row.action, kind, job);
    }
    if (!group || *group == 0) {
        out.what = Play::What::idle; // -1 (or IDLE itself): setAction plays IDLE
        return out;
    }
    out.what = Play::What::play;
    out.action = *group;
    out.hold = !row.play;
    return out;
}

std::optional<std::pair<int, int>> attack_slice(std::uint32_t job, std::uint32_t weapon_type) {
    constexpr std::uint32_t none = 0, knuckle = 12; // src/DB/Items/WeaponType.js NONE, KNUKLE
    switch (job) {
    // JobConst.js MONK, MONK_H, MONK_B, SURA, SURA_H, SURA_B, SURA_2ND, INQUISITOR, INQUISITOR_RIDING
    case 15: case 4016: case 4038: case 4070: case 4077: case 4106: case 4342: case 4262: case 4275:
        if (weapon_type == knuckle || weapon_type == none) return std::pair{0, 5};
        break;
    // DO_SUMMONER, DO_SUMMONER_B, SPIRIT_HANDLER, SPIRIT_HANDLER_RIDING1
    case 4218: case 4220: case 4308: case 4315:
        if (weapon_type == none) return std::pair{0, 4};
        break;
    default: break;
    }
    return std::nullopt;
}

void apply_attack_slice(actor_motion::Step& step, const Caster& caster) {
    if (caster.kind != Kind::pc || step.length) return;
    if (const auto slice = attack_slice(caster.job, caster.weapon_type)) {
        if (step.frame == 0) step.frame = slice->first;
        step.length = slice->second;
    }
}

namespace {

// One setAction option for a name: the type's action group, ATTACK resolved
// as choose() does; nullopt for IDLE or a name the type lacks (setAction
// plays IDLE then).
std::optional<unsigned> resolve(Name name, const Caster& caster) {
    std::optional<unsigned> group;
    const bool player = caster.kind == Kind::pc || caster.kind == Kind::disguised;
    if (name == Name::attack && player) {
        group = caster.kind == Kind::pc ? std::optional<unsigned>(caster.player_attack)
                                        : group_of(Name::attack1, caster.kind, caster.job);
    } else if (name == Name::attack) {
        group = group_of(Name::attack, caster.kind, caster.job);
        if (!group) group = group_of(Name::attack1, caster.kind, caster.job);
    } else {
        group = group_of(name, caster.kind, caster.job);
    }
    if (!group || *group == 0) return std::nullopt;
    return group;
}

actor_motion::Step idle_step() {
    actor_motion::Step step;
    step.idle = true;
    return step;
}

} // namespace

std::optional<std::vector<actor_motion::Step>> steps(std::uint16_t skill, const Caster& caster, int attack_mt) {
    const auto& row = row_for(skill, caster.job);
    if (row.action == Name::none) return std::nullopt; // SkillAction[x] = false
    std::vector<actor_motion::Step> out;
    const auto group = resolve(row.action, caster);
    if (!group) return std::vector{idle_step()};
    const bool attack = row.action == Name::attack;
    actor_motion::Step first;
    first.player_action = first.other_action = *group;
    // makeSliceAttackAction: hasSlice = getSkillAttackSlice(job, weapon).
    const bool sliced = !row.slice || attack_slice(caster.job, caster.weapon_type).has_value();
    first.frame = sliced ? row.frame : 0;
    first.length = sliced ? row.length : 0;
    first.speed = row.speed;
    first.play = row.play;
    first.repeat = row.repeat;
    if (attack) apply_attack_slice(first, caster);
    out.push_back(first);
    for (int i = 1; i < row.chain; ++i) {
        actor_motion::Step swing;
        swing.player_action = swing.other_action = *group;
        swing.speed = row.chain_speed;
        apply_attack_slice(swing, caster);
        out.push_back(swing);
    }
    if (row.then != Name::none) {
        // READYFIGHT for a type without one (-1) and IDLE both play IDLE.
        actor_motion::Step after = idle_step();
        if (const auto next = resolve(row.then, caster)) {
            after = {};
            after.player_action = after.other_action = *next;
            after.repeat = true;
        }
        after.not_before = row.then_ms < 0 ? actor_motion::hold_delay(attack_mt) : double(row.then_ms);
        out.push_back(after);
    }
    return out;
}

} // namespace skill_action
