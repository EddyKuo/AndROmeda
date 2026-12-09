#pragma once

#include <filesystem>
#include <string>
#include <string_view>
#include <vector>

#ifdef _WIN32
#ifndef NOMINMAX
#define NOMINMAX
#endif
#ifndef WIN32_LEAN_AND_MEAN
#define WIN32_LEAN_AND_MEAN
#endif
#include <windows.h>
#include <shellapi.h>
#include <memory>
#include <stdexcept>
#endif

namespace ro_tools {

// Command-line arguments as UTF-8. On Windows argv arrives in the ANSI code page
// (for example CP950), which cannot carry Hangul archive paths, so the UTF-16
// command line is converted instead.
inline std::vector<std::string> utf8_arguments(int argc, char** argv) {
#ifdef _WIN32
    static_cast<void>(argc);
    static_cast<void>(argv);
    int count = 0;
    std::unique_ptr<LPWSTR, decltype(&LocalFree)> wide(CommandLineToArgvW(GetCommandLineW(), &count),
                                                        &LocalFree);
    if (!wide) throw std::runtime_error("CommandLineToArgvW failed");
    std::vector<std::string> result;
    for (int i = 0; i < count; ++i) {
        const auto* text = wide.get()[i];
        const int size = WideCharToMultiByte(CP_UTF8, 0, text, -1, nullptr, 0, nullptr, nullptr);
        if (size <= 0) throw std::runtime_error("Cannot convert argument to UTF-8");
        std::string value(static_cast<std::size_t>(size), '\0');
        WideCharToMultiByte(CP_UTF8, 0, text, -1, value.data(), size, nullptr, nullptr);
        value.pop_back(); // terminating NUL
        result.push_back(std::move(value));
    }
    return result;
#else
    return {argv, argv + argc};
#endif
}

inline std::filesystem::path utf8_path(std::string_view path) {
    return std::filesystem::path(std::u8string_view(reinterpret_cast<const char8_t*>(path.data()), path.size()));
}

} // namespace ro_tools
