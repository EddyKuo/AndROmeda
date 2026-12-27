#include "plugins/plugin_process.hpp"

#include "control/control_json.hpp"
#include "plugins/plugin_log.hpp"
#include "plugins/private_file.hpp"

#include <atomic>
#include <ctime>
#include <system_error>
#include <thread>
#include <utility>
#include <vector>

#ifdef _WIN32
#define NOMINMAX
#include <windows.h>
#endif

namespace client::plugins {

std::string connect_line(const ConnectInfo& info) {
    control::Json line;
    line.set("port", int(info.port)).set("token", info.token).set("instanceId", info.instance_id);
    line.set("pluginId", info.plugin_id).set("clientVersion", info.client_version).set("assetVersion", info.asset_version);
    return line.dump() + "\n";
}

std::string command_line(const std::string& program, const std::vector<std::string>& args) {
    // The rules of CommandLineToArgvW: backslashes count only before a quote.
    const auto quoted = [](const std::string& arg) {
        std::string out = "\"";
        std::size_t slashes = 0;
        for (const char c : arg) {
            if (c == '\\') {
                ++slashes;
                continue;
            }
            out.append(c == '"' ? slashes * 2 + 1 : slashes, '\\');
            slashes = 0;
            out += c;
        }
        out.append(slashes * 2, '\\');
        return out + '"';
    };
    auto out = quoted(program);
    for (const auto& arg : args) out += ' ' + quoted(arg);
    return out;
}

#ifdef _WIN32

namespace {

class Handle {
public:
    Handle() = default;
    explicit Handle(HANDLE h) : handle_(h == INVALID_HANDLE_VALUE ? nullptr : h) {}
    ~Handle() { reset(); }
    Handle(Handle&& other) noexcept : handle_(std::exchange(other.handle_, nullptr)) {}
    Handle& operator=(Handle&& other) noexcept {
        if (this != &other) reset(), handle_ = std::exchange(other.handle_, nullptr);
        return *this;
    }
    void reset() {
        if (handle_) CloseHandle(handle_);
        handle_ = nullptr;
    }
    [[nodiscard]] HANDLE get() const { return handle_; }
    [[nodiscard]] HANDLE* out() { return &handle_; }
    explicit operator bool() const { return handle_ != nullptr; }

private:
    HANDLE handle_ = nullptr;
};

std::wstring wide(const std::string& text) { return path_from(text).wstring(); }

std::string last_error(const char* what) { return std::string(what) + "（Windows 錯誤 " + std::to_string(GetLastError()) + "）"; }

class WindowsProcess final : public Process {
public:
    WindowsProcess(Handle process, Handle job, Handle output, std::filesystem::path log, std::string token, std::string heading)
        : process_(std::move(process)), job_(std::move(job)), output_(std::move(output)) {
        reader_ = std::thread([this, log = std::move(log), token = std::move(token), heading = std::move(heading)] {
            read_output(log, token, heading);
        });
    }
    ~WindowsProcess() override {
        kill();
        stopping_ = true;
        // The job is gone, so the pipe normally breaks by itself. Should a handle to its other end live on
        // somewhere, the blocked read is cancelled; again, in case the thread was just about to read.
        const HANDLE thread = reader_.native_handle();
        while (WaitForSingleObject(thread, 10) == WAIT_TIMEOUT) CancelSynchronousIo(thread);
        reader_.join();
    }
    bool alive() const override { return WaitForSingleObject(process_.get(), 0) == WAIT_TIMEOUT; }
    int exit_code() const override {
        DWORD code = 0;
        if (alive() || !GetExitCodeProcess(process_.get(), &code)) return -1;
        return int(code);
    }
    void kill() override { TerminateJobObject(job_.get(), 1); }

private:
    void read_output(const std::filesystem::path& file, const std::string& token, const std::string& heading) {
        RotatingLog log(file);
        Redactor redact({token});
        log.write(heading);
        char piece[4096];
        DWORD got = 0;
        while (!stopping_ && ReadFile(output_.get(), piece, sizeof piece, &got, nullptr) && got) {
            log.write(redact.feed({piece, got}));
        }
        log.write(redact.finish());
    }

    Handle process_, job_, output_;
    std::atomic<bool> stopping_{false};
    std::thread reader_;
};

class WindowsLauncher final : public Launcher {
public:
    explicit WindowsLauncher(std::filesystem::path log_folder) : log_folder_(std::move(log_folder)) {}

