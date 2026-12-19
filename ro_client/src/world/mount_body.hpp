#pragma once

// Which body a player is drawn with: the class mounts (Peco, dragon, wolf,
// Madogear, gryphon), the outfits, the Star Gladiator's union, and the
// all-jobs mount of the Reins of Mount (Boarding_Halter, rathena
// setmounting() -> SC_ALL_RIDING, sent as status icon EFST_ALL_RIDING 613,
// rathena clif.cpp clif_status_load; roBrowserLegacy StatusConst.js
// ALL_RIDING: 613). The server never changes the class for a mount: the
// client swaps the body. Ported from rustnarok-client src/actor.rs
// sprite_job (lines 436-466, MIT OR Apache-2.0); roBrowserLegacy does the
// same with MountTable.js / AllMountTable.js (EntityView.js UpdateBodyStyle).

#include <cstdint>
#include <span>
#include <utility>

namespace client::mount_body {

// rathena status.hpp OPTION_*.
inline constexpr std::uint32_t option_riding = 0x20, option_orcish = 0x800, option_wedding = 0x1000,
                               option_union = 0x8000, option_xmas = 0x1'0000, option_summer = 0x4'0000,
                               option_dragon1 = 0x8'0000, option_wugrider = 0x20'0000, option_madogear = 0x40'0000,
                               option_dragon2 = 0x80'0000, option_dragon3 = 0x100'0000, option_dragon4 = 0x200'0000,
                               option_dragon5 = 0x400'0000, option_hanbok = 0x800'0000,
                               option_oktoberfest = 0x1000'0000, option_summer2 = 0x2000'0000;

// The option bits that change the body (rustnarok-client BODY_OPTIONS,
// plus OPTION_SUMMER2, rathena OPTION_COSTUME).
inline constexpr std::uint32_t body_options =
    option_wedding | option_union | option_xmas | option_summer | option_hanbok | option_oktoberfest | option_summer2 |
    option_riding | option_dragon1 | option_dragon2 | option_dragon3 | option_dragon4 | option_dragon5 |
    option_wugrider | option_madogear;

// The class mounts, one bit each (for --mount-check).
inline constexpr std::uint32_t class_mount_options[]{option_riding,   option_dragon1, option_dragon2,
                                                     option_dragon3,  option_dragon4, option_dragon5,
                                                     option_wugrider, option_madogear};

// rathena EFST_ALL_RIDING (script_constants.hpp; StatusConst.js 613).
inline constexpr std::uint32_t efst_all_riding = 613;

// The class whose body sprite a player of `job` is drawn with: an outfit
// first (not in the union), else its class mount's or union's body, else
// its own; then the all-jobs mount's body over that.
[[nodiscard]] std::uint16_t drawn_job(std::uint16_t job, std::uint32_t option, bool all_riding);

// Outfit bodies (wedding, holidays) hold no weapon, and neither does the
// all-jobs mount (rustnarok-client actor.rs: outfit(), "On the all-jobs
// mount neither the weapon nor its glow is drawn").
[[nodiscard]] bool shows_weapon(std::uint16_t drawn, bool all_riding);

// {class, mounted body} of the all-jobs mount.
[[nodiscard]] std::span<const std::pair<std::uint16_t, std::uint16_t>> all_riding_bodies();

} // namespace client::mount_body
