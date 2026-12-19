#include "ro/texture_hd.hpp"

#include <algorithm>
#include <cmath>
#include <cstdint>
#include <cstring>
#include <deque>
#include <stdexcept>
#include <string>
#include <vector>

#if RO_WITH_WEBP
#include <src/webp/decode.h>
#endif

namespace ro {
namespace {

bool tag(std::span<const std::byte> bytes, std::size_t offset, const char (&text)[5]) {
    return std::memcmp(bytes.data() + offset, text, 4) == 0;
}

// Multi-source breadth-first fill: every texel with seed[i] false gets the
// RGB of the nearest seed texel (4-neighbour steps). Texels no seed reaches
// keep their colour. Returns the colours; alpha is copied from the image.
std::vector<Rgba> nearest_seed_colour(const TextureImage& image, const std::vector<std::uint8_t>& seed) {
    const auto w = image.width, h = image.height;
    std::vector<Rgba> out = image.pixels;
    std::vector<std::uint8_t> done(seed);
    std::deque<std::uint32_t> queue;
    for (std::uint32_t i = 0; i < seed.size(); ++i) {
        if (seed[i]) queue.push_back(i);
    }
    while (!queue.empty()) {
        const auto i = queue.front();
        queue.pop_front();
        const auto x = i % w, y = i / w;
        const auto visit = [&](std::uint32_t j) {
            if (done[j]) return;
            done[j] = 1;
            out[j] = {out[i][0], out[i][1], out[i][2], image.pixels[j][3]};
            queue.push_back(j);
        };
        if (x > 0) visit(i - 1);
        if (x + 1 < w) visit(i + 1);
        if (y > 0) visit(i - w);
        if (y + 1 < h) visit(i + w);
    }
    return out;
}

std::uint8_t clamp_byte(float value) { return std::uint8_t(std::clamp(std::lround(value), 0l, 255l)); }

} // namespace

bool is_webp(std::span<const std::byte> bytes) {
    return bytes.size() >= 12 && tag(bytes, 0, "RIFF") && tag(bytes, 8, "WEBP");
}

bool webp_supported() { return RO_WITH_WEBP != 0; }

WebpImage read_webp(std::span<const std::byte> bytes) {
    if (!is_webp(bytes)) throw std::runtime_error("Not a WebP file");
#if RO_WITH_WEBP
    const auto* data = reinterpret_cast<const std::uint8_t*>(bytes.data());
    WebPBitstreamFeatures features{};
    if (WebPGetFeatures(data, bytes.size(), &features) != VP8_STATUS_OK) throw std::runtime_error("Invalid WebP header");
    if (features.has_animation) throw std::runtime_error("Animated WebP is not supported");
    if (features.width <= 0 || features.height <= 0 ||
        std::uint64_t(features.width) * std::uint64_t(features.height) > 16 * 1024 * 1024) {
        // The same limit as read_bmp / read_tga (texture.cpp pixel_count).
        throw std::runtime_error("Invalid texture dimensions");
    }
    WebpImage result;
    result.has_alpha = features.has_alpha != 0;
    auto& image = result.image;
    image.width = unsigned(features.width);
    image.height = unsigned(features.height);
    image.pixels.resize(std::size_t(image.width) * image.height);
    const int stride = features.width * 4;
    if (!WebPDecodeRGBAInto(data, bytes.size(), reinterpret_cast<std::uint8_t*>(image.pixels.data()),
                            image.pixels.size() * 4, stride)) {
        throw std::runtime_error("WebP decode failed");
    }
    return result;
#else
    throw std::runtime_error("WebP support is not built in (RO_WITH_WEBP=OFF)");
#endif
}

MagentaKeyResult key_magenta_hd(TextureImage& image, const MagentaKey& key) {
    MagentaKeyResult result;
    const auto w = image.width, h = image.height;
    const std::size_t n = std::size_t(w) * h;
    if (!n || image.pixels.size() != n) return result;
    const auto excess = [](const Rgba& c) { return std::min(int(c[0]), int(c[2])) - int(c[1]); };
    const auto is_core = [&](const Rgba& c) {
        return c[0] >= key.core_min_rb && c[2] >= key.core_min_rb && c[1] <= key.core_max_g &&
               std::abs(int(c[0]) - int(c[2])) <= key.core_max_rb_gap;
    };
    enum : std::uint8_t { solid, core, fringe };
    std::vector<std::uint8_t> kind(n, solid), distance(n, 0);
    std::deque<std::uint32_t> queue;
    for (std::uint32_t i = 0; i < n; ++i) {
        if (is_core(image.pixels[i])) {
            kind[i] = core;
            queue.push_back(i);
            ++result.core;
        }
    }
    if (!result.core) return result;
    // Only an image the original key would cut at all: read_bmp keys
    // R > 230, G < 20, B > 230 (texture.cpp). Without such a texel the source
    // had no magenta, so core-band texels are real colour (purple cloth,
    // roofs, lossy water frames) and keying them would cut holes the
    // original does not have.
    const bool keyed_by_original = std::ranges::any_of(
        image.pixels, [](const Rgba& c) { return c[0] > 230 && c[1] < 20 && c[2] > 230; });
    if (!keyed_by_original) {
        result.core = 0;
        return result;
    }
    // Fringe: magenta-tinted texels joined to the core through other tinted
    // texels, at most fringe_px steps away.
    while (!queue.empty()) {
        const auto i = queue.front();
        queue.pop_front();
        if (distance[i] >= key.fringe_px) continue;
        const int x = int(i % w), y = int(i / w);
        for (int dy = -1; dy <= 1; ++dy) {
            for (int dx = -1; dx <= 1; ++dx) {
                const int nx = x + dx, ny = y + dy;
                if ((!dx && !dy) || nx < 0 || ny < 0 || nx >= int(w) || ny >= int(h)) continue;
                const auto j = std::uint32_t(ny) * w + std::uint32_t(nx);
                if (kind[j] != solid || excess(image.pixels[j]) < key.fringe_min_excess) continue;
                kind[j] = fringe;
                distance[j] = std::uint8_t(distance[i] + 1);
                queue.push_back(j);
            }
        }
    }
    std::vector<std::uint8_t> seed(n);
    bool any_solid = false;
    for (std::size_t i = 0; i < n; ++i) any_solid |= (seed[i] = kind[i] == solid) != 0;
    const auto nearest = nearest_seed_colour(image, seed);
    // A fringe texel c is taken as t * magenta + (1 - t) * X, X the nearest
    // solid colour; t is the projection of c - X on magenta - X.
    constexpr float M[3]{255, 0, 255};
    for (std::size_t i = 0; i < n; ++i) {
        if (kind[i] == solid) continue;
        auto& c = image.pixels[i];
        const auto& X = nearest[i];
        if (kind[i] == core || !any_solid) {
            c = any_solid ? Rgba{X[0], X[1], X[2], 0} : Rgba{0, 0, 0, 0};
            continue;
        }
        float dot = 0, length = 0;
        for (int k = 0; k < 3; ++k) {
            const float d = M[k] - X[k];
            dot += (float(c[k]) - X[k]) * d;
            length += d * d;
        }
        const float t = length < 1 ? 1.0f : std::clamp(dot / length, 0.0f, 1.0f);
        if (t >= key.fringe_cut) {
            c = {X[0], X[1], X[2], 0};
            ++result.cut;
        } else {
            // The magenta share is swapped for X: c + t * (X - magenta). Dividing
            // by (1 - t) instead amplified lossy-compression noise into green
            // rims on dark fences (4x Lanczos pipeline test, 313-hd-texture-pack.md).
            for (int k = 0; k < 3; ++k) c[k] = clamp_byte(float(c[k]) + t * (float(X[k]) - M[k]));
            ++result.unmixed;
        }
    }
    return result;
}

void clear_transparent(TextureImage& image) {
    for (auto& p : image.pixels) {
        if (p[3] == 0) p = {0, 0, 0, 0};
    }
}

TextureImage read_hd_texture(std::span<const std::byte> bytes) {
    auto webp = read_webp(bytes);
    if (!webp.has_alpha) key_magenta_hd(webp.image);
    clear_transparent(webp.image);
    return std::move(webp.image);
}

TextureImage half_texture(const TextureImage& image) {
    const unsigned w = std::max(1u, image.width / 2), h = std::max(1u, image.height / 2);
    TextureImage half{w, h, std::vector<Rgba>(std::size_t(w) * h)};
    for (unsigned y = 0; y < h; ++y) {
        for (unsigned x = 0; x < w; ++x) {
            unsigned sum[4]{};
            for (unsigned k = 0; k < 4; ++k) {
                const unsigned sx = std::min(image.width - 1, x * 2 + (k & 1));
                const unsigned sy = std::min(image.height - 1, y * 2 + (k >> 1));
                const auto& p = image.pixels[std::size_t(sy) * image.width + sx];
                for (int c = 0; c < 4; ++c) sum[c] += p[c];
            }
            auto& out = half.pixels[std::size_t(y) * w + x];
            for (int c = 0; c < 4; ++c) out[c] = std::uint8_t((sum[c] + 2) / 4);
        }
    }
    return half;
}

TextureImage fit_texture(TextureImage image, unsigned max_side) {
    while (max_side && (image.width > max_side || image.height > max_side)) image = half_texture(image);
    return image;
}

float alpha_coverage(const TextureImage& image, float cutoff, float scale) {
    if (image.pixels.empty()) return 0.0f;
    const float limit = cutoff * 255.0f;
    std::size_t passed = 0;
    for (const auto& p : image.pixels) passed += float(p[3]) * scale > limit;
    return float(passed) / float(image.pixels.size());
}

float scale_alpha_to_coverage(TextureImage& image, float coverage, float cutoff) {
    const std::size_t n = image.pixels.size();
    if (!n) return 1.0f;
    std::size_t histogram[256]{};
    for (const auto& p : image.pixels) ++histogram[p[3]];
    // With alpha * s > C (C = cutoff * 255) and s = C / (v - 0.5), exactly
    // the texels with alpha >= v pass. Take the v whose count is nearest
    // the target; among equal counts the one with s nearest 1.
    const float limit = cutoff * 255.0f;
    const double target = double(coverage) * double(n);
    constexpr float max_scale = 4.0f; // NVTT scaleAlphaToCoverage maxAlphaScale
    std::size_t passing = 0;
    int best = 0;
    double best_error = target; // v = 0 stands for "none pass"
    for (int v = 255; v >= 1; --v) {
        passing += histogram[v];
        const float scale = limit / (float(v) - 0.5f);
        if (scale > max_scale) break; // lower v need a larger scale still
        const double error = std::abs(double(passing) - target);
        const bool nearer_one = best && std::abs(float(v) - (limit + 0.5f)) < std::abs(float(best) - (limit + 0.5f));
        if (error < best_error || (error == best_error && nearer_one)) {
            best_error = error;
            best = v;
        }
    }
    if (!best) return 1.0f; // nothing (reachable) is nearer than no texel passing: leave it
    const float scale = limit / (float(best) - 0.5f);
    for (auto& p : image.pixels) p[3] = clamp_byte(float(p[3]) * scale);
    return scale;
}

bool has_transparency(const TextureImage& image) {
    return std::ranges::any_of(image.pixels, [](const Rgba& p) { return p[3] < 255; });
}

std::vector<TextureImage> build_mipmaps(TextureImage image, std::optional<float> cutoff) {
    const bool scaled = cutoff && has_transparency(image);
    const float coverage = scaled ? alpha_coverage(image, *cutoff) : 0.0f;
    std::vector<TextureImage> levels;
    levels.push_back(std::move(image));
    TextureImage unscaled; // scaled chains: the level above before its scaling
    while (true) {
        const TextureImage& above = scaled && levels.size() > 1 ? unscaled : levels.back();
        if (above.width <= 1 && above.height <= 1) break;
        TextureImage next = half_texture(above);
        if (scaled) {
            unscaled = next;
            if (alpha_coverage(next, *cutoff) < coverage) scale_alpha_to_coverage(next, coverage, *cutoff);
        }
        levels.push_back(std::move(next));
    }
    return levels;
}

} // namespace ro
