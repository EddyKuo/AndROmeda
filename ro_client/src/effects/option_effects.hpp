#pragma once

// Effects that show while a unit's option bit is on (roBrowserLegacy
// src/Engine/MapEngine/Entity.js onEntityOptionChange / addStateEffect):
// Sight (OPTION_SIGHT 0x1) shows EF_SIGHT 22, Ruwach (OPTION_RUWACH 0x2000)
// shows EF_RUWACH 33 (src/DB/Status/StatusState.js EffectState,
// src/DB/Effects/EffectConst.js). rathena sets these bits for the Sight and
// Ruwach statuses (db/re/status.yml Options) and sends them in the unit's
// option (ZC_STATE_CHANGE).
//
// Each bit has a pseudo-status token, so an endless EffectEvent with it as
// status stops when the bit clears (Online::has_status).

#include <cstdint>
#include <string>
#include <vector>

namespace option_effects {

struct Entry {
    std::uint32_t bit;
    int effect;
};
inline constexpr Entry entries[]{{0x1, 22}, {0x2000, 33}};

inline constexpr std::uint32_t token_base = 0x7ffe0000;
[[nodiscard]] constexpr std::uint32_t token(std::uint32_t bit) { return token_base | (bit & 0xffff); }
[[nodiscard]] constexpr bool owns_token(std::uint32_t status) { return (status & 0xffff0000) == token_base; }
[[nodiscard]] constexpr std::uint32_t bit_of(std::uint32_t token) { return token & 0xffff; }

// The entries whose bit turned on from `was` to `now`.
[[nodiscard]] inline std::vector<Entry> started(std::uint32_t was, std::uint32_t now) {
    std::vector<Entry> out;
    for (const auto& entry : entries) {
        if (!(was & entry.bit) && (now & entry.bit)) out.push_back(entry);
    }
    return out;
}

} // namespace option_effects
