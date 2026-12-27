// plugins: the manifest and the process seam between the host core and the Windows launcher (262 §2, §3).
#pragma once

#include <cstdint>
#include <filesystem>
#include <memory>
#include <string>
#include <vector>

namespace client::plugins {

struct Manifest { // plugin.json, already checked (262 §2)
    std::string id, name, version, entrypoint;
    std::vector<std::string> args, permissions, optional_permissions;
    int protocol_major = 1, protocol_minor = 0;
    std::filesystem::path folder;
};

// What a child or an attached program is given to connect with (266 §1). Never logged, never on a command line.
struct ConnectInfo {
    std::uint16_t port = 0;
    std::string token; // 32 random bytes, single use
    std::string instance_id, plugin_id, client_version, asset_version;
};

class Process {
public:
    virtual ~Process() = default;
    [[nodiscard]] virtual bool alive() const = 0;
    [[nodiscard]] virtual int exit_code() const = 0; // -1 while alive
    virtual void kill() = 0;                         // ends the whole job object
};

class Launcher {
public:
    virtual ~Launcher() = default;
    // Starts the entry point with the connection details on stdin. Null with the reason in error.
    virtual std::unique_ptr<Process> launch(const Manifest& manifest, const ConnectInfo& info, std::string& error) = 0;
};

} // namespace client::plugins
