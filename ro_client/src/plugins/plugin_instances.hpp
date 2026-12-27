// plugins: how a program started outside finds this client (262 §2 modes 2 and 3).
//
// <root>/runtime/instances/<pid>.json says which client this is (no secret in it), and the connection
// file holds port and token for one attach. Both may be read by this Windows user only and go away
// with the client; what a crashed client left behind is removed by the next one.
#pragma once

#include "plugins/plugin_host.hpp"

#include <cstdint>
#include <filesystem>
#include <functional>
#include <optional>
#include <string>
#include <vector>

namespace client::plugins {

struct InstanceInfo { // empty: not known (written as null)
    std::string server, character, job, map;
    std::optional<int> level;
    bool operator==(const InstanceInfo&) const = default;
};

class InstanceFiles final : public HostFiles {
public:
    // folder: where <pid>.json goes, empty for none (--no-prefs). connection: --plugin-attach FILE, or
    // empty for <folder>/<pid>.connect.
    InstanceFiles(std::filesystem::path folder, std::filesystem::path connection, std::string tag, std::string instance_id);
    ~InstanceFiles() override; // removes what it wrote
    InstanceFiles(const InstanceFiles&) = delete;
    InstanceFiles& operator=(const InstanceFiles&) = delete;

    // Writes the connection file for the next attach; false with the reason when it cannot.
    bool offer(const ConnectInfo& info, std::string& error) override;
    // Taken, or no longer allowed: the connection file goes.
    void withdraw() override;
    // The player said no on the login screen: {"refused":true} in the connection file of --plugin-attach,
    // so that the program waiting for it can stop waiting.
    void refuse(const std::string& plugin_id);
    void set_attached(bool attached);
    // The plugins that this client started itself and that run now: "ownPlugins" in the instance file.
    void set_own(std::vector<std::string> ids);
    // <pid>.attach: a program started outside asks to be let in as the plugin it names ({"plugin":ID}). Each
    // request is given once and its file removed; whether to follow it is the caller's to decide.
    [[nodiscard]] std::optional<std::string> take_request();
    // --plugin-ipc-file: also remove the folder of the connection file at the end, if it is empty then.
    void remove_folder_at_end() { remove_folder_ = true; }
    // Writes <pid>.json when something changed, at most twice a second.
    void update(const InstanceInfo& info, double now_ms);

    [[nodiscard]] const std::filesystem::path& instance_file() const { return instance_; }
    [[nodiscard]] const std::filesystem::path& connection_file() const { return connection_; }

private:
    void write(double now_ms);
    std::filesystem::path instance_, connection_, request_;
    std::string tag_, instance_id_;
    std::vector<std::string> own_;
    InstanceInfo info_;
    bool offered_ = false, attached_ = false, dirty_ = true, wrote_instance_ = false, wrote_connection_ = false, remove_folder_ = false;
    double next_ms_ = 0;
};

// Whether a client with this process id runs; the default asks the system and also compares the program's name.
using ClientAlive = std::function<bool(std::uint32_t pid)>;
[[nodiscard]] bool client_alive(std::uint32_t pid);
// Removes <pid>.json, <pid>.connect, <pid>.attach and their .tmp files of clients that are gone. Other files are left alone.
int remove_stale_instances(const std::filesystem::path& folder, const ClientAlive& alive = client_alive);

[[nodiscard]] std::uint32_t own_pid();

} // namespace client::plugins
