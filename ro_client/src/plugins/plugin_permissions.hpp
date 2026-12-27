// plugins: how the permissions of 262 §3 are shown to the player.
#pragma once

#include <string>
#include <string_view>

namespace client::plugins {

// "向 NPC 買東西" for act.shop.buy; the name itself when it is not known.
[[nodiscard]] std::string permission_label(std::string_view name);

// Things that cannot be taken back: zeny or items leave the character, points are spent, a character is
// made, an NPC is answered. The window asks once more before granting one.
[[nodiscard]] bool high_risk(std::string_view name);

[[nodiscard]] inline bool read_only(std::string_view name) { return name.starts_with("read.") || name.starts_with("query."); }

} // namespace client::plugins
