// plugins: what the player allows, written in the settings file of the program that started this client
// (--plugin-policy FILE, 262 §3). It takes the place of <preferences>.plugins.json, of the question on
// the login screen and of the plugin window: a client that is started to play by itself needs no hand.
#pragma once

#include "game_api/host_api.hpp"

#include <optional>
#include <set>
#include <string>
#include <string_view>

namespace client::plugins {

struct Policy {
    std::string plugin;                // whose permissions these are
    std::string source;                // the file the player writes them in, as the window names it
    std::set<std::string> permissions; // all it may do; one that is not here is not allowed
    game_api::Limits limits;           // unlimited_zeny where the player set none
    bool allow_active = false;         // at the start only: as --plugin-allow-active for this plugin
    bool operator==(const Policy&) const = default;
};

// {"version":1,"plugin":"ro-agent","source":"設定.yaml","permissions":[...],
//  "limits":{"maxPerPurchase":null,"maxTotal":null,"minZenyLeft":0},"allowActive":true}
// null: no limit. allowActive may be left out. Nothing when anything is wrong.
[[nodiscard]] std::optional<Policy> parse_policy(std::string_view text);

} // namespace client::plugins
