#include "plugins/plugin_instances.hpp"

#include "control/control_json.hpp"
#include "plugins/plugin_process.hpp"
#include "plugins/private_file.hpp"

#include <algorithm>
#include <cctype>
#include <chrono>
#include <iostream>
#include <system_error>
#include <vector>

#ifdef _WIN32
#define NOMINMAX
#include <windows.h>
#else
#include <csignal>
#include <unistd.h>
#endif

namespace client::plugins {

namespace fs = std::filesystem;
using control::Json;

std::uint32_t own_pid() {
#ifdef _WIN32
    return std::uint32_t(GetCurrentProcessId());
#else
    return std::uint32_t(getpid());
#endif
}

InstanceFiles::InstanceFiles(fs::path folder, fs::path connection, std::string tag, std::string instance_id)
    : connection_(std::move(connection)), tag_(std::move(tag)), instance_id_(std::move(instance_id)) {
    const auto pid = std::to_string(own_pid());
    if (!folder.empty()) instance_ = folder / (pid + ".json"), request_ = folder / (pid + ".attach");
    if (connection_.empty() && !folder.empty()) connection_ = folder / (pid + ".connect");
    std::error_code error;
    if (!connection_.empty()) connection_ = fs::absolute(connection_, error);
}

InstanceFiles::~InstanceFiles() {
    // One that cannot be removed names a client that is gone; the next client clears it away.
    if (wrote_connection_) remove_file(connection_);
    if (wrote_instance_) remove_file(instance_);
    std::error_code none;
    if (!request_.empty()) fs::remove(request_, none);
    std::error_code not_empty;
    if (remove_folder_ && connection_.has_parent_path()) fs::remove(connection_.parent_path(), not_empty);
}

bool InstanceFiles::offer(const ConnectInfo& info, std::string& error) {
    if (connection_.empty()) {
        error = "沒有可以寫連線檔的位置（--no-prefs）";
        return false;
    }
    if (!write_atomically(connection_, connect_line(info), true, &error)) return false;
    wrote_connection_ = offered_ = dirty_ = true;
    return true;
}

void InstanceFiles::withdraw() {
    if (wrote_connection_) wrote_connection_ = !remove_file(connection_); // a used token in a file that stays is worthless
    if (offered_) offered_ = false, dirty_ = true;
}

void InstanceFiles::refuse(const std::string& plugin_id) {
    withdraw();
    if (connection_.empty()) return;
    Json out;
    out.set("refused", true).set("pluginId", plugin_id);
    std::string error;
    if (write_atomically(connection_, out.dump() + "\n", true, &error)) wrote_connection_ = true;
    else std::cerr << "plugins: " << path_utf8(connection_) << ": " << error << '\n';
}

void InstanceFiles::set_attached(bool attached) {
    if (attached != attached_) attached_ = attached, dirty_ = true;
}

void InstanceFiles::set_own(std::vector<std::string> ids) {
    if (ids != own_) own_ = std::move(ids), dirty_ = true;
}

std::optional<std::string> InstanceFiles::take_request() {
    std::error_code error;
    if (request_.empty() || !fs::is_regular_file(request_, error)) return std::nullopt;
    const auto text = read_small_file(request_, 1024);
    if (!text || !remove_file(request_)) return std::nullopt; // still being written, or held by a virus scanner: next time
    const auto json = Json::parse(*text);
    const auto id = json ? (*json)["plugin"].as_string() : std::string{};
    return id.empty() ? std::nullopt : std::optional(id);
}

void InstanceFiles::update(const InstanceInfo& info, double now_ms) {
    if (instance_.empty()) return;
    if (info != info_) info_ = info, dirty_ = true;
    if (dirty_ && now_ms >= next_ms_) write(now_ms);
}

void InstanceFiles::write(double now_ms) {
    next_ms_ = now_ms + 500;
    const auto text = [](const std::string& s) { return s.empty() ? Json() : Json(s); };
    Json out;
    out.set("hostPid", own_pid()).set("instanceId", instance_id_).set("instanceTag", text(tag_));
    out.set("server", text(info_.server)).set("characterName", text(info_.character)).set("job", text(info_.job));
    out.set("level", info_.level ? Json(*info_.level) : Json()).set("map", text(info_.map)).set("attached", attached_);
    Json own = Json(Json::Array{});
    for (const auto& id : own_) own.push(id);
    out.set("ownPlugins", own);
    out.set("connectFile", offered_ ? Json(path_utf8(connection_)) : Json());
    out.set("updatedAtMs", double(std::chrono::duration_cast<std::chrono::milliseconds>(
                                      std::chrono::system_clock::now().time_since_epoch()).count()));
    std::string error;
    if (write_atomically(instance_, out.dump() + "\n", true, &error)) {
        dirty_ = false, wrote_instance_ = true;
    } else { // tried again later
        next_ms_ = now_ms + 5000;
        std::cerr << "plugins: " << path_utf8(instance_) << ": " << error << '\n';
    }
}

bool client_alive(std::uint32_t pid) {
    if (pid == own_pid()) return true;
#ifdef _WIN32
    const HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE, FALSE, pid);
    if (!process) return GetLastError() == ERROR_ACCESS_DENIED; // somebody's process: leave the file
    bool alive = WaitForSingleObject(process, 0) == WAIT_TIMEOUT;
    if (alive) { // Windows reuses process ids: another program with this one is not the client
        std::wstring theirs(32768, L'\0'), ours(32768, L'\0');
        DWORD n = DWORD(theirs.size());
        if (QueryFullProcessImageNameW(process, 0, theirs.data(), &n)) {
            theirs.resize(n);
            ours.resize(GetModuleFileNameW(nullptr, ours.data(), DWORD(ours.size())));
            alive = CompareStringOrdinal(fs::path(theirs).filename().c_str(), -1, fs::path(ours).filename().c_str(), -1, TRUE) == CSTR_EQUAL;
        }
    }
    CloseHandle(process);
    return alive;
#else
    return kill(pid_t(pid), 0) == 0 || errno == EPERM;
#endif
}

int remove_stale_instances(const fs::path& folder, const ClientAlive& alive) {
    std::vector<fs::path> dead;
    std::error_code error;
    for (fs::directory_iterator it(folder, error), end; !error && it != end; it.increment(error)) {
        const auto name = path_utf8(it->path().filename());
        const auto digits = std::size_t(std::ranges::find_if_not(name, [](unsigned char c) { return std::isdigit(c); }) - name.begin());
        const auto tail = name.substr(digits);
        const bool ours = tail == ".json" || tail == ".connect" || tail == ".attach" || ((tail.starts_with(".json.") || tail.starts_with(".connect.") || tail.starts_with(".attach.")) && tail.ends_with(".tmp"));
        std::error_code ignored;
        if (!ours || digits == 0 || digits > 10 || it->is_symlink(ignored) || !it->is_regular_file(ignored)) continue;
        const auto pid = std::stoull(name.substr(0, digits));
        if (pid <= 0xffffffffull && !alive(std::uint32_t(pid))) dead.push_back(it->path());
    }
    int removed = 0;
    for (const auto& file : dead) {
        std::error_code ignored;
        removed += fs::remove(file, ignored) ? 1 : 0;
    }
    return removed;
}

} // namespace client::plugins
