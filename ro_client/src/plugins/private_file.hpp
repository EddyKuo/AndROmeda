// plugins: small files of this user. write_atomically() replaces a file whole or not at all;
// with only_me nobody but the current Windows user may open it (connection files with a token).
#pragma once

#include <filesystem>
#include <optional>
#include <string>
#include <string_view>

namespace client::plugins {

[[nodiscard]] std::string path_utf8(const std::filesystem::path& path);
[[nodiscard]] std::filesystem::path path_from(std::string_view utf8);

// Creates the folder when needed. False with the reason in *error.
bool write_atomically(const std::filesystem::path& file, std::string_view text, bool only_me, std::string* error);
// The whole file, or nothing when it is missing, unreadable or longer than limit.
[[nodiscard]] std::optional<std::string> read_small_file(const std::filesystem::path& file, std::size_t limit);

// True when the file is gone. On Windows a virus scanner or a reader may hold it for a moment, so this tries
// again for a quarter of a second.
bool remove_file(const std::filesystem::path& file);

} // namespace client::plugins
