#pragma once

#include "ro/texture.hpp"

#include <cstddef>
#include <cstdint>
#include <optional>
#include <span>
#include <string>
#include <vector>

// Small drawing and decoding helpers shared by the world-info windows
// (world_map_window, achievement_window, info_windows).
namespace wi {

// Source-over blend of a flat colour (alpha from color[3]) over a rectangle.
void tint(ro::TextureImage& image, int x, int y, int w, int h, ro::Rgba color);
// Copies src scaled to w x h (bilinear) with its top-left at (x, y).
void blit_scaled(ro::TextureImage& image, const ro::TextureImage& src, int x, int y, int w, int h);
// A JPEG, BMP or PNG file (stb_image); empty on failure.
ro::TextureImage decode_picture(std::span<const std::byte> bytes);
// zlib inflate / deflate (the macro detector's captcha images are deflated
// BMP files, roBrowserLegacy Engine/MapEngine/Captcha.js).
// review client#29: inflate gives up (nullopt) past max_out bytes; a captcha
// is at most 65535 deflated bytes (rathena pc.hpp image_size uint16) and a
// BMP of 1024 x 1024 at 32 bits fits in the default.
inline constexpr std::size_t inflate_limit = 4u << 20;
std::optional<std::vector<std::uint8_t>> inflate(std::span<const std::uint8_t> data,
                                                 std::size_t max_out = inflate_limit);
std::vector<std::uint8_t> deflate(std::span<const std::uint8_t> data);
// Thousands separators: 1234567 -> "1,234,567".
std::string grouped(long long value);
// Keeps only ASCII digits (input boxes for amounts).
std::string digits(const std::string& utf8);

} // namespace wi
