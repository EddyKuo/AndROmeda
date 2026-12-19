// skill-fx: --effect-sweep (effect_sweep.hpp).
#include "sweep/effect_sweep.hpp"

#include <algorithm>
#include <cctype>
#include <cstdlib>
#include <filesystem>
#include <iostream>
#include <stdexcept>

#define STB_IMAGE_WRITE_IMPLEMENTATION
#define STB_IMAGE_WRITE_STATIC
#include <stb_image_write.h>

namespace client {

PixelDiff pixel_diff(const std::vector<std::uint8_t>& a, const std::vector<std::uint8_t>& b, int width, int height,
                     int threshold) {
    PixelDiff diff;
    if (width <= 0 || height <= 0 || a.size() != b.size() || a.size() < std::size_t(width) * height * 4) return diff;
    diff.left = width;
    diff.top = height;
    diff.right = -1;
    diff.bottom = -1;
    for (int y = 0; y < height; ++y) {
        for (int x = 0; x < width; ++x) {
            const std::size_t at = (std::size_t(y) * width + x) * 4;
            int most = 0;
            for (int c = 0; c < 3; ++c) most = std::max(most, std::abs(int(a[at + c]) - int(b[at + c])));
            if (most <= threshold) continue;
            ++diff.changed;
            // Darker in every channel: an effect that should only add light
            // dimming the scene (the DST_ALPHA dark squares, skill-fx).
            if (b[at] < a[at] && b[at + 1] < a[at + 1] && b[at + 2] < a[at + 2]) ++diff.darker;
            diff.left = std::min(diff.left, x);
            diff.right = std::max(diff.right, x);
            diff.top = std::min(diff.top, y);
            diff.bottom = std::max(diff.bottom, y);
        }
    }
    if (!diff.changed) diff = {};
    return diff;
}

void EffectSweep::open(const std::string& list, const std::string& out_dir, std::vector<double> shots_ms,
                       double settle_ms) {
    std::ifstream in(list);
    if (!in) throw std::runtime_error("cannot read the effect sweep list " + list);
    for (std::string line; std::getline(in, line);) {
        while (!line.empty() && (line.back() == '\r' || line.back() == ' ' || line.back() == '\t')) line.pop_back();
        if (line.empty() || line[0] == '#') continue;
        ids_.push_back(line);
    }
    if (ids_.empty()) throw std::runtime_error("the effect sweep list " + list + " is empty");
    out_dir_ = out_dir;
    std::filesystem::create_directories(out_dir_);
    tsv_.open(std::filesystem::path(out_dir_) / "sweep.tsv", std::ios::app);
    if (!tsv_) throw std::runtime_error("cannot write " + out_dir_ + "/sweep.tsv");
    shots_ms_ = shots_ms.empty() ? std::vector<double>{100, 300, 600, 1000} : std::move(shots_ms);
    std::ranges::sort(shots_ms_);
    settle_ms_ = settle_ms;
}

std::optional<std::string> EffectSweep::take_start(double now_ms, bool idle, bool& force_clear) {
    force_clear = false;
    if (!active() || finished_) return std::nullopt;
    if (phase_ == Phase::settle) {
        if (phase_since_ < 0) phase_since_ = now_ms;
        // A few frames with nothing playing, so the picture without the
        // effect is the scene alone; or give up waiting and drop what plays.
        const double waited = now_ms - phase_since_;
        if ((idle && waited >= 300) || waited >= settle_ms_) {
            force_clear = !idle;
            if (force_clear) std::cerr << "sweep cleared " << ids_[index_ > 0 ? index_ - 1 : 0] << '\n';
            phase_ = Phase::base;
        }
        return std::nullopt;
    }
    if (phase_ != Phase::start) return std::nullopt;
    phase_ = Phase::shots;
    started_ms_ = now_ms;
    shot_ = 0;
    diffs_.clear();
    best_.clear();
    best_shot_ = 0;
    std::cerr << "sweep start " << ids_[index_] << '\n';
    return ids_[index_];
}

bool EffectSweep::wants_pixels(double now_ms) const {
    if (!active() || finished_) return false;
    if (phase_ == Phase::base) return true;
    return phase_ == Phase::shots && shot_ < shots_ms_.size() && now_ms >= started_ms_ + shots_ms_[shot_];
}

void EffectSweep::give_pixels(double now_ms, std::vector<std::uint8_t> pixels, int width, int height) {
    if (phase_ == Phase::base) {
        base_ = std::move(pixels);
        width_ = width;
        height_ = height;
        phase_ = Phase::start;
        return;
    }
    if (phase_ != Phase::shots) return;
    const auto diff = width == width_ && height == height_ ? pixel_diff(base_, pixels, width, height) : PixelDiff{};
    diffs_.push_back(diff);
    if (diff.changed > 0 && (best_.empty() || diff.changed > diffs_[best_shot_].changed)) {
        best_ = std::move(pixels);
        best_shot_ = diffs_.size() - 1;
    }
    ++shot_;
    (void)now_ms;
    if (shot_ >= shots_ms_.size()) finish_effect();
}

void EffectSweep::finish_effect() {
    const auto& id = ids_[index_];
    std::string png = "-";
    if (!best_.empty()) {
        // The changed area and 40 pixels round it, halved (2x2 average);
        // rows from the top (glReadPixels gives the bottom row first).
        const auto& d = diffs_[best_shot_];
        const int bottom_up_top = height_ - 1 - d.bottom, bottom_up_bottom = height_ - 1 - d.top;
        const int x0 = std::max(0, d.left - 40), x1 = std::min(width_ - 1, d.right + 40);
        const int y0 = std::max(0, bottom_up_top - 40), y1 = std::min(height_ - 1, bottom_up_bottom + 40);
        const int w = (x1 - x0 + 1) / 2, h = (y1 - y0 + 1) / 2;
        if (w > 0 && h > 0) {
            std::vector<std::uint8_t> half(std::size_t(w) * h * 3);
            for (int y = 0; y < h; ++y) {
                for (int x = 0; x < w; ++x) {
                    for (int c = 0; c < 3; ++c) {
                        int sum = 0;
                        for (int dy = 0; dy < 2; ++dy) {
                            for (int dx = 0; dx < 2; ++dx) {
                                const int sx = x0 + x * 2 + dx, sy = height_ - 1 - (y0 + y * 2 + dy);
                                sum += best_[(std::size_t(sy) * width_ + sx) * 4 + c];
                            }
                        }
                        half[(std::size_t(y) * w + x) * 3 + c] = std::uint8_t(sum / 4);
                    }
                }
            }
            std::string safe;
            for (const char c : id) safe += std::isalnum(static_cast<unsigned char>(c)) || c == '_' ? c : '-';
            png = "fx_" + safe + ".png";
            const auto path = (std::filesystem::path(out_dir_) / png).string();
            if (!stbi_write_png(path.c_str(), w, h, 3, half.data(), w * 3)) {
                std::cerr << "sweep: cannot write " << path << '\n';
                png = "-";
            }
        }
    }
    // id, changed pixels at each time, the most, its time, its bounds, the
    // picture, and the most pixels darker in every channel at any time.
    tsv_ << id << '\t';
    for (std::size_t i = 0; i < diffs_.size(); ++i) tsv_ << (i ? "," : "") << diffs_[i].changed;
    const auto& best = diffs_.empty() ? PixelDiff{} : diffs_[best_shot_];
    tsv_ << '\t' << best.changed << '\t' << (diffs_.empty() ? 0.0 : shots_ms_[best_shot_]) << '\t' << best.left << ','
         << height_ - 1 - best.bottom << ',' << best.right << ',' << height_ - 1 - best.top << '\t' << png << '\t';
    std::size_t darker = 0;
    for (const auto& d : diffs_) darker = std::max(darker, d.darker);
    tsv_ << darker << '\n';
    tsv_.flush();
    std::cerr << "sweep end " << id << ' ' << best.changed << '\n';
    best_.clear();
    ++index_;
    phase_ = Phase::settle;
    phase_since_ = -1;
    if (index_ >= ids_.size()) {
        finished_ = true;
        phase_ = Phase::done;
    }
}

} // namespace client
