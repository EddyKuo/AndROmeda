#pragma once

// clientfix D: whether a click on another player attacks it, after
// roBrowserLegacy src/Controls/EntityControl.js (onMouseOver, onFocus and
// canAttackEntity) with the map flags of src/Engine/MapEngine/MapState.js
// onMapProperty (ZC_MAPPROPERTY_R2 flag bits, src/DB/Map/MapState.js
// MapFlag: PVP 1 << 0, GVG 1 << 1).
//
//  - Shift (or /noshift) on someone else: always (the server decides; rathena
//    battle_check_target refuses outside PvP / GvG).
//  - PvP map: anyone but the hero and its party members.
//  - GvG map: players of another guild, or of no guild, when the hero has a
//    guild; players of no guild whatever the hero's guild (EntityControl.js:
//    "0 = no guild, can be attacked by anyone").
//  - Otherwise: no.

#include <cstdint>

namespace pvp_target {

inline constexpr std::uint32_t flag_pvp = 1u << 0;
inline constexpr std::uint32_t flag_gvg = 1u << 1;

struct Player {
    bool self = false;           // the hero (Session.Entity)
    bool party_member = false;   // PartyFriends.isGroupMember (only asked with a party)
    std::uint32_t guild_id = 0;  // the unit's GUID
};

// EntityControl.canAttackEntity.
[[nodiscard]] constexpr bool can_attack(std::uint32_t map_flags, const Player& other, std::uint32_t hero_guild) {
    if (other.self) return false;
    if (map_flags & flag_pvp) return !other.party_member;
    if (map_flags & flag_gvg) {
        return (hero_guild > 0 && other.guild_id != hero_guild) || other.guild_id == 0;
    }
    return false;
}

// EntityControl.onFocus / onMouseOver: Shift (or /noshift) on someone else,
// or canAttackEntity.
[[nodiscard]] constexpr bool click_attacks(std::uint32_t map_flags, const Player& other, std::uint32_t hero_guild,
                                           bool shift) {
    if (other.self) return false;
    return shift || can_attack(map_flags, other, hero_guild);
}

} // namespace pvp_target
