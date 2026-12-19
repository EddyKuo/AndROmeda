#pragma once

// Trait stats (4th jobs; mechanics, docs/4-status/42-coverage/422-mechanics-coverage.md
// §4.2): POW STA WIS SPL CON CRT with their bonus and the cost of the next
// point, P.ATK S.MATK RES MRES H.PLUS C.RATE, trait points and AP. Drawn
// under the status window, as roBrowserLegacy
// src/UI/Components/WinStats/WinStatsCommon.js shows its traits_component
// (toggled by the view_traits button) under the base stats.
//
// rathena (src/map/clif.cpp clif_updatestatus, PACKETVER_MAIN_NUM >= 20200916)
// sends POW..CRT as ZC_COUPLESTATUS (base, bonus), the next point's cost as
// ZC_STATUS_CHANGE with SP_UPOW..SP_UCRT, the rest as ZC_PAR_CHANGE; all land
// in CharacterSheet by parameter ID. A "+" asks for one point with
// CZ_ADVANCED_STATUS_CHANGE (0x0b24; rathena clif_parse_traitstatus_up,
// roBrowserLegacy src/Network/PacketStructure.js CZ.STATUS_CHANGE for IDs
// 219..224).

#include "windows/status_window.hpp"
#include "render/text.hpp"

#include "ro/protocol.hpp"
#include "ro/texture.hpp"

#include <array>
#include <cstdint>
#include <optional>

namespace trait_panel {

// rathena src/map/map.hpp enum _sp.
inline constexpr std::uint16_t sp_pow = 219, sp_crt = 224, sp_patk = 225, sp_crate = 230, sp_trait_point = 231,
                               sp_ap = 232, sp_max_ap = 233, sp_upow = 247;

[[nodiscard]] constexpr bool is_trait(std::uint16_t id) { return id >= sp_pow && id <= sp_crt; }

// Whether the server has told this character anything about traits.
[[nodiscard]] bool known(const CharacterSheet& sheet);
// Height of the panel (0 when there is nothing to show).
[[nodiscard]] int height(const CharacterSheet& sheet);
// Draws the panel into out (width wide) with its top at y.
void draw(ro::TextureImage& out, const TextRenderer& text, const CharacterSheet& sheet, int width, int y);
// The trait whose enabled "+" is at window-local (lx, ly), the panel's top at y.
[[nodiscard]] std::optional<std::uint16_t> plus_at(int lx, int ly, int y, const CharacterSheet& sheet);
// Window-local centre of a trait's "+" (for tests).
[[nodiscard]] std::array<int, 2> plus_centre(std::uint16_t id, int y);

// CZ_ADVANCED_STATUS_CHANGE (0x0b24): <type>.W <amount>.W.
[[nodiscard]] ro::protocol::Bytes encode_trait_up(std::uint16_t id, std::int16_t amount);

} // namespace trait_panel
