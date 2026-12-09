#include "world/weapon_look.hpp"

#include "skills/skill_hit_effects.hpp"

#include <algorithm>

namespace weapon_look {

std::vector<std::uint32_t> candidates(const ro::AppearanceDb& db, std::uint32_t weapon) {
    std::vector<std::uint32_t> out;
    if (weapon == 0) return out;
    const auto add = [&](std::uint32_t id) {
        if (id != 0 && std::ranges::find(out, id) == out.end()) out.push_back(id);
    };
    // getWeaponType(val): below MAX the ID itself; else the item's ClassNum
    // through WeaponTypeExpansion (ClassNum when not listed), else the JS item
    // ID ranges. skill_hit::weapon_type_of does the same for IDs past MAX.
    const std::uint32_t real = skill_hit::weapon_type_of(db, weapon);
    add(weapon < weapon_type_max ? weapon : real);
    // getWeaponViewID(val): below MAX the ID; else ClassNum; else getWeaponType.
    if (weapon < weapon_type_max) add(weapon);
    else if (const auto item = db.item_appearance(weapon); item && item->view_id != 0) add(item->view_id);
    else add(real);
    // getWeaponType(val, true): the base type (keepLook).
    add(real);
    return out;
}

std::optional<std::uint32_t> view_for(const ro::AppearanceDb& db, std::uint32_t weapon, ro::BodyVariant variant,
                                      std::uint32_t body) {
    for (const auto id : candidates(db, weapon)) {
        if (db.has_part(ro::DollSlot::weapon, variant, id, body)) return id;
    }
    return std::nullopt;
}

std::uint32_t doll_id(const ro::AppearanceDb& db, std::uint32_t weapon, ro::BodyVariant variant, std::uint32_t body) {
    return view_for(db, weapon, variant, body).value_or(weapon);
}

std::uint32_t sound_type(const ro::AppearanceDb& db, std::uint32_t weapon) {
    return weapon == 0 ? 0 : skill_hit::weapon_type_of(db, weapon);
}

namespace {
struct ActionRow {
    std::uint32_t job;
    int sex; // -1: both
    std::uint32_t type;
    int motion;
};
constexpr ActionRow action_rows[]{
#include "world/weapon_action_table.inc"
};
} // namespace

int attack_motion(std::uint32_t job, std::uint8_t sex, std::uint32_t weapon_type) {
    if (sex > 1) return 0;
    for (const auto& row : action_rows) {
        if (row.job == job && (row.sex < 0 || row.sex == sex) && row.type == weapon_type) return row.motion;
    }
    return 0;
}

unsigned attack_action(std::uint32_t job, std::uint8_t sex, std::uint32_t weapon_type) {
    static constexpr unsigned groups[3]{5, 10, 11}; // ATTACK1, ATTACK2, ATTACK3
    return groups[std::clamp(attack_motion(job, sex, weapon_type), 0, 2)];
}

} // namespace weapon_look
