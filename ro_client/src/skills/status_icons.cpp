#include "skills/status_icons.hpp"

#include <algorithm>
#include <cmath>
#include <numbers>

namespace status_icons {

Slot slot(std::size_t index, float screen_w, float screen_h, float top_y) {
    // StatusIcons.js addElement: max = ((Renderer.height - 166) / 36) | 0.
    const auto max = std::size_t(std::max(1.f, std::floor((screen_h - top_y) / row_step)));
    const float from_right = float(index / max) * column_step;
    const float y = float(index % max) * row_step;
    return {screen_w - right - from_right - float(icon_size), top_y + y};
}

double end_of(double now_ms, double life_ms) {
    if (life_ms == 9999) return no_end; // StatusIcons.update: "9999 means Infinity"
    return now_ms + life_ms;
}

Pie pie(double start_ms, double end_ms, double now_ms) {
    // StatusIcons.js renderStatus.
    Pie out;
    double end = std::max(end_ms, now_ms);
    if (end < now_ms + 60000) {
        out.color = {255, 150, 50, 166}; // rgba(255,150,50,0.65)
        out.fraction = 1 - (end - now_ms) / 60000;
    } else {
        out.color = {255, 255, 255, 166}; // rgba(255,255,255,0.65)
        out.fraction = std::isinf(end) ? 0 : (now_ms - start_ms) / (end - 60000 - start_ms);
    }
    // ctx.arc(16, 16, 24, 1.5 PI, ((1.5 + perc * 2) % 2) PI): a full turn
    // draws nothing, like no turn.
    out.fraction = std::clamp(out.fraction, 0.0, 1.0);
    if (out.fraction >= 1) out.fraction = 0;
    return out;
}

ro::TextureImage compose(const ro::TextureImage& picture, const Pie& pie) {
    ro::TextureImage out;
    out.width = out.height = icon_size;
    out.pixels.assign(std::size_t(icon_size) * icon_size, ro::Rgba{0, 0, 0, 0});
    if (picture.width && picture.height) {
        // addResizedStatusIcon: up to 32x32 as it is at (0, 0); larger ones
        // scaled to fit and centred (nearest sample here). The JS also flips
        // those vertically ("official client does"); not done here (推論:
        // twRO stateicon pictures are 32 px or less, so it does not come up).
        const double scale = picture.width < 33 && picture.height < 33
                                 ? 1.0
                                 : std::min(double(icon_size) / picture.width, double(icon_size) / picture.height);
        const unsigned w = unsigned(picture.width * scale), h = unsigned(picture.height * scale);
        const unsigned ox = scale == 1.0 ? 0 : (icon_size - w) / 2, oy = scale == 1.0 ? 0 : (icon_size - h) / 2;
        for (unsigned y = 0; y < std::min(h, icon_size); ++y) {
            for (unsigned x = 0; x < std::min(w, icon_size); ++x) {
                const auto sx = std::min(picture.width - 1, unsigned(x / scale));
                const auto sy = std::min(picture.height - 1, unsigned(y / scale));
                if (ox + x < icon_size && oy + y < icon_size) {
                    out.pixels[(oy + y) * icon_size + ox + x] = picture.pixels[sy * picture.width + sx];
                }
            }
        }
    }
    if (pie.fraction <= 0) return out;
    // The sector from 12 o'clock clockwise (canvas y points down), radius 24
    // around (16, 16): covers the square's corners too.
    const double sweep = pie.fraction * 2 * std::numbers::pi;
    const double a = pie.color[3] / 255.0;
    for (unsigned y = 0; y < icon_size; ++y) {
        for (unsigned x = 0; x < icon_size; ++x) {
            const double dx = x + 0.5 - 16, dy = y + 0.5 - 16;
            double angle = std::atan2(dy, dx) - 1.5 * std::numbers::pi;
            while (angle < 0) angle += 2 * std::numbers::pi;
            if (angle >= sweep) continue;
            auto& p = out.pixels[y * icon_size + x];
            // source-over, straight alpha
            const double da = p[3] / 255.0;
            const double oa = a + da * (1 - a);
            const auto mix = [&](std::uint8_t src, std::uint8_t dst) {
                return std::uint8_t(std::lround((src * a + dst * da * (1 - a)) / oa));
            };
            p = {mix(pie.color[0], p[0]), mix(pie.color[1], p[1]), mix(pie.color[2], p[2]), std::uint8_t(std::lround(oa * 255))};
        }
    }
    return out;
}

std::string time_left(double end_ms, double now_ms, const std::string& minute, const std::string& second) {
    if (std::isinf(end_ms) || now_ms >= end_ms) return {};
    const auto tick = long(std::floor((end_ms - now_ms) / 1000));
    const long seconds = tick % 60, minutes = tick / 60;
    return (minutes ? std::to_string(minutes) + " " + minute + " " : std::string()) + std::to_string(seconds) + " " + second;
}

} // namespace status_icons
