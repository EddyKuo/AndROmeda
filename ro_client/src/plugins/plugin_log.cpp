#include "plugins/plugin_log.hpp"

#include <algorithm>
#include <cstdio>
#include <system_error>
#include <utility>
#ifdef _WIN32
#include <share.h>
#endif

namespace client::plugins {

namespace fs = std::filesystem;

Redactor::Redactor(std::vector<std::string> secrets) : secrets_(std::move(secrets)) {
    std::erase_if(secrets_, [](const std::string& s) { return s.empty(); });
}

std::string Redactor::blank(std::string text) const {
    for (const auto& secret : secrets_) {
        for (std::size_t at = 0; (at = text.find(secret, at)) != std::string::npos;) {
            text.replace(at, secret.size(), "<hidden>");
            at += 8;
        }
    }
    return text;
}

std::string Redactor::feed(std::string_view piece) {
    held_ += piece;
    held_ = blank(std::move(held_));
    // The longest tail that is the beginning of a secret stays back.
    std::size_t keep = 0;
    for (const auto& secret : secrets_) {
        for (std::size_t n = std::min(secret.size() - 1, held_.size()); n > keep; --n) {
            if (held_.ends_with(std::string_view(secret).substr(0, n))) keep = n;
        }
    }
    auto out = held_.substr(0, held_.size() - keep);
    held_.erase(0, held_.size() - keep);
    return out;
}

std::string Redactor::finish() { return std::exchange(held_, {}); }

RotatingLog::RotatingLog(fs::path file, std::size_t max_bytes, int keep)
    : file_(std::move(file)), max_bytes_(max_bytes), keep_(std::max(keep, 1)) {}

RotatingLog::~RotatingLog() { close(); }

void RotatingLog::close() {
    if (out_) std::fclose(out_);
    out_ = nullptr;
}

bool RotatingLog::open() {
    if (out_) return true;
    if (file_.empty() || failed_) return false;
    std::error_code error;
    if (file_.has_parent_path()) fs::create_directories(file_.parent_path(), error);
#ifdef _WIN32
    out_ = _wfsopen(file_.c_str(), L"ab", _SH_DENYWR); // the player may read it while it is written
#else
    out_ = std::fopen(file_.c_str(), "ab");
#endif
    if (!out_) {
        failed_ = true; // a second client writes this file, or the disk refuses: the plugin runs without a log
        return false;
    }
    const auto size = fs::file_size(file_, error);
    size_ = error ? 0 : std::size_t(size);
    return true;
}

void RotatingLog::rotate() {
    close();
    std::error_code error;
    const auto numbered = [&](int n) {
        auto name = file_;
        name += "." + std::to_string(n);
        return name;
    };
    if (keep_ == 1) {
        fs::remove(file_, error);
    } else {
        fs::remove(numbered(keep_ - 1), error);
        for (int n = keep_ - 2; n >= 1; --n) fs::rename(numbered(n), numbered(n + 1), error);
        fs::rename(file_, numbered(1), error);
    }
    if (fs::exists(file_, error)) fs::resize_file(file_, 0, error); // somebody holds it: never grow past the limit
}

void RotatingLog::write(std::string_view text) {
    while (!text.empty() && open()) {
        if (size_ >= max_bytes_) {
            rotate();
            if (!open()) return;
            if (size_ >= max_bytes_) {
                failed_ = true;
                return close();
            }
        }
        const auto part = text.substr(0, max_bytes_ - size_);
        if (std::fwrite(part.data(), 1, part.size(), out_) != part.size()) {
            failed_ = true;
            return close();
        }
        std::fflush(out_);
        size_ += part.size();
        text.remove_prefix(part.size());
    }
}

} // namespace client::plugins
