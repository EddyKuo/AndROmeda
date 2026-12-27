#pragma once

// hd-render: the GL-free part of supersampling (supersample.hpp), unit
// tested in tests/supersample_test.cpp. The setting is kept in percent so
// that "off" is the exact integer 100 and never a float compared with 1.0.

#include <algorithm>
#include <array>
#include <cmath>
#include <optional>
#include <string>

namespace supersample {

// Render scale per axis in percent: 100 off (the default), 150, 200, 300.
// korangar offers x2 / x3 / x4 in pixel count (sqrt 2, sqrt 3 and 2 per
// axis, upstream/korangar/korangar/src/graphics/settings.rs Ssaa::calculate_size);
// here the value is per axis, as the request asked (2 = 4x the pixels).
inline constexpr int off = 100;
inline constexpr std::array<int, 4> choices{100, 150, 200, 300};

[[nodiscard]] inline bool known(int percent) {
    return std::find(choices.begin(), choices.end(), percent) != choices.end();
}

// The settings window's button: the next choice, back to off after the last.
[[nodiscard]] inline int next(int percent) {
    const auto at = std::find(choices.begin(), choices.end(), percent);
    if (at == choices.end() || at + 1 == choices.end()) return choices.front();
    return *(at + 1);
}

// "關" / "1.5x" / "2x" / "3x".
[[nodiscard]] inline std::string label(int percent) {
    if (percent <= off) return "關";
    std::string out = std::to_string(percent / 100);
    if (percent % 100) out += "." + std::to_string((percent % 100) / 10);
    return out + "x";
}

// --render-scale X and the preferences: "1", "1.5", "2", "3" or the
// percentages "100", "150", "200", "300". Anything else is nullopt.
[[nodiscard]] inline std::optional<int> parse(const std::string& text) {
    if (text.empty()) return std::nullopt;
    std::size_t used = 0;
    double value = 0;
    try {
        value = std::stod(text, &used);
    } catch (...) {
        return std::nullopt;
    }
    if (used != text.size() || !std::isfinite(value)) return std::nullopt;
    const int percent = int(std::lround(value <= 10 ? value * 100 : value));
    if (!known(percent)) return std::nullopt;
    return percent;
}

// How the big picture is brought back to the window.
enum class Filter {
    // Exactly 2x per axis: one linear fetch at the corner shared by the 2x2
    // block is the mean of the four texels (the hardware does the box
    // average), as korangar's post-processing blitter samples the
    // supersampled texture with its linear sampler
    // (upstream/korangar/korangar/shaders/passes/postprocessing/blitter.slang).
    box2_linear,
    // Any other ratio (1.5x, 3x, or a size rounded off 2x): the window
    // pixel's footprint in the big picture, each texel weighted by how much
    // of it lies under the footprint (an area / box filter of the pixel's
    // own size). For 3x this is the plain 3x3 mean; for 1.5x the weights
    // are 1 and 0.5 along each axis.
    area,
};

// The most pixels of the offscreen picture: 2x of a 3840 x 2160 window, some
// 1.3 GB with 4x MSAA. 3x of it would be 75 million and 2.7 GB. A bigger
// request takes the next smaller scale.
inline constexpr long long max_pixels = 7680LL * 4320;

struct Plan {
    bool active = false;
    int width = 0, height = 0; // the offscreen picture, real pixels
    Filter filter = Filter::area;
};

// The offscreen size for a w x h target: round(w * s) x round(h * s). Off
// when the scale is 100 or unknown, the target is empty, or the picture
// would not fit max_size (GL_MAX_TEXTURE_SIZE / GL_MAX_RENDERBUFFER_SIZE);
// korangar turns SSAA off the same way when the texture would be too large
// (graphics/engine.rs check_ssaa_requirements).
[[nodiscard]] inline Plan plan(int w, int h, int percent, int max_size) {
    Plan p;
    if (percent <= off || !known(percent) || w <= 0 || h <= 0) return p;
    // Integer arithmetic: w * percent / 100 rounded half up, so 1.5 x 801 is 1202.
    const long long bw = (static_cast<long long>(w) * percent + 50) / 100;
    const long long bh = (static_cast<long long>(h) * percent + 50) / 100;
    if (max_size > 0 && (bw > max_size || bh > max_size)) return p;
    if (bw * bh > max_pixels) return plan(w, h, *(std::find(choices.begin(), choices.end(), percent) - 1), max_size);
    p.active = true;
    p.width = int(bw);
    p.height = int(bh);
    p.filter = bw == 2LL * w && bh == 2LL * h ? Filter::box2_linear : Filter::area;
    return p;
}

// Whether the offscreen buffers must be (re)made: a new size, a new sample
// count, or none made yet.
struct Built {
    int width = 0, height = 0, samples = 0;
    bool made = false;
};
[[nodiscard]] inline bool needs_rebuild(const Built& built, const Plan& want, int samples) {
    if (!want.active) return false;
    return !built.made || built.width != want.width || built.height != want.height || built.samples != samples;
}
// Whether to free them: the option went back to off (or the plan failed).
[[nodiscard]] inline bool needs_release(const Built& built, const Plan& want) { return built.made && !want.active; }

// One axis of the area filter: the big picture's texels under window pixel
// i (covering [i * ratio, (i + 1) * ratio)) and their weights, summing to 1.
// The shader (supersample.cpp) runs the same loop; this copy is what the
// test checks.
struct Tap {
    int texel;
    double weight;
};
template <typename Out>
void area_taps(int i, double ratio, Out&& out) {
    const double x0 = double(i) * ratio, x1 = double(i + 1) * ratio;
    for (int t = int(std::floor(x0)); double(t) < x1; ++t) {
        const double cover = std::min(x1, double(t + 1)) - std::max(x0, double(t));
        if (cover > 1e-9) out(Tap{t, cover / ratio});
    }
}

} // namespace supersample
