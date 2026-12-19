#include "ro/texture.hpp"

#include "ro/texture_hd.hpp"

#include <algorithm>
#include <array>
#include <bit>
#include <stdexcept>
#include <string>

namespace ro {
namespace {

using Data = std::span<const std::byte>;

Data slice(Data data, std::size_t start, std::size_t length) {
    if (start > data.size() || length > data.size() - start) {
        throw std::runtime_error("Truncated texture");
    }
    return data.subspan(start, length);
}

unsigned number(Data data, std::size_t offset, unsigned width) {
    unsigned result = 0;
    const auto field = slice(data, offset, width);
    for (unsigned i = 0; i < width; ++i) result |= std::to_integer<unsigned>(field[i]) << (i * 8);
    return result;
}

unsigned u8(Data data, std::size_t offset) { return number(data, offset, 1); }
unsigned u16(Data data, std::size_t offset) { return number(data, offset, 2); }

Rgba bgr(Data data, unsigned bytes, bool alpha) {
    return {static_cast<std::uint8_t>(u8(data, 2)), static_cast<std::uint8_t>(u8(data, 1)),
            static_cast<std::uint8_t>(u8(data, 0)), static_cast<std::uint8_t>(alpha && bytes == 4 ? u8(data, 3) : 255)};
}

// Expands a masked channel (BI_BITFIELDS or 16-bit 5-5-5) to 8 bits.
std::uint8_t channel(unsigned value, unsigned mask, std::uint8_t absent) {
    if (!mask) return absent;
    const auto shift = std::countr_zero(mask);
    const auto maximum = mask >> shift;
    if (maximum & (maximum + 1)) throw std::runtime_error("Unsupported BMP channel mask");
    return static_cast<std::uint8_t>(((value & mask) >> shift) * 255u / maximum);
}

std::size_t pixel_count(unsigned width, unsigned height) {
    const auto count = std::uint64_t(width) * height;
    if (!width || !height || count > 16 * 1024 * 1024) throw std::runtime_error("Invalid texture dimensions");
    return static_cast<std::size_t>(count);
}

} // namespace

TextureImage read_bmp(Data data, BmpTransparency transparency) {
    if (u16(data, 0) != 0x4d42) throw std::runtime_error("Invalid BMP signature");
    const auto pixel_offset = number(data, 10, 4);
    const auto header = number(data, 14, 4);
    const auto compression = number(data, 30, 4);
    const auto bit_count = u16(data, 28);
    // BI_RGB, or BI_BITFIELDS (3) for 16/32-bit images written by modern tools.
    const bool bitfields = compression == 3 && (bit_count == 16 || bit_count == 32);
    if (header < 40 || 14u + std::uint64_t(header) > pixel_offset ||
        (compression != 0 && !bitfields) || u16(data, 26) != 1) {
        throw std::runtime_error("Unsupported BMP header or compression");
    }
    const auto signed_width = std::bit_cast<std::int32_t>(number(data, 18, 4));
    // Negative height means top-down rows. Decided on the raw unsigned field:
    // with the earlier bit_cast<int32_t> + `< 0` form, an MSVC 17.14 Release
    // build read top-down images bottom-up while Debug was correct (observed
    // 2026-12-04; cause not isolated). texture_test covers both row orders.
    const auto raw_height = number(data, 22, 4);
    const bool top_down = raw_height >= 0x80000000u;
    if (signed_width <= 0 || (bit_count != 1 && bit_count != 4 && bit_count != 8 &&
                             bit_count != 16 && bit_count != 24 && bit_count != 32)) {
        throw std::runtime_error("Unsupported BMP width or bit depth");
    }
    // Channel masks follow the 40-byte info header (inside V4/V5 headers too);
    // the alpha mask exists only in headers of at least 56 bytes.
    std::array<unsigned, 4> masks{0x7c00, 0x3e0, 0x1f, 0};
    if (bitfields) {
        masks = {number(data, 54, 4), number(data, 58, 4), number(data, 62, 4),
                 header >= 56 ? number(data, 66, 4) : 0u};
        if (14u + std::uint64_t(header) + (header == 40 ? 12 : 0) > pixel_offset) {
            throw std::runtime_error("Truncated BMP channel masks");
        }
    }
    const auto width = static_cast<unsigned>(signed_width);
    const unsigned height = top_down ? 0u - raw_height : raw_height;
    const auto count = pixel_count(width, height);
    const auto row_bytes = (std::uint64_t(width) * bit_count + 31) / 32 * 4;
    if (pixel_offset > data.size() || std::uint64_t(height) * row_bytes > data.size() - pixel_offset) {
        throw std::runtime_error("Truncated BMP pixel data");
    }

    std::vector<Rgba> palette;
    if (bit_count <= 8) {
        auto entries = number(data, 46, 4);
        const auto maximum = 1u << bit_count;
        if (!entries) entries = maximum;
        if (entries > maximum || entries * 4u > pixel_offset - (14u + header)) {
            throw std::runtime_error("Invalid BMP palette");
        }
        for (unsigned i = 0; i < entries; ++i) {
            palette.push_back(bgr(slice(data, 14u + header + i * 4u, 4), 4, false));
        }
    }

    TextureImage result{width, height, std::vector<Rgba>(count)};
    for (unsigned y = 0; y < height; ++y) {
        const auto source_y = top_down ? y : height - 1 - y;
        const auto row = data.subspan(pixel_offset + static_cast<std::size_t>(source_y * row_bytes));
        for (unsigned x = 0; x < width; ++x) {
            Rgba color{};
            if (bit_count <= 8) {
                const auto shift = 8 - bit_count - (x * bit_count) % 8;
                const auto index = (u8(row, x * bit_count / 8) >> shift) & ((1u << bit_count) - 1);
                // An index past the palette (biClrUsed entries) is opaque
                // black instead of rejecting the file, as the decoders the
                // reference clients use do: Chromium's BMPImageReader
                // ProcessNonRLEData ("set these pixels to black", RGBA 0, 0,
                // 0, 255; roBrowserLegacy hands BMPs to the browser,
                // src/Core/FileManager.js, src/Utils/Texture.js load),
                // Firefox nsBMPDecoder (256 zeroed entries, alpha 0xFF), the
                // image crate 0.25.10 used by korangar and rustnarok-client
                // (codecs/bmp/decoder.rs read_palette pads to 256 with zeros)
                // and open-midgard src/res/Bitmap.cpp LoadStandardBmp
                // (u32 palette[256]{}). Entries the file has past biClrUsed
                // are not read, as in all of them. 25 twRO map textures
                // (desert_weapon02.bmp, prt_box.bmp, ...) store 255 entries
                // and use index 255; throwing here drew them white.
                color = index < palette.size() ? palette[index] : Rgba{0, 0, 0, 255};
            } else if (bit_count == 16 || bitfields) {
                const unsigned bytes = bit_count / 8;
                const auto value = number(row, x * bytes, bytes);
                color = {channel(value, masks[0], 0), channel(value, masks[1], 0),
                         channel(value, masks[2], 0), channel(value, masks[3], 255)};
            } else {
                const unsigned bytes = bit_count / 8;
                color = bgr(row.subspan(x * bytes), bytes, false);
            }
            // Keyed texels become transparent. The tolerance is roBrowserLegacy
            // src/Utils/Texture.js removeMagenta's (R > 230, G < 20, B > 230):
            // twRO textures have near-magenta texels round their cut-outs,
            // which an exact key left as pink or grey fringes on leaves.
            if (transparency == BmpTransparency::magenta_key &&
                color[0] > 230 && color[1] < 20 && color[2] > 230) color = {0, 0, 0, 0};
            result.pixels[std::size_t(y) * width + x] = color;
        }
    }
    return result;
}

TextureImage read_tga(Data data) {
    const auto id_length = u8(data, 0);
    const auto color_map = u8(data, 1);
    const auto type = u8(data, 2);
    const bool compressed = type >= 9;
    const auto base = compressed ? type - 8 : type;
    const auto width = u16(data, 12), height = u16(data, 14);
    const auto bit_count = u8(data, 16);
    const auto descriptor = u8(data, 17);
    // Color-mapped images need a palette; true-color and grayscale images may
    // still carry one, which is skipped.
    if ((descriptor & 0xc0) || (base == 1 && color_map != 1) || color_map > 1 ||
        (base == 1 && bit_count != 8 && bit_count != 16) ||
        (base == 2 && bit_count != 24 && bit_count != 32) ||
        (base == 3 && bit_count != 8 && bit_count != 16) ||
        base < 1 || base > 3) throw std::runtime_error("Unsupported TGA encoding");

    const auto count = pixel_count(width, height);
    std::size_t offset = 18 + id_length;
    slice(data, 0, offset);
    std::vector<Rgba> palette;
    unsigned first = 0;
    if (base == 1) {
        first = u16(data, 3);
        const auto entries = u16(data, 5);
        const auto palette_bits = u8(data, 7);
        if (!entries || (palette_bits != 24 && palette_bits != 32)) {
            throw std::runtime_error("Unsupported TGA palette");
        }
        const auto pixel_size = palette_bits / 8;
        for (unsigned i = 0; i < entries; ++i) {
            palette.push_back(bgr(slice(data, offset, pixel_size), pixel_size, true));
            offset += pixel_size;
        }
    } else if (color_map) {
        const auto skipped = std::size_t(u16(data, 5)) * ((u8(data, 7) + 7) / 8);
        slice(data, offset, skipped);
        offset += skipped;
    }

    const auto pixel_size = bit_count / 8;
    const auto take_pixel = [&]() -> Rgba {
        const auto bytes = slice(data, offset, pixel_size);
        offset += pixel_size;
        if (base == 1) {
            const auto index = number(bytes, 0, pixel_size);
            if (index < first || index - first >= palette.size()) {
                throw std::runtime_error("TGA palette index out of bounds");
            }
            return palette[index - first];
        }
        if (base == 2) return bgr(bytes, pixel_size, true);
        const auto gray = static_cast<std::uint8_t>(u8(bytes, 0));
        return {gray, gray, gray, static_cast<std::uint8_t>(pixel_size == 2 ? u8(bytes, 1) : 255)};
    };

    TextureImage result{width, height, std::vector<Rgba>(count)};
    std::size_t pixel = 0;
    while (pixel < count) {
        const auto packet = compressed ? u8(data, offset++) : 0;
        const auto length = 1 + (packet & 127);
        if (length > count - pixel) throw std::runtime_error("TGA run exceeds image size");
        const bool repeated = (packet & 128) != 0;
        Rgba color{};
        if (repeated) color = take_pixel();
        for (unsigned i = 0; i < length; ++i, ++pixel) {
            if (!repeated) color = take_pixel();
            const auto x = pixel % width, y = pixel / width;
            const auto col = (descriptor & 0x10) ? width - 1 - x : x;
            const auto row = (descriptor & 0x20) ? y : height - 1 - y;
            result.pixels[row * width + col] = color;
        }
    }
    return result;
}

TextureImage read_map_texture(std::string_view path, Data bytes) {
    // HD texture packs keep the .bmp / .tga names but hold WebP (texture_hd.hpp).
    if (is_webp(bytes)) return read_hd_texture(bytes);
    const auto dot = path.find_last_of('.');
    auto extension = dot == path.npos ? std::string{} : std::string(path.substr(dot));
    for (char& c : extension) {
        if (c >= 'A' && c <= 'Z') c = static_cast<char>(c + ('a' - 'A'));
    }
    if (extension == ".bmp") return read_bmp(bytes, BmpTransparency::magenta_key);
    if (extension == ".tga") return read_tga(bytes);
    throw std::runtime_error("Unsupported map texture format: " + extension);
}

} // namespace ro
