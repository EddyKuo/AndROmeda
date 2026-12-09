#include "windows/world_info_ui.hpp"

#include "ui/ui.hpp"

#include <algorithm>
#include <cmath>

// Functions kept static so another stb_image user (login_screen.cpp,
// map_water.cpp) cannot clash.
#define STB_IMAGE_STATIC
#define STB_IMAGE_IMPLEMENTATION
#define STBI_ONLY_JPEG
#define STBI_ONLY_BMP
#define STBI_ONLY_PNG
#if defined(_MSC_VER)
#pragma warning(push, 0)
#endif
#include <stb_image.h>
#if defined(_MSC_VER)
#pragma warning(pop)
#endif

#include <zlib.h>

namespace wi {

namespace {

void tint_pixels(std::vector<ro::Rgba>& pixels, int width, int height, int x0, int x1, int y0, int y1, ro::Rgba color) {
    const unsigned a = color[3], inv = 255 - a;
    for (int row = std::max(y0, 0); row < std::min(y1, height); ++row) {
        for (int col = std::max(x0, 0); col < std::min(x1, width); ++col) {
            auto& d = pixels[std::size_t(row) * std::size_t(width) + std::size_t(col)];
            for (int c = 0; c < 3; ++c) d[c] = std::uint8_t((color[c] * a + d[c] * inv) / 255);
            d[3] = std::uint8_t(std::min(255u, a + d[3] * inv / 255));
        }
    }
}

void blit_scaled_pixels(std::vector<ro::Rgba>& pixels, int width, int height, const ro::TextureImage& src, int x, int y,
                        int w, int h) {
    for (int row = 0; row < h; ++row) {
        const int ty = y + row;
        if (ty < 0 || ty >= height) continue;
        const double sy = std::clamp((row + 0.5) * src.height / h - 0.5, 0.0, double(src.height - 1));
        const unsigned y0 = unsigned(sy), y1 = std::min(y0 + 1, src.height - 1);
        const double fy = sy - y0;
        for (int col = 0; col < w; ++col) {
            const int tx = x + col;
            if (tx < 0 || tx >= width) continue;
            const double sx = std::clamp((col + 0.5) * src.width / w - 0.5, 0.0, double(src.width - 1));
            const unsigned x0 = unsigned(sx), x1 = std::min(x0 + 1, src.width - 1);
            const double fx = sx - x0;
            const auto& a = src.pixels[std::size_t(y0) * src.width + x0];
            const auto& b = src.pixels[std::size_t(y0) * src.width + x1];
            const auto& c = src.pixels[std::size_t(y1) * src.width + x0];
            const auto& d = src.pixels[std::size_t(y1) * src.width + x1];
            ro::Rgba out{};
            for (int k = 0; k < 4; ++k) {
                const double top = a[k] + (b[k] - a[k]) * fx, bottom = c[k] + (d[k] - c[k]) * fx;
                out[k] = std::uint8_t(std::lround(top + (bottom - top) * fy));
            }
            auto& dst = pixels[std::size_t(ty) * std::size_t(width) + std::size_t(tx)];
            const unsigned al = out[3], inv = 255 - al;
            for (int k = 0; k < 3; ++k) dst[k] = std::uint8_t((out[k] * al + dst[k] * inv) / 255);
            dst[3] = std::uint8_t(std::min(255u, al + dst[3] * inv / 255));
        }
    }
}

bool has_detail(const ro::TextureImage& image) {
    return image.detail.scale > 0 && image.detail.pixels.size() == std::size_t(image.detail.width) * image.detail.height;
}

} // namespace

// dpi-scale: both also draw into the image's sharper copy (ui.hpp).
void tint(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color) {
    tint_pixels(image.pixels, int(image.width), int(image.height), x, x + w, y, y + h, color);
    if (has_detail(image) && w > 0 && h > 0) {
        const auto [x0, x1] = ui::detail_span(x, w, image.detail.scale);
        const auto [y0, y1] = ui::detail_span(y, h, image.detail.scale);
        tint_pixels(image.detail.pixels, int(image.detail.width), int(image.detail.height), x0, x1, y0, y1, color);
    }
}

void blit_scaled(ro::TextureImage& image, const ro::TextureImage& src, int x, int y, int w, int h) {
    if (!src.width || !src.height || w <= 0 || h <= 0) return;
    blit_scaled_pixels(image.pixels, int(image.width), int(image.height), src, x, y, w, h);
    if (has_detail(image)) {
        const auto [x0, x1] = ui::detail_span(x, w, image.detail.scale);
        const auto [y0, y1] = ui::detail_span(y, h, image.detail.scale);
        blit_scaled_pixels(image.detail.pixels, int(image.detail.width), int(image.detail.height), src, x0, y0,
                           x1 - x0, y1 - y0);
    }
}

ro::TextureImage decode_picture(std::span<const std::byte> bytes) {
    ro::TextureImage out;
    int w = 0, h = 0, n = 0;
    unsigned char* data = stbi_load_from_memory(reinterpret_cast<const stbi_uc*>(bytes.data()), int(bytes.size()), &w,
                                                &h, &n, 4);
    if (!data) return out;
    out.width = unsigned(w), out.height = unsigned(h);
    out.pixels.resize(std::size_t(w) * std::size_t(h));
    for (std::size_t i = 0; i < out.pixels.size(); ++i) {
        out.pixels[i] = {data[i * 4], data[i * 4 + 1], data[i * 4 + 2], data[i * 4 + 3]};
    }
    stbi_image_free(data);
    return out;
}

std::optional<std::vector<std::uint8_t>> inflate(std::span<const std::uint8_t> data, std::size_t max_out) {
    z_stream z{};
    if (inflateInit(&z) != Z_OK) return std::nullopt;
    std::vector<std::uint8_t> out;
    std::uint8_t buffer[16384];
    z.next_in = const_cast<Bytef*>(data.data());
    z.avail_in = uInt(data.size());
    int status = Z_OK;
    while (status == Z_OK) {
        z.next_out = buffer;
        z.avail_out = sizeof buffer;
        status = ::inflate(&z, Z_NO_FLUSH);
        out.insert(out.end(), buffer, buffer + (sizeof buffer - z.avail_out));
        if (out.size() > max_out) {
            // review client#29: no zip bomb from a server packet.
            inflateEnd(&z);
            return std::nullopt;
        }
    }
    inflateEnd(&z);
    if (status != Z_STREAM_END) return std::nullopt;
    return out;
}

std::vector<std::uint8_t> deflate(std::span<const std::uint8_t> data) {
    uLongf size = compressBound(uLong(data.size()));
    std::vector<std::uint8_t> out(size);
    if (compress2(out.data(), &size, data.data(), uLong(data.size()), Z_BEST_COMPRESSION) != Z_OK) return {};
    out.resize(size);
    return out;
}

std::string grouped(long long value) {
    std::string digits = std::to_string(value < 0 ? -value : value), out;
    for (std::size_t i = 0; i < digits.size(); ++i) {
        if (i && (digits.size() - i) % 3 == 0) out += ',';
        out += digits[i];
    }
    return value < 0 ? "-" + out : out;
}

std::string digits(const std::string& utf8) {
    std::string out;
    for (const char c : utf8) {
        if (c >= '0' && c <= '9') out += c;
    }
    return out;
}

} // namespace wi
