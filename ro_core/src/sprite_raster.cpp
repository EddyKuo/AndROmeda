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
    // smooth58: scale 1, no turn (mirroring allowed): copied texel for texel.
    bool exact = true;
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

// smooth58: the layer's colour at texel coordinates (u, v) (texel i covers
// [i, i + 1)), bilinear over the four nearest texels with the colours
// weighted by their alpha, so a transparent texel adds no colour.
// Texels outside the image are transparent: the edge fades out.
Rgba bilinear(const TextureImage& image, double u, double v) {
    const double x = u - 0.5, y = v - 0.5;
    const double fx0 = std::floor(x), fy0 = std::floor(y);
    const double tx = x - fx0, ty = y - fy0;
    const auto x0 = static_cast<std::int64_t>(fx0), y0 = static_cast<std::int64_t>(fy0);
    double sum[4]{};
    for (int j = 0; j < 2; ++j) {
        for (int i = 0; i < 2; ++i) {
            const auto sx = x0 + i, sy = y0 + j;
            if (sx < 0 || sy < 0 || sx >= std::int64_t(image.width) || sy >= std::int64_t(image.height)) continue;
            const double weight = (i ? tx : 1 - tx) * (j ? ty : 1 - ty);
            const auto& texel = image.pixels[std::size_t(sy) * image.width + std::size_t(sx)];
            const double a = weight * texel[3];
            for (int c = 0; c < 3; ++c) sum[c] += a * texel[c];
            sum[3] += a;
        }
    }
    if (sum[3] <= 0) return {0, 0, 0, 0};
    return {channel(sum[0] / sum[3]), channel(sum[1] / sum[3]), channel(sum[2] / sum[3]), channel(sum[3])};
}

} // namespace

void bleed_transparent(TextureImage& image, int rings) {
    const auto w = std::size_t(image.width), h = std::size_t(image.height);
    if (!w || !h || image.pixels.size() < w * h) return;
    // 1: visible or filled by an earlier ring (a colour to spread).
    std::vector<std::uint8_t> known(w * h);
    for (std::size_t i = 0; i < w * h; ++i) known[i] = image.pixels[i][3] > 0;
    std::vector<std::size_t> filled;
    for (int ring = 0; ring < rings; ++ring) {
        filled.clear();
        for (std::size_t y = 0; y < h; ++y) {
            for (std::size_t x = 0; x < w; ++x) {
                const auto at = y * w + x;
                if (known[at]) continue;
                unsigned sum[3]{}, count = 0;
                for (std::size_t ny = y ? y - 1 : 0; ny <= std::min(y + 1, h - 1); ++ny) {
                    for (std::size_t nx = x ? x - 1 : 0; nx <= std::min(x + 1, w - 1); ++nx) {
                        const auto n = ny * w + nx;
                        if (!known[n]) continue;
                        for (int c = 0; c < 3; ++c) sum[c] += image.pixels[n][c];
                        ++count;
                    }
                }
                if (!count) continue;
                auto& pixel = image.pixels[at];
                for (int c = 0; c < 3; ++c) pixel[c] = std::uint8_t((sum[c] + count / 2) / count);
                pixel[3] = 0;
                filled.push_back(at);
            }
        }
        if (filled.empty()) break;
        for (const auto at : filled) known[at] = 1;
    }
}

RasterImage rasterize(std::span<const DrawCommand> commands, const SpriteLookup& lookup, RasterSampling sampling) {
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
        const bool exact = std::abs(sx) == 1 && sy == 1 && radians == 0;
        if (sampling == RasterSampling::smooth && !exact) {
            // smooth58: bilinear reaches half a texel past the edge.
            const double pad = 0.5 * std::max(std::abs(sx), std::abs(sy));
            l -= pad, t -= pad, r += pad, b += pad;
        }
        // !(a <= b) also catches NaN.
        if (!(l >= -max_extent && r <= max_extent && t >= -max_extent && b <= max_extent)) continue;
        if (!std::isfinite(determinant) || determinant == 0) continue;
        left = std::min(left, l), right = std::max(right, r);
        top = std::min(top, t), bottom = std::max(bottom, b);
        placed.push_back({std::move(image), layer.tint, m11 / determinant, -m01 / determinant,
                          -m10 / determinant, m00 / determinant, double(command.x), double(command.y), l, t, r,
                          b, exact});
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
        // An opaque texel under a white tint replaces what is below it, and a transparent one changes nothing:
        // the sums further down give exactly that. Nearly every texel of a unit is one of the two, and a crowd
        // is drawn anew each frame.
        const bool white = layer.tint == Rgba{255, 255, 255, 255};
        const auto plain = [white](const Rgba& texel, Rgba& target) {
            if (texel[3] == 0) return true;
            if (!white || texel[3] != 255) return false;
            target = texel;
            return true;
        };
        if (layer.exact && white) {
            // The same texels as below, counted in whole numbers: the position is a whole pixel and a step is one
            // texel, to the left when mirrored.
            const bool mirrored = layer.a < 0;
            const auto w = std::int64_t(layer.image.width), h = std::int64_t(layer.image.height);
            const auto from_x = std::int64_t(x0) - std::int64_t(layer.x), from_y = std::int64_t(y0) - std::int64_t(layer.y);
            bool copied = true;
            for (unsigned py = first_y; py < end_y && copied; ++py) {
                const auto v = from_y + py + h / 2;
                if (v < 0 || v >= h) continue;
                const auto* row = &layer.image.pixels[std::size_t(v * w)];
                auto* targets = &result.image.pixels[std::size_t(py) * width];
                for (unsigned px = first_x; px < end_x; ++px) {
                    const auto u = mirrored ? w / 2 - 1 - (from_x + px) : from_x + px + w / 2;
                    if (u < 0 || u >= w) continue;
                    // A half transparent texel: the whole layer again below, where drawing an opaque one twice
                    // changes nothing.
                    if (!plain(row[u], targets[px])) {
                        copied = false;
                        break;
                    }
                }
            }
            if (copied) continue;
        }
        for (unsigned py = first_y; py < end_y; ++py) {
            for (unsigned px = first_x; px < end_x; ++px) {
                // Sample at the destination pixel centre.
                const double dx = double(x0) + px + 0.5 - layer.x, dy = double(y0) + py + 0.5 - layer.y;
                const double u = layer.a * dx + layer.b * dy + half_w;
                const double v = layer.c * dx + layer.d * dy + half_h;
                Rgba sampled;
                if (sampling == RasterSampling::smooth && !layer.exact) {
                    // smooth58: half a texel past the edge still gets some of it.
                    if (u < -0.5 || v < -0.5 || u >= layer.image.width + 0.5 || v >= layer.image.height + 0.5) continue;
                    sampled = bilinear(layer.image, u, v);
                } else {
                    if (u < 0 || v < 0 || u >= layer.image.width || v >= layer.image.height) continue;
                    sampled = layer.image.pixels[std::size_t(v) * layer.image.width + std::size_t(u)];
                }
                const auto& source = sampled;
                auto& target = result.image.pixels[std::size_t(py) * width + px];
                if (plain(source, target)) continue;
                const double alpha = source[3] / 255.0 * layer.tint[3] / 255.0;
                if (alpha <= 0) continue;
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
