#include "plugins/plugin_policy.hpp"

#include "control/control_json.hpp"
#include "plugins/plugin_manifest.hpp"

namespace client::plugins {

using control::Json;

namespace {

bool read_zeny(const Json& number, bool may_be_open, std::int64_t& out) {
    if (may_be_open && number.is_null()) {
        out = game_api::unlimited_zeny;
        return true;
    }
    const double n = number.as_number(-1);
    if (!number.is_number() || !(n >= 0) || n > double(game_api::unlimited_zeny) || n != double(std::int64_t(n))) return false;
    out = std::int64_t(n);
    return true;
}

} // namespace

std::optional<Policy> parse_policy(std::string_view text) {
    const auto json = Json::parse(text);
    if (!json || (*json)["version"].as_number() != 1) return std::nullopt;
    const auto& limits = (*json)["limits"];
    const auto& names = (*json)["permissions"];
    Policy out;
    out.plugin = (*json)["plugin"].as_string();
    out.source = (*json)["source"].as_string();
    // A limit that is left out is a mistake, not "no limit".
    if (!valid_plugin_id(out.plugin) || out.source.empty() || !names.is_array() || !limits.is_object() || !limits.has("maxPerPurchase") ||
        !limits.has("maxTotal") || !read_zeny(limits["maxPerPurchase"], true, out.limits.max_per_purchase) ||
        !read_zeny(limits["maxTotal"], true, out.limits.max_total) || !read_zeny(limits["minZenyLeft"], false, out.limits.min_zeny_left)) {
        return std::nullopt;
    }
    if (const auto& active = (*json)["allowActive"]; !active.is_null()) {
        if (!active.is_bool()) return std::nullopt;
        out.allow_active = active.as_bool();
    }
    for (const auto& name : names.as_array()) {
        if (!name.is_string()) return std::nullopt;
        if (is_known_permission(name.as_string())) out.permissions.insert(name.as_string());
    }
    return out;
}

} // namespace client::plugins