    std::unique_ptr<Process> launch(const Manifest& manifest, const ConnectInfo& info, std::string& error) override {
        // One end of each pipe is for the child; the other is not inheritable.
        SECURITY_ATTRIBUTES inherit{sizeof inherit, nullptr, TRUE};
        Handle in_read, in_write, out_read, out_write;
        const auto line = connect_line(info);
        if (!CreatePipe(in_read.out(), in_write.out(), &inherit, DWORD(line.size() + 1024)) ||
            !CreatePipe(out_read.out(), out_write.out(), &inherit, 64 * 1024) ||
            !SetHandleInformation(in_write.get(), HANDLE_FLAG_INHERIT, 0) ||
            !SetHandleInformation(out_read.get(), HANDLE_FLAG_INHERIT, 0)) {
            error = last_error("無法建立管道");
            return nullptr;
        }
        Handle job(CreateJobObjectW(nullptr, nullptr));
        JOBOBJECT_EXTENDED_LIMIT_INFORMATION limits{};
        limits.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
        if (!job || !SetInformationJobObject(job.get(), JobObjectExtendedLimitInformation, &limits, sizeof limits)) {
            error = last_error("無法建立工作物件");
            return nullptr;
        }

        // The child inherits exactly these two handles and is born inside the job.
        HANDLE handles[]{in_read.get(), out_write.get()};
        HANDLE jobs[]{job.get()};
        SIZE_T bytes = 0;
        InitializeProcThreadAttributeList(nullptr, 2, 0, &bytes);
        std::vector<unsigned char> storage(bytes);
        const auto list = reinterpret_cast<LPPROC_THREAD_ATTRIBUTE_LIST>(storage.data());
        if (!InitializeProcThreadAttributeList(list, 2, 0, &bytes)) {
            error = last_error("無法準備程序屬性");
            return nullptr;
        }
        const bool ready = UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_HANDLE_LIST, handles, sizeof handles, nullptr, nullptr) &&
                           UpdateProcThreadAttribute(list, 0, PROC_THREAD_ATTRIBUTE_JOB_LIST, jobs, sizeof jobs, nullptr, nullptr);
        STARTUPINFOEXW startup{};
        startup.StartupInfo.cb = sizeof startup;
        startup.StartupInfo.dwFlags = STARTF_USESTDHANDLES;
        startup.StartupInfo.hStdInput = in_read.get();
        startup.StartupInfo.hStdOutput = startup.StartupInfo.hStdError = out_write.get();
        startup.lpAttributeList = list;

        std::error_code code;
        const auto folder = std::filesystem::absolute(manifest.folder, code);
        const auto program = (folder / path_from(manifest.entrypoint)).make_preferred();
        auto command = wide(command_line(path_utf8(program), manifest.args)); // CreateProcessW may write into it
        PROCESS_INFORMATION started{};
        const bool ok = ready && CreateProcessW(program.c_str(), command.data(), nullptr, nullptr, TRUE,
                                                CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT | EXTENDED_STARTUPINFO_PRESENT,
                                                nullptr, folder.c_str(), &startup.StartupInfo, &started);
        if (!ok) error = last_error("無法啟動外掛程式");
        DeleteProcThreadAttributeList(list);
        if (!ok) return nullptr;
        Handle process(started.hProcess), thread(started.hThread);
        in_read.reset(), out_write.reset(); // the child's copies are the only ones left

        // Fits the pipe's buffer, so this never waits for the child.
        DWORD written = 0;
        const bool told = WriteFile(in_write.get(), line.data(), DWORD(line.size()), &written, nullptr) && written == line.size();
        in_write.reset(); // end of input
        if (!told) {
            error = last_error("無法把連線資訊交給外掛程式");
            TerminateJobObject(job.get(), 1);
            return nullptr;
        }
        char when[32]{};
        const auto now = std::time(nullptr);
        std::tm local{};
        localtime_s(&local, &now);
        std::strftime(when, sizeof when, "%Y-%m-%d %H:%M:%S", &local);
        return std::make_unique<WindowsProcess>(
            std::move(process), std::move(job), std::move(out_read),
            log_folder_.empty() ? std::filesystem::path{} : log_folder_ / (manifest.id + ".log"), info.token,
            std::string("--- ") + when + " " + manifest.id + " " + manifest.version + "\n");
    }

private:
    std::filesystem::path log_folder_;
};

} // namespace

std::unique_ptr<Launcher> make_launcher(std::filesystem::path log_folder) {
    return std::make_unique<WindowsLauncher>(std::move(log_folder));
}

#else

namespace {
// Only Windows is built and tested; elsewhere a plugin can still attach.
class NoLauncher final : public Launcher {
public:
    std::unique_ptr<Process> launch(const Manifest&, const ConnectInfo&, std::string& error) override {
        error = "這個作業系統還不能啟動外掛，請改用附掛";
        return nullptr;
    }
};
} // namespace

std::unique_ptr<Launcher> make_launcher(std::filesystem::path) { return std::make_unique<NoLauncher>(); }

#endif

} // namespace client::plugins
