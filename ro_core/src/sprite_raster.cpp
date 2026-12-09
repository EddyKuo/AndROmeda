#include "ro/sprite_raster.hpp"

#include <algorithm>
#include <cmath>
#include <limits>
#include <numbers>
#include <stdexcept>

namespace ro {

TextureImage sprite_texture(const Sprite& sprite, bool true_color, std::size_t index) {
    const auto& images = true_color ? sprite.true_color : sprite.indexed;
    if (index >= images.size()) throw std::out_of_range("Sprite image index out of range");
    const auto& source = images[index];
    // review ro_core#3: SpriteImage is a public struct; check its buffer
    // holds width * height pixels before reading them.
    const auto wanted = std::uint64_t(source.width) * source.height * (true_color ? 4 : 1);
    if (wanted > source.pixels.size()) throw std::invalid_argument("Sprite image smaller than its size");
    TextureImage result{source.width, source.height, {}};
    const auto count = std::size_t(source.width) * source.height;
    result.pixels.resize(count);
    if (true_color) {
        for (std::size_t i = 0; i < count; ++i) {
            result.pixels[i] = {source.pixels[i * 4], source.pixels[i * 4 + 1],
                                source.pixels[i * 4 + 2], source.pixels[i * 4 + 3]};
        }
    } else {
        for (std::size_t i = 0; i < count; ++i) {
            const auto value = source.pixels[i];
            if (value == 0) {
                result.pixels[i] = {0, 0, 0, 0};
            } else {
                const auto& color = sprite.palette[value];
                result.pixels[i] = {color[0], color[1], color[2], 255};
            }
        }
    }
    return result;
}

namespace {

struct Placed {
    TextureImage image;
    Rgba tint;
    // Inverse transform from destination offset (relative to the layer
    // position) to source pixel coordinates.
    double a, b, c, d;
    double x, y;
    // Bounds of this layer alone (review ro_core#12: only these pixels are scanned).
    double left, top, right, bottom;
};

// review ro_core#2: scale, angle and position come from .act files. A layer
// whose corners leave this many pixels around the origin is skipped, and a
// canvas over max_pixels (64 MB of RGBA) gives an empty image, so the
// float-to-int conversions below stay in range and a broken file cannot ask
// for gigabytes. Both sizes are this project's choice (推論: the largest
// sprites drawn here, weather and effects, are screen-sized).
constexpr double max_extent = 8192;
constexpr std::uint64_t max_pixels = std::uint64_t(4096) * 4096;

std::uint8_t channel(double value) {
    return static_cast<std::uint8_t>(std::clamp(std::lround(value), 0l, 255l));
}

} // namespace

RasterImage rasterize(std::span<const DrawCommand> commands, const SpriteLookup& lookup) {
    std::vector<Placed> placed;
    double left = std::numeric_limits<double>::infinity(), top = left;
    double right = -left, bottom = -left;
    for (const auto& command : commands) {
        const auto* sprite = lookup(command.asset);
        if (!sprite || command.layer.image < 0) continue;
        const auto& layer = command.layer;
        const auto& images = layer.true_color ? sprite->true_color : sprite->indexed;
        if (std::size_t(layer.image) >= images.size()) continue;
        auto image = sprite_texture(*sprite, layer.true_color, std::size_t(layer.image));
        if (!image.width || !image.height) continue;
        const double sx = (layer.mirrored ? -1.0 : 1.0) * layer.scale_x, sy = layer.scale_y;
        if (!std::isfinite(sx) || !std::isfinite(sy) || sx == 0 || sy == 0) continue;
        const double radians = layer.angle * std::numbers::pi / 180.0;
        const double cosine = std::cos(radians), sine = std::sin(radians);
        // Forward: destination = R * S * (source - centre); Y points down, so a
        // positive angle turns clockwise on screen.
        const double m00 = cosine * sx, m01 = -sine * sy, m10 = sine * sx, m11 = cosine * sy;
        const double determinant = m00 * m11 - m01 * m10;
        // The layer position is the image centre, rounded down to a whole
        // pixel so unrotated layers stay pixel-aligned.
        const double cx = image.width / 2, cy = image.height / 2;
        const double w = image.width, h = image.height;
        double l = std::numeric_limits<double>::infinity(), t = l, r = -l, b = -l;
        for (const auto [u, v] : {std::pair{-cx, -cy}, std::pair{w - cx, -cy},
                                  std::pair{-cx, h - cy}, std::pair{w - cx, h - cy}}) {
            const double x = double(command.x) + m00 * u + m01 * v;
            const double y = double(command.y) + m10 * u + m11 * v;
            // Snap away float noise from cos/sin so exact bounds do not grow.
            const auto snap = [](double value) {
                const double nearest = std::round(value);
                return std::abs(value - nearest) < 1e-6 ? nearest : value;
            };
            l = std::min(l, snap(x)), r = std::max(r, snap(x));
            t = std::min(t, snap(y)), b = std::max(b, snap(y));
        }
        // !(a <= b) also catches NaN.
        if (!(l >= -max_extent && r <= max_extent && t >= -max_extent && b <= max_extent)) continue;
        if (!std::isfinite(determinant) || determinant == 0) continue;
        left = std::min(left, l), right = std::max(right, r);
        top = std::min(top, t), bottom = std::max(bottom, b);
        placed.push_back({std::move(image), layer.tint, m11 / determinant, -m01 / determinant,
                          -m10 / determinant, m00 / determinant, double(command.x), double(command.y), l, t, r,
                          b});
    }
    RasterImage result;
    if (placed.empty()) return result;
    // In range: every bound is within +-max_extent.
    const auto x0 = static_cast<std::int32_t>(std::floor(left));
    const auto y0 = static_cast<std::int32_t>(std::floor(top));
    const auto width = static_cast<unsigned>(std::ceil(right) - x0);
    const auto height = static_cast<unsigned>(std::ceil(bottom) - y0);
    if (std::uint64_t(width) * height > max_pixels) return result;
    result.image = {width, height, std::vector<Rgba>(std::size_t(width) * height, Rgba{0, 0, 0, 0})};
    result.origin_x = -x0;
    result.origin_y = -y0;
    for (const auto& layer : placed) {
        const double half_w = layer.image.width / 2, half_h = layer.image.height / 2;
        // Pixel centres outside the layer's own bounds cannot sample it.
        const auto first_x = unsigned(std::floor(layer.left) - x0), end_x = unsigned(std::ceil(layer.right) - x0);
        const auto first_y = unsigned(std::floor(layer.top) - y0), end_y = unsigned(std::ceil(layer.bottom) - y0);
        for (unsigned py = first_y; py < end_y; ++py) {
            for (unsigned px = first_x; px < end_x; ++px) {
                // Sample at the destination pixel centre.
                const double dx = double(x0) + px + 0.5 - layer.x, dy = double(y0) + py + 0.5 - layer.y;
                const double u = layer.a * dx + layer.b * dy + half_w;
                const double v = layer.c * dx + layer.d * dy + half_h;
                if (u < 0 || v < 0 || u >= layer.image.width || v >= layer.image.height) continue;
                const auto& source = layer.image.pixels[std::size_t(v) * layer.image.width + std::size_t(u)];
                const double alpha = source[3] / 255.0 * layer.tint[3] / 255.0;
                if (alpha <= 0) continue;
                auto& target = result.image.pixels[std::size_t(py) * width + px];
                const double kept = target[3] / 255.0 * (1 - alpha);
                const double out = alpha + kept;
                for (int i = 0; i < 3; ++i) {
                    const double color = source[i] * (layer.tint[i] / 255.0);
                    target[i] = channel((color * alpha + target[i] * kept) / out);
                }
                target[3] = channel(out * 255.0);
            }
        }
    }
    return result;
}

} // namespace ro
