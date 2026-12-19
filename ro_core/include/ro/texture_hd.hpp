#pragma once

// HD texture packs (docs/3-features/31-render/313-hd-texture-pack.md): upscaled map and
// model textures stored as WebP under the original .bmp / .tga names in a
// separate GRF. read_map_texture() sends WebP bytes here; nothing else in
// ro_core calls these, so BMP and TGA reading is unchanged.

#include "ro/texture.hpp"

#include <cstddef>
#include <optional>
#include <span>
#include <vector>

namespace ro {

// "RIFF" <size> "WEBP" at the start of the file (RFC 9649 section 2.4). HD
// files keep their .bmp / .tga archive names, so the bytes decide.
[[nodiscard]] bool is_webp(std::span<const std::byte> bytes);
// False when ro_core was configured with RO_WITH_WEBP=OFF; read_webp() then throws.
[[nodiscard]] bool webp_supported();

struct WebpImage {
    TextureImage image; // straight-alpha RGBA, top-left origin
    bool has_alpha = false; // the file carries an alpha channel (WebPGetFeatures)
};
[[nodiscard]] WebpImage read_webp(std::span<const std::byte> bytes);

// The magenta key for HD images without alpha. Original BMPs are keyed by
// read_bmp (R > 230, G < 20, B > 230, roBrowserLegacy removeMagenta). An
// upscaled or lossy-compressed image smears that magenta into its
// neighbours, so here a wider core band is keyed, and the pink fringe
// round it is either cut (mostly magenta) or un-mixed (mostly the real
// colour: its magenta share is replaced by the nearest solid colour). All
// numbers are this project's own choice (inference, tuned on 4x
// Lanczos-upscaled Prontera textures; 313-hd-texture-pack.md step 2).
struct MagentaKey {
    int core_min_rb = 192; // core: R and B at least this
    int core_max_g = 72;   //       G at most this
    int core_max_rb_gap = 64; //    |R - B| at most this
    int fringe_min_excess = 24; // fringe: min(R, B) - G at least this
    int fringe_px = 8;          // and at most this many pixels (8-neighbour steps) from the core
    float fringe_cut = 0.5f;    // magenta share t at or above this: transparent
};
struct MagentaKeyResult {
    std::size_t core = 0, cut = 0, unmixed = 0;
};
// Keys `image` in place (alpha 0 for core and cut texels, 255 kept for the
// rest). Every transparent texel gets the colour of the nearest visible one
// (read_hd_texture then clears them, clear_transparent). An image with no
// core texel, or with none that read_bmp's own key (R > 230, G < 20,
// B > 230) would cut, is left untouched: its source had no magenta, so
// core-band purples are real colour.
MagentaKeyResult key_magenta_hd(TextureImage& image, const MagentaKey& key = {});
// Sets the RGB of every alpha-0 texel to black, as read_bmp does for keyed
// texels (and roBrowserLegacy src/Utils/Texture.js removeMagenta: all four
// channels 0). Linear filtering and mipmaps then darken cut-out edges the
// way they darken the originals'; with the colour of the nearest visible
// texel instead, Prontera's HD fences came out lighter and fainter than
// the originals at the default camera distance (313-hd-texture-pack.md
// "step 3 fixes").
void clear_transparent(TextureImage& image);
// WebP with alpha: the alpha as it is; without alpha: key_magenta_hd.
// Then clear_transparent either way.
[[nodiscard]] TextureImage read_hd_texture(std::span<const std::byte> bytes);

// Halves the image (2 x 2 box average) until both sides are at most
// `max_side` (GL_MAX_TEXTURE_SIZE). Returned unchanged when it already fits
// or max_side is 0.
[[nodiscard]] TextureImage fit_texture(TextureImage image, unsigned max_side);

// One mipmap step: floor(w / 2) x floor(h / 2) (at least 1), each texel the
// 2 x 2 box average (an odd last row or column is left out; a side of 1
// reuses its texels), the size rule
// of OpenGL 3.3 section 3.8.14.
[[nodiscard]] TextureImage half_texture(const TextureImage& image);

// Alpha-tested mipmaps (313-hd-texture-pack.md "step 3 fixes"). Box-filtered
// mipmaps average thin cut-out shapes (fences, leaves) into low alpha, which
// the alpha test then drops, so they thin out and vanish with distance; the
// 4x HD textures go two levels further down than the originals. The fix
// follows Ignacio Castano, "Computing Alpha Mipmaps" (2010,
// http://the-witness.net/news/2010/09/computing-alpha-mipmaps/) and
// NVIDIA Texture Tools FloatImage::scaleAlphaToCoverage: scale each level's
// alpha so the share of texels passing the cutoff equals level 0's. Own
// code: NVTT counts bilinear 4 x 4 subsamples and binary-searches the
// scale in [0, 4] in 10 steps; here texels are counted from an alpha
// histogram, which gives the scale directly.

// Share of texels whose alpha * scale is above cutoff * 255.
[[nodiscard]] float alpha_coverage(const TextureImage& image, float cutoff, float scale = 1.0f);
// Multiplies alpha by the scale in (0, 4] (NVTT's range) whose coverage at
// `cutoff` is nearest `coverage`, rounded and clamped to 255; RGB is not
// changed. Returns the scale.
float scale_alpha_to_coverage(TextureImage& image, float coverage, float cutoff);
// True when some texel has alpha below 255.
[[nodiscard]] bool has_transparency(const TextureImage& image);
// The full chain, level 0 (`image`) down to 1 x 1, each level halved from
// the unscaled one above (half_texture). With `cutoff` given and level 0
// partly transparent, a level whose coverage at that cutoff fell below
// level 0's is scaled back up to it. Levels at or above it are left as
// filtered: the box filter rounds a half-covered 2 x 2 to 128 / 255, so
// binary-alpha originals gain coverage down the chain (Prontera's fence
// pron-flo-bloc: 0.51, 0.57, 0.62), and scaling such levels down made the
// HD fences thinner than the originals in the Prontera test.
[[nodiscard]] std::vector<TextureImage> build_mipmaps(TextureImage image, std::optional<float> cutoff);

} // namespace ro
