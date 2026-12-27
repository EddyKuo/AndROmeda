// plugins: what the player allowed, kept by the host in a file of its own (262 §3, 266 §7) apart from the
// preferences. A file that is damaged in any way counts as nothing allowed and nothing to spend; before it is written
// over, a copy is kept beside it (".unreadable").
#pragma once

#include "plugins/plugin_host.hpp"

#include <filesystem>
#include <optional>
#include <string>
#include <string_view>

namespace client::plugins {

[[nodiscard]] std::string settings_text(const HostSettings& settings);
[[nodiscard]] std::optional<HostSettings> parse_settings(std::string_view text);
// What changed from before to after, done to file, which another client may have written meanwhile.
[[nodiscard]] HostSettings merge_settings(HostSettings file, const HostSettings& before, const HostSettings& after);

class SettingsFile final : public SettingsStore {
public:
    // An empty path keeps nothing (--no-prefs). Several clients use one file: save() reads it again and writes
    // only what this client changed since its load() or last save() into it.
    explicit SettingsFile(std::filesystem::path file) : file_(std::move(file)) {}
    HostSettings load() override;
    void save(const HostSettings& settings) override;
    [[nodiscard]] const std::filesystem::path& file() const { return file_; }

private:
    std::filesystem::path file_;
    HostSettings before_; // as this client last read or wrote it
};

} // namespace client::plugins
