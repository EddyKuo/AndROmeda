#include "game_api/game_facts.hpp"

#include "ro/protocol.hpp"

namespace client::game_api {

const char* item_category(int type) {
    using namespace ro::protocol;
    switch (type) {
    case it_healing: return "healing";
    case it_usable:
    case it_delayconsume:
    case it_cash: return "usable";
    case it_etc: return "material";
    case it_armor:
    case it_weapon:
    case it_petarmor:
    case it_shadowgear: return "equipment";
    case it_card: return "card";
    case it_ammo: return "ammo";
    default: return "other"; // a pet egg, and whatever comes later
    }
}

Json item_category(const ItemFacts* facts) { return facts && !facts->category.empty() ? Json(facts->category) : Json(); }

const char* storage_kind(const std::string& name) {
    return name == "Storage" ? "personal" : name == "Guild Storage" ? "guild" : "other";
}

const char* unit_kind(int kind, std::uint32_t character_id, std::uint32_t job) {
    constexpr std::uint32_t warp_npc = 45; // JT_WARPNPC
    switch (kind) {
    case 0x0: return character_id ? "player" : "other";
    case 0x5: return "monster";
    case 0x1:
    case 0x6:
    case 0xc: return job == warp_npc ? "warp" : "npc";
    case 0x7: // pet, homunculus, mercenary, elemental, ABR, bionic
    case 0x8:
    case 0x9:
    case 0xa:
    case 0xd:
    case 0xe: return "companion";
    default: return "other";
    }
}

Json mounts(std::uint32_t option, bool all_riding) {
    constexpr std::uint32_t riding = 0x20 | 0x80000 | 0x800000 | 0x1000000 | 0x2000000 | 0x4000000; // peco, dragons
    constexpr std::uint32_t warg_rider = 0x200000, mado = 0x400000;
    Json out{Json::Array{}};
    if (option & riding) out.push("riding");
    if (option & warg_rider) out.push("warg");
    if (option & mado) out.push("mado");
    if (all_riding) out.push("cash");
    return out;
}

Json skill_target(std::uint32_t bits, const SkillFacts* known) {
    if (bits & 0x1) return "enemy";
    if (bits & (0x2 | 0x20)) return "ground"; // 0x20: a trap laid on a cell
    if (bits & 0x4) return "self";
    if (bits & 0x10) return "friend";
    if (known && !known->target.empty()) return known->target;
    return bits ? Json() : Json("passive");
}

int element_now(int element, int body_state) {
    constexpr int stone = 1, freeze = 2, water = 1, earth = 2;
    return body_state == stone ? earth : body_state == freeze ? water : element;
}

std::vector<std::uint32_t> state_statuses(std::uint32_t body_state, std::uint32_t health_state) {
    constexpr std::uint32_t stone_curse = 875, body_states = 8; // ... to EFST_BODYSTATE_IMPRISON
    constexpr std::uint32_t poison = 883, health_states = 9;    // ... to EFST_HEALTHSTATE_FEAR
    std::vector<std::uint32_t> out;
    if (body_state >= 1 && body_state <= body_states) out.push_back(stone_curse + body_state - 1);
    for (std::uint32_t bit = 0; bit < health_states; ++bit) {
        if (health_state >> bit & 1) out.push_back(poison + bit);
    }
    return out;
}

} // namespace client::game_api
