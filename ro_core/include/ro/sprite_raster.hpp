#pragma once

#include "ro/sprite.hpp"
#include "ro/texture.hpp"

#include <functional>
#include <span>

namespace ro {

// One SPR image as straight-alpha RGBA. Indexed images use the sprite's
// palette (already replaced by a PAL when the caller applied one); index 0 is
// transparent. Throws std::out_of_range for a missing image and
// std::invalid_argument when its pixel buffer is shorter than its size.
[[nodiscard]] TextureImage sprite_texture(const Sprite& sprite, bool true_color, std::size_t index);

struct RasterImage {
    TextureImage image;
    // Pixel position of the paper doll origin (the character's feet) inside image.
    std::int32_t origin_x = 0, origin_y = 0;
};

// Looks up the sprite for DrawCommand::asset; nullptr skips the command.
using SpriteLookup = std::function<const Sprite*(std::uint32_t asset)>;

// How rasterize reads a layer that is scaled or turned. nearest: the texel
// under each pixel centre (sharp pixel blocks). smooth (smooth58): bilinear,
// alpha-weighted so a transparent texel's colour never darkens the edge. A
// layer at scale 1 and angle 0 (mirrored or not) is copied texel for texel
// either way, so plain layers do not blur.
enum class RasterSampling { nearest, smooth };

// Rasterizes draw commands in order on the CPU (nearest-neighbour sampling unless `sampling` is smooth).
// Each layer image is centred on its position, mirrored horizontally, scaled,
// rotated clockwise by angle degrees (screen coordinates, Y down), multiplied
// by its tint and alpha-blended over earlier layers. The result is cropped to
// the union of the layer bounds; an empty command list gives a 0x0 image.
// Layers reaching more than 8192 pixels from the origin are skipped, and a
// canvas over 4096 x 4096 pixels gives a 0x0 image (review ro_core#2).
[[nodiscard]] RasterImage rasterize(std::span<const DrawCommand> commands, const SpriteLookup& lookup,
                                    RasterSampling sampling = RasterSampling::nearest);

// smooth58: gives every fully transparent pixel next to a visible one (8
// neighbours) the average colour of those neighbours, alpha kept at 0; with
// rings > 1 it goes on outward from the pixels filled so far. GL_LINEAR on
// straight alpha mixes a transparent texel's RGB into the edge, so without
// this the black (or key colour) around a sprite shows as a dark rim. One
// ring is enough for magnification; each mipmap level halves once more.
void bleed_transparent(TextureImage& image, int rings = 1);

} // namespace ro
