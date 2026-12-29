#pragma once

// What a thing is called when no table has a name for it. In one place, so that
// a window never shows a code word such as "item 501" to the player.

#include <cstdint>
#include <string>

namespace fallback_names {

[[nodiscard]] inline std::string item(std::uint32_t id) { return "物品 " + std::to_string(id); }
[[nodiscard]] inline std::string skill(std::uint32_t id) { return "技能 " + std::to_string(id); }
[[nodiscard]] inline std::string job(std::uint32_t id) { return "職業 " + std::to_string(id); }
// A row of msgstringtable the client's own copy does not have.
[[nodiscard]] inline std::string message(std::size_t id) { return "系統訊息 " + std::to_string(id); }

} // namespace fallback_names
