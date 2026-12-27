// game_api: the args of action.submit (266 §15). A key that is not listed, a missing one or one of the wrong
// type is InvalidParams, so a limit the host does not know can never be dropped silently. Pure logic.
#pragma once

#include "game_api/game_port.hpp"

#include <cstdint>
#include <string>
#include <vector>

namespace client::game_api {

// Every action kind this client carries out.
[[nodiscard]] const std::vector<std::string>& action_kinds();
// Empty when the args fit the kind; else "Unsupported: ..." or "InvalidParams: ...".
[[nodiscard]] std::string args_error(const std::string& kind, const Json& args);

// For args that passed args_error().
[[nodiscard]] std::int64_t integer(const Json& args, const char* key, std::int64_t missing = 0);
[[nodiscard]] const std::string& text(const Json& args, const char* key);

} // namespace client::game_api
