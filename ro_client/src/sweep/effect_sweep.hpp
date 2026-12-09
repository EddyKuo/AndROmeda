#pragma once
// skill-fx: --effect-sweep, play many effects one after another offline and
// measure what each draws (tools/testing/effect_scan.py reads the result).
//
// For each effect ID: wait until nothing plays (or force it after a limit),
// take a picture of the screen without it, start it, take a picture at each
// of the --effect-sweep-ms times after its start and count the pixels that
// changed. The picture with the most changed pixels is kept as a half-size
// PNG. One TSV row per effect goes to DIR/sweep.tsv; "sweep start ID" and
// "sweep end ID" go to stderr so the trace between them belongs to that ID.
#include <cstdint>
#include <fstream>
#include <optional>
#include <string>
#include <vector>

namespace client {

struct PixelDiff {
    std::size_t changed = 0;              // pixels with a channel moved over the threshold
    std::size_t darker = 0;               // of them, pixels darker in all three channels
    int left = 0, top = 0, right = 0, bottom = 0; // their bounds (top-down rows), when changed
};

// RGBA rows as glReadPixels gives them; any row order, the same for both.
[[nodiscard]] PixelDiff pixel_diff(const std::vector<std::uint8_t>& a, const std::vector<std::uint8_t>& b, int width,
                                   int height, int threshold = 24);

class EffectSweep {
public:
    // ids: one per line ('#' lines and blanks skipped). Throws when the list
    // or the output folder cannot be used.
    void open(const std::string& list, const std::string& out_dir, std::vector<double> shots_ms, double settle_ms);
    [[nodiscard]] bool active() const { return !ids_.empty(); }
    [[nodiscard]] bool finished() const { return finished_; }

    // Before the effects are handled this frame: the ID to start now, if any.
    // idle: no effect is playing. force_clear is set when the last one did
    // not end in time, so the caller drops what still plays.
    std::optional<std::string> take_start(double now_ms, bool idle, bool& force_clear);
    // After the frame is drawn: whether the screen should be read now.
    [[nodiscard]] bool wants_pixels(double now_ms) const;
    // The picture without the effect is due this frame: the caller clears
    // what lasts past an effect (weather, screen tints) first.
    [[nodiscard]] bool taking_base() const { return phase_ == Phase::base; }
    // The screen, read after wants_pixels(): RGBA, bottom row first.
    void give_pixels(double now_ms, std::vector<std::uint8_t> pixels, int width, int height);

private:
    enum class Phase { settle, base, start, shots, done };
    void finish_effect();
    std::vector<std::string> ids_;
    std::size_t index_ = 0;
    std::string out_dir_;
    std::ofstream tsv_;
    std::vector<double> shots_ms_;
    double settle_ms_ = 4000;
    Phase phase_ = Phase::settle;
    double phase_since_ = -1, started_ms_ = 0;
    std::size_t shot_ = 0;
    std::vector<std::uint8_t> base_, best_;
    int width_ = 0, height_ = 0;
    std::vector<PixelDiff> diffs_;
    std::size_t best_shot_ = 0;
    bool finished_ = false;
};

} // namespace client
