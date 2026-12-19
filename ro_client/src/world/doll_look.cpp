#include "world/doll_look.hpp"

namespace doll_look {

namespace {
// getShieldViewID (EquipmentRules.js): up to 500 the look is a class number.
constexpr std::uint32_t view_id_max = 500;
} // namespace

bool is_shield(const ro::AppearanceDb& db, std::uint32_t look) {
    if (look == 0) return false;
    if (look <= view_id_max) return true;
    if (const auto item = db.item_appearance(look); item && ro::occupies(*item, ro::DollSlot::shield)) return true;
    // EquipmentRules.js isShieldItem (official client CSession_sub_D6EAC0).
    return (look >= 2100 && look <= 2199) || (look >= 28900 && look <= 28999) || (look >= 460000 && look <= 469999);
}

std::uint32_t shield_id(const ro::AppearanceDb& db, std::uint32_t look, ro::BodyVariant variant, std::uint32_t body) {
    if (!is_shield(db, look)) return 0;
    if (look <= view_id_max) return look;
    return db.equip_id(ro::DollSlot::shield, look, variant, body).value_or(look);
}

bool SkipLog::first(ro::DollSlot slot, std::uint32_t id, bool palette) {
    return seen_.emplace(palette, slot, id).second;
}

} // namespace doll_look
