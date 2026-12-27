#include "plugins/private_file.hpp"

#include <chrono>
#include <fstream>
#include <system_error>
#include <thread>

#ifdef _WIN32
#define NOMINMAX
#include <windows.h>
#include <sddl.h>
#else
#include <sys/stat.h>
#include <unistd.h>
#endif

namespace client::plugins {

namespace fs = std::filesystem;

std::string path_utf8(const fs::path& path) {
    const auto text = path.u8string();
    return {text.begin(), text.end()};
}

fs::path path_from(std::string_view utf8) {
    return {std::u8string(reinterpret_cast<const char8_t*>(utf8.data()), utf8.size())};
}

namespace {

void remove_quietly(const fs::path& file) {
    std::error_code ignored;
    fs::remove(file, ignored);
}

#ifdef _WIN32

// A security descriptor that allows the user of this process and nobody else ("P": nothing inherited).
PSECURITY_DESCRIPTOR my_descriptor() {
    HANDLE token = nullptr;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &token)) return nullptr;
    alignas(TOKEN_USER) unsigned char buffer[sizeof(TOKEN_USER) + SECURITY_MAX_SID_SIZE];
    DWORD size = 0;
    PSECURITY_DESCRIPTOR out = nullptr;
    if (GetTokenInformation(token, TokenUser, buffer, sizeof buffer, &size)) {
        LPWSTR sid = nullptr;
        if (ConvertSidToStringSidW(reinterpret_cast<TOKEN_USER*>(buffer)->User.Sid, &sid)) {
            const std::wstring sddl = std::wstring(L"D:P(A;;FA;;;") + sid + L")";
            ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl.c_str(), SDDL_REVISION_1, &out, nullptr);
            LocalFree(sid);
        }
    }
    CloseHandle(token);
    return out;
}

std::string windows_error(const char* what) { return std::string(what) + "（Windows 錯誤 " + std::to_string(GetLastError()) + "）"; }

#endif

} // namespace

bool write_atomically(const fs::path& file, std::string_view text, bool only_me, std::string* error) {
    const auto fail = [&](std::string why) {
        if (error) *error = std::move(why);
        return false;
    };
    std::error_code code;
    if (file.has_parent_path()) fs::create_directories(file.parent_path(), code);
    auto temporary = file;
#ifdef _WIN32
    // The process id keeps two clients that share the folder from writing the same temporary file.
    temporary += L"." + std::to_wstring(GetCurrentProcessId()) + L".tmp";
    SECURITY_ATTRIBUTES attributes{sizeof attributes, nullptr, FALSE};
    if (only_me && !(attributes.lpSecurityDescriptor = my_descriptor())) return fail(windows_error("無法限制檔案權限"));
    remove_quietly(temporary); // CREATE_NEW below: an old file would keep its own permissions
    const HANDLE handle = CreateFileW(temporary.c_str(), GENERIC_WRITE, 0, only_me ? &attributes : nullptr, CREATE_NEW,
                                      FILE_ATTRIBUTE_NORMAL, nullptr);
    if (attributes.lpSecurityDescriptor) LocalFree(attributes.lpSecurityDescriptor);
    if (handle == INVALID_HANDLE_VALUE) return fail(windows_error("無法寫入檔案"));
    DWORD written = 0;
    const bool ok = WriteFile(handle, text.data(), DWORD(text.size()), &written, nullptr) && written == text.size() &&
                    FlushFileBuffers(handle);
    const auto why = ok ? std::string{} : windows_error("無法寫入檔案");
    CloseHandle(handle);
    if (!ok) {
        remove_quietly(temporary);
        return fail(why);
    }
    // A reader that has the old file open (Python opens without delete sharing) blocks the
    // replacement for the moment it reads; a few short tries get past it.
    for (int tries = 0;; ++tries) {
        if (MoveFileExW(temporary.c_str(), file.c_str(), MOVEFILE_REPLACE_EXISTING)) return true;
        if (tries == 4) break;
        Sleep(2);
    }
    const auto reason = windows_error("無法取代檔案");
    remove_quietly(temporary);
    return fail(reason);
#else
    temporary += "." + std::to_string(getpid()) + ".tmp";
    remove_quietly(temporary);
    const auto old_mask = umask(only_me ? 0077 : 0022);
    {
        std::ofstream out(temporary, std::ios::binary | std::ios::trunc);
        out << text;
        out.close();
        umask(old_mask);
        if (!out) {
            remove_quietly(temporary);
            return fail("無法寫入檔案");
        }
    }
    fs::rename(temporary, file, code);
    if (!code) return true;
    remove_quietly(temporary);
    return fail("無法取代檔案");
#endif
}

bool remove_file(const fs::path& file) {
    for (int wait = 2;; wait *= 2) {
        std::error_code error;
        fs::remove(file, error);
        if (!error) return true;
        if (wait > 128) return false;
        std::this_thread::sleep_for(std::chrono::milliseconds(wait));
    }
}

std::optional<std::string> read_small_file(const fs::path& file, std::size_t limit) {
    std::error_code code;
    if (!fs::is_regular_file(file, code)) return std::nullopt;
    std::ifstream in(file, std::ios::binary);
    if (!in) return std::nullopt;
    std::string text(limit + 1, '\0');
    in.read(text.data(), std::streamsize(text.size()));
    text.resize(std::size_t(in.gcount()));
    if (text.size() > limit) return std::nullopt;
    return text;
}

} // namespace client::plugins
