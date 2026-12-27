// plugins: what a plugin prints (stdout, stderr) kept in a few size-limited files, with its secrets blanked.
#pragma once

#include <cstddef>
#include <cstdio>
#include <filesystem>
#include <string>
#include <string_view>
#include <vector>

namespace client::plugins {

// Replaces every secret in a stream that arrives in pieces, also one cut across two pieces.
class Redactor {
public:
    explicit Redactor(std::vector<std::string> secrets);
    // The text that is safe to write now. What could be the start of a secret waits for the next piece.
    [[nodiscard]] std::string feed(std::string_view piece);
    [[nodiscard]] std::string finish();

private:
    [[nodiscard]] std::string blank(std::string text) const;
    std::vector<std::string> secrets_;
    std::string held_;
};

// file, file.1, file.2 ...: when file would pass max_bytes it becomes file.1 and the oldest goes.
class RotatingLog {
public:
    // An empty path writes nowhere (--no-prefs: no files).
    RotatingLog(std::filesystem::path file, std::size_t max_bytes = 1024 * 1024, int keep = 3);
    ~RotatingLog();
    RotatingLog(const RotatingLog&) = delete;
    RotatingLog& operator=(const RotatingLog&) = delete;
    void write(std::string_view text);

private:
    bool open();
    void close();
    void rotate();
    std::filesystem::path file_;
    std::size_t max_bytes_, size_ = 0;
    int keep_;
    std::FILE* out_ = nullptr;
    bool failed_ = false;
};

} // namespace client::plugins
