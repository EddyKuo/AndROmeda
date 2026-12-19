#pragma once

#include "ro/sprite.hpp"

#include <string_view>

namespace ro {

// A sharper copy of a TextureImage for high-DPI screens (ro_client's
// interface scale, docs/9-archive/94-client-features/dpi-scale.md): the same picture
// drawn at `scale` times the size, e.g. text rasterized at 1.5x the font
// size. scale 0 means there is none.
struct TextureDetail {
    float scale = 0;
    unsigned width = 0, height = 0;
    std::vector<Rgba> pixels;
    // ro_client window-alpha: the window opacity (percent) the image was
    // started with by ui::canvas; 0 for any other image.
    int opacity = 0;
};

struct TextureImage {
    unsigned width = 0, height = 0;
    // Top-left origin. Straight-alpha RGBA, in row-major order.
    std::vector<Rgba> pixels;
    // Optional high-DPI copy (see TextureDetail); only ro_client's interface
    // helpers fill it.
    TextureDetail detail;
};

enum class BmpTransparency { opaque, magenta_key };

[[nodiscard]] TextureImage read_bmp(std::span<const std::byte> bytes,
                                    BmpTransparency transparency = BmpTransparency::opaque);
[[nodiscard]] TextureImage read_tga(std::span<const std::byte> bytes);
[[nodiscard]] TextureImage read_map_texture(std::string_view path, std::span<const std::byte> bytes);

} // namespace ro
