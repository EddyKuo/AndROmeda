#include "app/frame_log.hpp"

#include <SDL3/SDL_timer.h>

#include <cstdio>
#include <filesystem>

namespace client {

bool FrameLog::open(const std::string& file) {
    out_.open(std::filesystem::path(reinterpret_cast<const char8_t*>(file.c_str())), std::ios::binary);
    out_ << "at_ms,frame_ms,work_ms,plugins_ms,snapshots,whole,snapshot_ms,snapshot_bytes,monsters\n";
    return bool(out_);
}

void FrameLog::begin() {
    if (!on()) return;
    before_ = begun_;
    begun_ = SDL_GetTicksNS();
    if (!first_) first_ = begun_;
    plugins_ns_ = 0;
}

void FrameLog::plugins_begin() {
    if (on()) plugins_from_ = SDL_GetTicksNS();
}

void FrameLog::plugins_end() {
    if (on()) plugins_ns_ += SDL_GetTicksNS() - plugins_from_;
}

void FrameLog::end(std::size_t monsters, const game_api::SnapshotCost& total) {
    if (!on()) return;
    const auto ms = [](Uint64 ns) { return double(ns) / 1e6; };
    const Uint64 now = SDL_GetTicksNS();
    char row[200];
    std::snprintf(row, sizeof row, "%.1f,%.3f,%.3f,%.4f,%llu,%llu,%.4f,%llu,%zu\n", ms(begun_ - first_),
                  before_ ? ms(begun_ - before_) : 0.0, ms(now - begun_), ms(plugins_ns_),
                  static_cast<unsigned long long>(total.replies - told_.replies), static_cast<unsigned long long>(total.whole - told_.whole),
                  total.ms - told_.ms, static_cast<unsigned long long>(total.bytes - told_.bytes), monsters);
    out_ << row;
    told_ = total;
}

} // namespace client
