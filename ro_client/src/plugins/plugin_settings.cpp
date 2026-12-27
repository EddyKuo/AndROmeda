#include "plugins/plugin_settings.hpp"

#include "plugins/plugin_manifest.hpp"
#include "plugins/private_file.hpp"

#include <iostream>

namespace client::plugins {

using control::Json;

namespace {
constexpr std::size_t max_file = 256 * 1024;
constexpr std::size_t max_spent = 4096; // one per plugin and character
constexpr double max_zeny = double(game_api::unlimited_zeny);

bool read_zeny(const Json& number, std::int64_t& out) {
    const double n = number.as_number(-1);
    if (!number.is_number() || !(n >= 0) || n > max_zeny || n != double(std::int64_t(n))) return false;
    out = std::int64_t(n);
    return true;
}

} // namespace

std::string settings_text(const HostSettings& settings) {
    Json granted{Json::Object{}};
    for (const auto& [id, names] : settings.granted) {
        Json list{Json::Array{}};
        for (const auto& name : names) list.push(name);
        granted.set(id, list);
    }
    Json limits;
    limits.set("maxPerPurchase", double(settings.limits.max_per_purchase));
    limits.set("maxTotal", double(settings.limits.max_total));
    limits.set("minZenyLeft", double(settings.limits.min_zeny_left));
    Json spent{Json::Object{}};
    for (const auto& [key, zeny] : settings.spent) spent.set(key, double(zeny));
    Json out;
    out.set("version", 1).set("granted", granted).set("limits", limits).set("spent", spent);
    return out.dump() + "\n";
}

std::optional<HostSettings> parse_settings(std::string_view text) {
    const auto json = Json::parse(text);
    if (!json || (*json)["version"].as_number() != 1) return std::nullopt;
    const auto& granted = (*json)["granted"];
    const auto& limits = (*json)["limits"];
    const auto& spent = (*json)["spent"];
    if (!granted.is_object() || !limits.is_object() || !spent.is_object() || spent.as_object().size() > max_spent) return std::nullopt;
    HostSettings out;
    for (const auto& [id, names] : granted.as_object()) {
        if (!valid_plugin_id(id) || !names.is_array()) return std::nullopt;
        auto& set = out.granted[id];
        for (const auto& name : names.as_array()) {
            if (!name.is_string()) return std::nullopt;
            if (is_known_permission(name.as_string())) set.insert(name.as_string()); // one a newer client knew: dropped
        }
    }
    if (!read_zeny(limits["maxPerPurchase"], out.limits.max_per_purchase) || !read_zeny(limits["maxTotal"], out.limits.max_total) ||
        !read_zeny(limits["minZenyLeft"], out.limits.min_zeny_left)) {
        return std::nullopt;
    }
    for (const auto& [key, zeny] : spent.as_object()) {
        if (!read_zeny(zeny, out.spent[key])) return std::nullopt;
    }
    return out;
}

HostSettings merge_settings(HostSettings file, const HostSettings& before, const HostSettings& after) {
    static const std::set<std::string> none;
    const auto names_of = [](const HostSettings& s, const std::string& id) -> const std::set<std::string>& {
        const auto it = s.granted.find(id);
        return it == s.granted.end() ? none : it->second;
    };
    const auto spent_of = [](const HostSettings& s, const std::string& key) {
        const auto it = s.spent.find(key);
        return it == s.spent.end() ? std::int64_t(0) : it->second;
    };
    for (const auto* side : {&before, &after}) {
        for (const auto& [id, names] : side->granted) {
            for (const auto& name : names) {
                const bool was = names_of(before, id).contains(name), is = names_of(after, id).contains(name);
                if (is && !was) file.granted[id].insert(name);
                if (was && !is) file.granted[id].erase(name);
            }
        }
        for (const auto& [key, zeny] : side->spent) {
            if (side == &after && before.spent.contains(key)) continue; // done with the other side
            const auto now = spent_of(file, key) + spent_of(after, key) - spent_of(before, key);
            if (now > 0) file.spent[key] = now;
            else file.spent.erase(key);
        }
    }
    if (before.limits != after.limits) file.limits = after.limits;
    return file;
}

HostSettings SettingsFile::load() {
    std::error_code error;
    before_ = {};
    if (file_.empty() || !std::filesystem::exists(file_, error)) return {};
    const auto text = read_small_file(file_, max_file);
    if (auto settings = text ? parse_settings(*text) : std::nullopt) return before_ = *settings;
    std::cerr << "plugins: " << path_utf8(file_) << " is damaged; nothing is allowed until the player allows it again\n";
    return {};
}

void SettingsFile::save(const HostSettings& settings) {
    if (file_.empty()) return;
    std::string error;
    const auto text = read_small_file(file_, max_file);
    const auto now = text ? parse_settings(*text) : std::nullopt;
    const auto merged = now ? merge_settings(*now, before_, settings) : settings;
    if (text && !now) {
        // Perhaps a newer client's (its player went back to this one): what it holds is not lost.
        auto aside = file_;
        aside += ".unreadable";
        std::error_code ignored;
        std::filesystem::copy_file(file_, aside, std::filesystem::copy_options::overwrite_existing, ignored);
    }
    if (write_atomically(file_, settings_text(merged), false, &error)) {
        before_ = settings; // else the next save() tries these changes again
        return;
    }
    std::cerr << "plugins: " << path_utf8(file_) << ": " << error << '\n';
}

} // namespace client::plugins
